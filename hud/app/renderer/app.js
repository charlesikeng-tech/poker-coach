// @ts-check
'use strict';

/** @typedef {{ playerName: string, hands: number, vpip: number|null, pfr: number|null, rfi: number|null, steal: number|null, threeBet: number|null, foldToThreeBet: number|null, cbetFlop: number|null, foldToCbetFlop: number|null, wtsd: number|null, wsd: number|null, af: number|null }} PlayerStats */
/** @typedef {{ table: string, players: PlayerStats[] }} TableSnapshot */

const WS_URL = 'ws://localhost:9876/';
const RECONNECT_DELAY = 2000;
const MIN_HANDS_FOR_TYPE = 15;

// --- State ---
/** @type {Map<string, PlayerStats[]>} table name → players */
const tables = new Map();
let activeTable = /** @type {string|null} */ (null);
let heroName = /** @type {string|null} */ (null);
/** @type {WebSocket|null} */
let ws = null;
let reconnectTimer = /** @type {number|null} */ (null);

// --- DOM refs ---
const statusDot = /** @type {HTMLElement} */ (document.getElementById('statusDot'));
const statusText = /** @type {HTMLElement} */ (document.getElementById('statusText'));
const statusInfo = /** @type {HTMLElement} */ (document.getElementById('statusInfo'));
const tableTabsEl = /** @type {HTMLElement} */ (document.getElementById('tableTabs'));
const playersContainer = /** @type {HTMLElement} */ (document.getElementById('playersContainer'));
const emptyState = /** @type {HTMLElement} */ (document.getElementById('emptyState'));

// --- WebSocket ---
function connect() {
  if (ws && (ws.readyState === WebSocket.OPEN || ws.readyState === WebSocket.CONNECTING)) return;

  setStatus('connecting', 'Connecting…');
  ws = new WebSocket(WS_URL);

  ws.onopen = () => {
    setStatus('connected', 'Connected');
    if (reconnectTimer) {
      clearTimeout(reconnectTimer);
      reconnectTimer = null;
    }
  };

  ws.onmessage = (event) => {
    try {
      const msg = JSON.parse(event.data);
      handleMessage(msg);
    } catch (e) {
      console.error('[ws] Parse error:', e);
    }
  };

  ws.onclose = () => {
    setStatus('error', 'Disconnected');
    scheduleReconnect();
  };

  ws.onerror = () => {
    // onclose will fire after this.
  };
}

function scheduleReconnect() {
  if (reconnectTimer) return;
  reconnectTimer = /** @type {any} */ (setTimeout(() => {
    reconnectTimer = null;
    connect();
  }, RECONNECT_DELAY));
}

/** @param {'connected'|'connecting'|'error'} state @param {string} text */
function setStatus(state, text) {
  statusDot.dataset.state = state;
  statusText.textContent = text;
}

// --- Message handling ---
/** @param {any} msg */
function handleMessage(msg) {
  switch (msg.type) {
    case 'init':
      heroName = msg.hero;
      tables.clear();
      for (const t of msg.tables || []) {
        tables.set(t.table, t.players);
      }
      if (!activeTable && tables.size > 0) {
        activeTable = tables.keys().next().value ?? null;
      }
      updateInfo();
      renderTabs();
      renderPlayers();
      break;

    case 'tableUpdate':
      tables.set(msg.table, msg.players);
      if (!activeTable) activeTable = msg.table;
      updateInfo();
      renderTabs();
      if (msg.table === activeTable) renderPlayers();
      break;
  }
}

function updateInfo() {
  const totalPlayers = new Set();
  for (const players of tables.values()) {
    for (const p of players) totalPlayers.add(p.playerName);
  }
  statusInfo.textContent = `${tables.size} table${tables.size !== 1 ? 's' : ''} · ${totalPlayers.size} player${totalPlayers.size !== 1 ? 's' : ''}`;
}

// --- Render ---
function renderTabs() {
  if (tables.size <= 1) {
    tableTabsEl.style.display = 'none';
    return;
  }

  tableTabsEl.style.display = 'flex';
  tableTabsEl.innerHTML = '';
  for (const name of tables.keys()) {
    const btn = document.createElement('button');
    btn.className = `table-tab${name === activeTable ? ' active' : ''}`;
    btn.textContent = shortenTableName(name);
    btn.onclick = () => {
      activeTable = name;
      renderTabs();
      renderPlayers();
    };
    tableTabsEl.appendChild(btn);
  }
}

function renderPlayers() {
  const players = activeTable ? tables.get(activeTable) : null;

  if (!players || players.length === 0) {
    emptyState.style.display = 'flex';
    // Remove old player cards but keep empty state.
    for (const el of [...playersContainer.children]) {
      if (el !== emptyState) el.remove();
    }
    return;
  }

  emptyState.style.display = 'none';

  // Sort: most hands first.
  const sorted = [...players].sort((a, b) => b.hands - a.hands);

  // Build new HTML.
  const fragment = document.createDocumentFragment();
  const grid = document.createElement('div');
  grid.className = 'players-grid';

  for (const p of sorted) {
    grid.appendChild(createPlayerCard(p));
  }

  fragment.appendChild(grid);

  // Replace content (keep empty state).
  for (const el of [...playersContainer.children]) {
    if (el !== emptyState) el.remove();
  }
  playersContainer.appendChild(fragment);
}

/** @param {PlayerStats} p @returns {HTMLElement} */
function createPlayerCard(p) {
  const card = document.createElement('div');
  card.className = 'player-card';

  const type = classifyPlayer(p);

  card.innerHTML = `
    <div class="player-header">
      <span class="player-name">${esc(p.playerName)}</span>
      <div style="display:flex;align-items:center;gap:6px;">
        ${type !== 'unknown' ? `<span class="player-type" data-type="${type}">${typeLabel(type)}</span>` : ''}
        <span class="player-hands">${p.hands}h</span>
      </div>
    </div>
    <div class="stats-grid">
      ${statCell('VPIP', p.vpip, vpipColor(p.vpip))}
      ${statCell('PFR', p.pfr, pfrColor(p.pfr))}
      ${statCell('3Bet', p.threeBet, threeBetColor(p.threeBet))}
      ${statCell('F3B', p.foldToThreeBet)}
      ${statCell('RFI', p.rfi)}
      ${statCell('STL', p.steal, stealColor(p.steal))}
      ${statCell('CB', p.cbetFlop)}
      ${statCell('FCB', p.foldToCbetFlop)}
      ${statCell('WTSD', p.wtsd)}
      ${statCell('W$SD', p.wsd)}
      ${statCell('AF', p.af, afColor(p.af), true)}
      ${statCell('', null)}
    </div>
  `;

  return card;
}

/**
 * @param {string} label
 * @param {number|null} value
 * @param {string} [color]
 * @param {boolean} [isRatio]
 */
function statCell(label, value, color, isRatio) {
  if (!label && value == null) return '<div class="stat"></div>';
  const display = value == null ? '—' : (isRatio ? value.toFixed(1) : Math.round(value).toString());
  const colorAttr = color ? ` data-color="${color}"` : '';
  const naClass = value === null ? ' na' : '';
  return `
    <div class="stat">
      <span class="stat-label">${esc(label)}</span>
      <span class="stat-value${naClass}"${colorAttr}>${display}</span>
    </div>
  `;
}

// --- Player classification (simplified) ---
/** @param {PlayerStats} p @returns {string} */
function classifyPlayer(p) {
  if (p.hands < MIN_HANDS_FOR_TYPE) return 'unknown';
  const vpip = p.vpip != null ? p.vpip : 0;
  const pfr = p.pfr != null ? p.pfr : 0;
  const gap = vpip - pfr;

  if (vpip > 50 && pfr < 15) return 'whale';
  if (vpip > 40 && pfr < 12) return 'fish';
  if (vpip < 15 && pfr < 12) return 'nit';
  if (vpip < 22 && pfr < 18) return 'rock';
  if (vpip >= 22 && vpip <= 32 && pfr >= 18 && gap < 8) return 'tag';
  if (vpip > 30 && pfr > 22 && gap < 10) return 'lag';
  if (vpip > 40 && pfr > 25) return 'maniac';
  return 'unknown';
}

/** @param {string} type */
function typeLabel(type) {
  const labels = {
    fish: 'Fish', whale: 'Whale', nit: 'Nit', rock: 'Rock',
    tag: 'TAG', lag: 'LAG', maniac: 'Maniac', unknown: '?',
  };
  return labels[type] || type;
}

// --- Color helpers ---
/** @param {number|null} v */
function vpipColor(v) {
  if (v == null) return '';
  if (v > 40) return 'hot';
  if (v > 30) return 'warm';
  if (v < 15) return 'cold';
  return '';
}

/** @param {number|null} v */
function pfrColor(v) {
  if (v == null) return '';
  if (v > 25) return 'warm';
  if (v < 10) return 'cool';
  return '';
}

/** @param {number|null} v */
function threeBetColor(v) {
  if (v == null) return '';
  if (v > 12) return 'warm';
  if (v < 4) return 'cool';
  return '';
}

/** @param {number|null} v */
function stealColor(v) {
  if (v == null) return '';
  if (v > 40) return 'warm';
  if (v < 20) return 'cool';
  return '';
}

/** @param {number|null} v */
function afColor(v) {
  if (v == null) return '';
  if (v > 3) return 'warm';
  if (v < 1) return 'cool';
  return '';
}

// --- Utilities ---
/** @param {string} name */
function shortenTableName(name) {
  // "ACCELERATOR(1169257027)#0026" → "ACCELERATOR #26"
  return name.replace(/\([^)]+\)/, '').replace(/#0*(\d+)/, '#$1').trim();
}

/** @param {string} s */
function esc(s) {
  const d = document.createElement('div');
  d.textContent = s;
  return d.innerHTML;
}

// --- Init ---
connect();
