// @ts-check
"use strict";

/** @typedef {{ position: string, hands: number, vpip: number|null, pfr: number|null, rfi: number|null, steal: number|null }} PositionalStats */
/** @typedef {{ playerName: string, hands: number, vpip: number|null, pfr: number|null, threeBet: number|null, af: number|null, rfi: number|null, steal: number|null, foldToThreeBet: number|null, cbetFlop: number|null, foldToCbetFlop: number|null, wtsd: number|null, wsd: number|null, squeeze: number|null, cbetTurn: number|null, foldToCbetTurn: number|null, checkRaiseFlop: number|null, donkBetFlop: number|null, probeBetTurn: number|null, type: string|null, confidence: string|null, seatNumber: number|null, byPosition: PositionalStats[]|null }} PlayerStats */

const WS_URL = "ws://localhost:9876/";
const RECONNECT_DELAY = 2000;
const MIN_HANDS_FOR_TYPE = 15;

// ── Overlay stat catalog ──
/** @type {{ key: string, short: string, field: string, isRatio?: boolean, color?: (v: number|null) => string }[]} */
const OVERLAY_STATS = [
  { key: "vpip", short: "V", field: "vpip", color: vpipColor },
  { key: "pfr", short: "P", field: "pfr", color: pfrColor },
  { key: "3bet", short: "3B", field: "threeBet", color: threeBetColor },
  { key: "af", short: "AF", field: "af", isRatio: true, color: afColor },
  {
    key: "f3b",
    short: "F3B",
    field: "foldToThreeBet",
    color: foldToThreeBetColor,
  },
  { key: "rfi", short: "RFI", field: "rfi" },
  { key: "stl", short: "STL", field: "steal", color: stealColor },
  { key: "cb", short: "CB", field: "cbetFlop", color: cbetColor },
  { key: "fcb", short: "FCB", field: "foldToCbetFlop" },
  { key: "wtsd", short: "WTSD", field: "wtsd", color: wtsdColor },
  { key: "wsd", short: "W$", field: "wsd" },
  { key: "sqz", short: "SQZ", field: "squeeze" },
  { key: "cbt", short: "CBT", field: "cbetTurn" },
  { key: "fcbt", short: "FCBT", field: "foldToCbetTurn" },
  { key: "crf", short: "CRF", field: "checkRaiseFlop" },
  { key: "dnk", short: "DNK", field: "donkBetFlop" },
  { key: "prb", short: "PRB", field: "probeBetTurn" },
];

const DEFAULT_OVERLAY_STAT_KEYS = ["vpip", "pfr", "3bet", "af"];
/** @type {string[]} */
let activeOverlayStats = [...DEFAULT_OVERLAY_STAT_KEYS];

// ── Multi-table filter ──
// When this overlay is assigned to a specific Winamax window, only show the matching table.
// When no title is available (no Accessibility permission), use tableIndex to pick one
// distinct table per overlay so they don't all show the same data.
const urlParams = new URLSearchParams(window.location.search);
const windowTitle = urlParams.get("windowTitle") || "";
const tableIndex = parseInt(urlParams.get("tableIndex") || "0", 10);
/** @type {string|null} Table name assigned by index when no title is available. */
let assignedTable = null;


/**
 * Check if a WebSocket table name matches this overlay's Winamax window.
 * HH table names contain a tournament ID: "SUNRISE - SPACE KO(1234567890)#0031"
 * Window titles don't (or may): "SUNRISE - SPACE KO #0031 - 5 € - No Limit Holdem"
 * We strip the (id) and normalize spacing around # for reliable substring matching.
 *
 * To avoid false positives like "MYSTERY #0015" matching inside
 * "CRYSTAL MYSTERY #0015", we require the substring to appear at a segment
 * boundary: start of string or preceded by " - " (Winamax title separator).
 * @param {string} tableName - Table name from the sidecar (e.g. "CASSIOPEIA(1161415333)#0000").
 * @returns {boolean}
 */
function matchesThisOverlay(tableName) {
  if (!windowTitle) return true; // No filter — show all tables (single overlay fallback).
  const normalize = (/** @type {string} */ s) =>
    s
      .replace(/\(\d+\)/g, "")
      .replace(/\s*#/g, " #")
      .trim();
  const a = normalize(tableName);
  const b = normalize(windowTitle);
  if (a === b) return true;
  return includesAtBoundary(b, a) || includesAtBoundary(a, b);
}

/**
 * Check if `haystack` contains `needle` at a segment boundary:
 * the match must start at position 0 or be preceded by " - ".
 * @param {string} haystack
 * @param {string} needle
 * @returns {boolean}
 */
function includesAtBoundary(haystack, needle) {
  const idx = haystack.indexOf(needle);
  if (idx < 0) return false;
  return idx === 0 || haystack.substring(idx - 3, idx) === " - ";
}

// ────────────────────────────────────────────
// Visual seat positions (% of overlay window) for Winamax tables.
// Indexed by relative offset from the hero (0 = hero, 1 = next seat clockwise, …).
// Winamax shows: hero bottom-center, others counterclockwise on screen.
// ────────────────────────────────────────────
/** @type {Record<number, { x: number, y: number }>} */
const WINAMAX_SEATS_6MAX = {
  0: { x: 50, y: 88 }, // Hero — bottom center
  1: { x: 20, y: 80 }, // Bottom left
  2: { x: 20, y: 33 }, // Top left
  3: { x: 50, y: 23 }, // Top center
  4: { x: 80, y: 33 }, // Top right
  5: { x: 80, y: 80 }, // Bottom right
};

/** @type {Record<number, { x: number, y: number }>} */
const WINAMAX_SEATS_9MAX = {
  0: { x: 50, y: 88 }, // Hero — bottom center
  1: { x: 18, y: 78 }, // Bottom-left
  2: { x: 5, y: 50 },  // Left
  3: { x: 12, y: 22 }, // Top-left
  4: { x: 35, y: 10 }, // Top center-left
  5: { x: 60, y: 10 }, // Top center-right
  6: { x: 85, y: 22 }, // Top-right
  7: { x: 95, y: 50 }, // Right
  8: { x: 82, y: 78 }, // Bottom-right
};

// ────────────────────────────────────────────
// State
// ────────────────────────────────────────────
/** @type {Map<string, PlayerStats[]>} */
const tables = new Map();
/** @type {Map<string, number>} */
const tableLastSeen = new Map();
let activeTable = /** @type {string|null} */ (null);
let heroName = /** @type {string|null} */ (null);
let isLocked = false;
/** @type {Record<string, { x: number, y: number }>} saved custom positions by player name */
let customPositions = {};
/** @type {Map<string, Record<string, number|null>>} previous stats for trend arrows */
const prevOverlayStats = new Map();
/** @type {Record<string, string>} cached player notes from config */
let playerNotes = {};
/** @type {Map<string, string>} cached AI exploit tips per player (session-scoped) */
const aiExploitTipsCache = new Map();
/** @type {boolean} */
let isAuthenticated = false;

/** @type {WebSocket|null} */
let ws = null;
let reconnectTimer = /** @type {number|null} */ (null);

const overlayEl = /** @type {HTMLElement} */ (
  document.getElementById("overlay")
);
const lockBtn = /** @type {HTMLElement} */ (document.getElementById("lockBtn"));
const closeBtn = /** @type {HTMLElement} */ (
  document.getElementById("closeBtn")
);
const overlayBadge = /** @type {HTMLElement} */ (
  document.getElementById("overlayBadge")
);

// ────────────────────────────────────────────
// Config persistence via IPC
// ────────────────────────────────────────────
async function loadConfig() {
  try {
    // @ts-ignore
    const cfg = await window.nutsiq.loadConfig();
    // Migration: clear stale overlay positions saved by the click-saves-position bug.
    // Only load positions that were explicitly saved after the fix (flagged with _v2).
    if (cfg?.overlayPositions && cfg._overlayPosVersion >= 2) {
      customPositions = cfg.overlayPositions;
    } else if (cfg?.overlayPositions) {
      // Wipe stale positions from the buggy era and persist the cleanup.
      delete cfg.overlayPositions;
      cfg._overlayPosVersion = 2;
      // @ts-ignore
      window.nutsiq.saveConfig(cfg).catch(() => {});
    }
    if (cfg?.overlayLocked) isLocked = cfg.overlayLocked;
    if (cfg?.notes && typeof cfg.notes === "object") playerNotes = cfg.notes;
    if (Array.isArray(cfg?.overlayStats) && cfg.overlayStats.length > 0) {
      activeOverlayStats = cfg.overlayStats.filter((/** @type {string} */ k) =>
        OVERLAY_STATS.some((s) => s.key === k),
      );
      if (activeOverlayStats.length === 0)
        activeOverlayStats = [...DEFAULT_OVERLAY_STAT_KEYS];
    }
    applyOverlayConfig(cfg);
  } catch {
    /* defaults */
  }
  updateLockUI();
  // Check authentication status for AI features.
  try {
    // @ts-ignore
    const auth = await window.nutsiq.authStatus();
    isAuthenticated = auth?.authenticated === true;
  } catch {
    isAuthenticated = false;
  }
}

/** @param {any} cfg */
function applyOverlayConfig(cfg) {
  if (cfg?.overlayFontSize) {
    document.documentElement.style.setProperty(
      "--overlay-font-size",
      `${cfg.overlayFontSize}px`,
    );
  }
  if (cfg?.overlayOpacity) {
    document.documentElement.style.setProperty(
      "--overlay-bg-alpha",
      `${cfg.overlayOpacity / 100}`,
    );
  }
}

async function savePositions() {
  try {
    // @ts-ignore
    const cfg = (await window.nutsiq.loadConfig()) || {};
    cfg.overlayPositions = customPositions;
    cfg._overlayPosVersion = 2;
    cfg.overlayLocked = isLocked;
    // @ts-ignore
    await window.nutsiq.saveConfig(cfg);
  } catch {
    /* best effort */
  }
}

// ────────────────────────────────────────────
// WebSocket
// ────────────────────────────────────────────
function connect() {
  if (
    ws &&
    (ws.readyState === WebSocket.OPEN || ws.readyState === WebSocket.CONNECTING)
  )
    return;
  ws = new WebSocket(WS_URL);

  ws.onopen = () => {
    if (reconnectTimer) {
      clearTimeout(reconnectTimer);
      reconnectTimer = null;
    }
  };

  ws.onmessage = (event) => {
    try {
      handleMessage(JSON.parse(event.data));
    } catch {
      /* ignore */
    }
  };

  ws.onclose = () => {
    if (!reconnectTimer) {
      reconnectTimer = /** @type {any} */ (
        setTimeout(() => {
          reconnectTimer = null;
          connect();
        }, RECONNECT_DELAY)
      );
    }
  };

  ws.onerror = () => {};
}

/** @param {any} msg */
function handleMessage(msg) {
  switch (msg.type) {
    case "init":
      heroName = msg.hero;
      tables.clear();
      tableLastSeen.clear();
      assignedTable = null;
      {
        const allTables = msg.tables || [];
        if (windowTitle) {
          // Title available — filter by match.
          for (const t of allTables) {
            if (matchesThisOverlay(t.table)) tables.set(t.table, t.players);
          }
        } else if (allTables.length > 0) {
          // No title — pick one table by index so each overlay shows distinct data.
          const idx = Math.min(tableIndex, allTables.length - 1);
          const t = allTables[idx];
          tables.set(t.table, t.players);
          assignedTable = t.table;
        }
      }
      activeTable = tables.size > 0 ? tables.keys().next().value : null;
      render();
      break;

    case "tableUpdate": {
      // Only process tables that match this overlay's window.
      if (assignedTable && msg.table !== assignedTable) break;
      if (!matchesThisOverlay(msg.table)) break;

      const isNew = !tableLastSeen.has(msg.table);
      // Save previous stats for trend arrows.
      const prevP = tables.get(msg.table);
      if (prevP) {
        for (const pl of prevP) {
          prevOverlayStats.set(pl.playerName, {
            vpip: pl.vpip,
            pfr: pl.pfr,
            threeBet: pl.threeBet,
            af: pl.af,
          });
        }
      }
      tables.set(msg.table, msg.players);
      tableLastSeen.set(msg.table, Date.now());
      if (!activeTable || isNew) activeTable = msg.table;
      render(true);
      break;
    }
  }
}

// ────────────────────────────────────────────
// Seat assignment — uses real seat numbers from the backend
// Winamax rotates the view so hero is always at the bottom.
// We compute a relative offset: (playerSeat - heroSeat + maxSeats) % maxSeats
// offset 0 = hero, offset 1 = next seat counterclockwise on screen, etc.
// ────────────────────────────────────────────

/**
 * Returns players mapped to visual positions.
 * @param {PlayerStats[]} players
 * @returns {{ seats: { offset: number, player: PlayerStats, isHero: boolean }[], maxSeats: number }}
 */
function assignSeats(players) {
  const hero = players.find((p) => heroName && p.playerName === heroName);
  const heroSeat = hero?.seatNumber ?? null;
  // Detect max seats from the highest seat number present (usually 6 or 9).
  const maxSeats = Math.max(6, ...players.map((p) => p.seatNumber ?? 0));

  /** @type {{ offset: number, player: PlayerStats, isHero: boolean }[]} */
  const result = [];

  for (const p of players) {
    const isHero = heroName != null && p.playerName === heroName;
    let offset;

    if (p.seatNumber != null && heroSeat != null) {
      // Relative offset: how many seats clockwise from hero.
      offset = (p.seatNumber - heroSeat + maxSeats) % maxSeats;
    } else {
      // Fallback: hero = 0, others sequential.
      offset = isHero ? 0 : result.length || 1;
    }

    result.push({ offset, player: p, isHero });
  }

  return { seats: result, maxSeats };
}

// ────────────────────────────────────────────
// Render
// ────────────────────────────────────────────
/** @param {boolean} [isUpdate] */
function render(isUpdate) {
  const players = activeTable ? tables.get(activeTable) : null;

  if (!players || players.length === 0) {
    overlayEl.innerHTML = "";
    overlayBadge.classList.remove("hidden");
    return;
  }

  // Data is flowing — hide the waiting badge.
  overlayBadge.classList.add("hidden");

  const { seats, maxSeats } = assignSeats(players);

  // Close popup on re-render (data refresh).
  closePopup();

  // Clear and rebuild.
  overlayEl.innerHTML = "";

  const maxPlayers = players.length;
  const seatMap = maxSeats > 6 ? WINAMAX_SEATS_9MAX : WINAMAX_SEATS_6MAX;

  for (const { offset, player, isHero } of seats) {
    const box = createStatBox(player, isHero, offset, maxPlayers, seatMap);
    if (isUpdate) {
      box.classList.add("pulse");
      box.addEventListener(
        "animationend",
        () => box.classList.remove("pulse"),
        { once: true },
      );
    }
    overlayEl.appendChild(box);
  }
}

/**
 * @param {PlayerStats} p
 * @param {boolean} isHero
 * @param {number} offset — relative offset from hero (0 = hero)
 * @param {number} [maxPlayers] — number of players at the table (for format-aware classification)
 * @param {Record<number, { x: number, y: number }>} [seatMap] — position map for the table format
 */
function createStatBox(p, isHero, offset, maxPlayers, seatMap) {
  const box = document.createElement("div");
  const type = getPlayerType(p, maxPlayers);
  box.className = `stat-box${isHero ? " hero" : ""}${isLocked ? " locked" : ""}`;
  box.dataset.type = type;
  box.dataset.player = p.playerName;
  box.dataset.seat = String(offset);

  // Position: custom saved position, or Winamax layout by relative offset.
  const map = seatMap || WINAMAX_SEATS_6MAX;
  const pos = customPositions[p.playerName] ||
    map[offset] || { x: 50, y: 50 };
  box.style.left = `${pos.x}%`;
  box.style.top = `${pos.y}%`;
  box.style.transform = "translate(-50%, -50%)";

  const typeHtml =
    type !== "unknown"
      ? `<span class="sb-type" data-type="${type}">${typeEmoji(type)}</span>`
      : "";

  // Trend arrow on VPIP (most meaningful stat for table dynamics).
  const vpipPrev = prevOverlayStats.get(p.playerName)?.vpip;
  const vpipDelta = vpipPrev != null && p.vpip != null ? p.vpip - vpipPrev : 0;
  const trendHtml =
    vpipDelta >= 5
      ? '<span class="sb-trend sb-trend-up">↑</span>'
      : vpipDelta <= -5
        ? '<span class="sb-trend sb-trend-down">↓</span>'
        : "";

  // Build configurable stats line.
  let statsHtml = "";
  for (const key of activeOverlayStats) {
    const def = OVERLAY_STATS.find((s) => s.key === key);
    if (!def) continue;
    const raw = /** @type {number|null} */ (
      p[/** @type {keyof PlayerStats} */ (def.field)]
    );
    const display =
      raw == null
        ? "-"
        : def.isRatio
          ? raw.toFixed(1)
          : String(Math.round(raw));
    const color = def.color ? def.color(raw) : "";
    statsHtml += `<span class="sb-stat${color ? " " + color : ""}">${def.short}:${display}</span>`;
  }

  box.innerHTML = `
    <div class="sb-header">
      <span class="sb-name">${esc(p.playerName)}</span>
      ${typeHtml}
      <span class="sb-hands">${p.hands}h</span>
    </div>
    <div class="sb-stats">
      ${statsHtml}
      ${trendHtml}
    </div>
  `;

  // Click-through toggle: capture mouse only when hovering a stat box.
  box.addEventListener("mouseenter", () => {
    // @ts-ignore
    window.nutsiq.setIgnoreMouse(false);
  });
  box.addEventListener("mouseleave", () => {
    // Only re-enable click-through if popup is not open.
    if (!openPopupPlayer) {
      // @ts-ignore
      window.nutsiq.setIgnoreMouse(true);
    }
  });

  // Click → open popup (distinguish from drag via distance threshold).
  let downX = 0,
    downY = 0;
  box.addEventListener("mousedown", (e) => {
    downX = e.clientX;
    downY = e.clientY;
  });
  box.addEventListener("mouseup", (e) => {
    const dist = Math.abs(e.clientX - downX) + Math.abs(e.clientY - downY);
    if (dist < 5) openPopup(p, box, maxPlayers);
  });

  // Dragging (when not locked).
  if (!isLocked) {
    setupDrag(box, p.playerName);
  }

  return box;
}

// ────────────────────────────────────────────
// Drag & drop
// ────────────────────────────────────────────
/** @param {HTMLElement} box @param {string} playerName */
function setupDrag(box, playerName) {
  let startX = 0,
    startY = 0,
    startLeft = 0,
    startTop = 0;

  box.addEventListener("mousedown", (e) => {
    if (isLocked) return;
    e.preventDefault();
    box.classList.add("dragging");

    const rect = overlayEl.getBoundingClientRect();
    startX = e.clientX;
    startY = e.clientY;
    startLeft = (parseFloat(box.style.left) / 100) * rect.width;
    startTop = (parseFloat(box.style.top) / 100) * rect.height;

    const onMove = (/** @type {MouseEvent} */ ev) => {
      const dx = ev.clientX - startX;
      const dy = ev.clientY - startY;
      const newX = Math.max(0, Math.min(rect.width, startLeft + dx));
      const newY = Math.max(0, Math.min(rect.height, startTop + dy));
      box.style.left = `${(newX / rect.width) * 100}%`;
      box.style.top = `${(newY / rect.height) * 100}%`;
    };

    const onUp = (/** @type {MouseEvent} */ ev) => {
      box.classList.remove("dragging");
      document.removeEventListener("mousemove", onMove);
      document.removeEventListener("mouseup", onUp);

      // Save position only if the user actually dragged (not just clicked).
      const dragDist = Math.abs(ev.clientX - startX) + Math.abs(ev.clientY - startY);
      if (dragDist >= 5) {
        customPositions[playerName] = {
          x: Math.round(parseFloat(box.style.left) * 10) / 10,
          y: Math.round(parseFloat(box.style.top) * 10) / 10,
        };
        savePositions();
      }
    };

    document.addEventListener("mousemove", onMove);
    document.addEventListener("mouseup", onUp);
  });
}

// ────────────────────────────────────────────
// Lock / Close controls
// ────────────────────────────────────────────
function updateLockUI() {
  lockBtn.textContent = isLocked ? "🔒" : "🔓";
  lockBtn.title = isLocked
    ? "Déverrouiller les positions"
    : "Verrouiller les positions";
}

lockBtn.addEventListener("click", () => {
  isLocked = !isLocked;
  updateLockUI();
  savePositions();
  render(); // re-render to toggle drag
});

closeBtn.addEventListener("click", () => {
  // @ts-ignore
  window.nutsiq.closeOverlay();
});

// Click-through toggle for the controls pill.
const controlsEl = /** @type {HTMLElement} */ (
  document.getElementById("controls")
);
controlsEl.addEventListener("mouseenter", () => {
  // @ts-ignore
  window.nutsiq.setIgnoreMouse(false);
});
controlsEl.addEventListener("mouseleave", () => {
  // @ts-ignore
  window.nutsiq.setIgnoreMouse(true);
});

// ────────────────────────────────────────────
// Player popup — detailed stats + exploit tips
// ────────────────────────────────────────────
const popupEl = /** @type {HTMLElement} */ (document.getElementById("popup"));
/** @type {string|null} */
let openPopupPlayer = null;

function closePopup() {
  popupEl.classList.add("hidden");
  openPopupPlayer = null;
}

/** @param {PlayerStats} p @param {HTMLElement} anchor @param {number} [maxPlayers] */
function openPopup(p, anchor, maxPlayers) {
  if (openPopupPlayer === p.playerName) {
    closePopup();
    return;
  }
  openPopupPlayer = p.playerName;

  const type = getPlayerType(p, maxPlayers);
  const typeText = typeFullLabel(type);

  // ── Header ──
  const headerHtml = `
    <div class="popup-header">
      <div class="popup-avatar" data-type="${type}">${typeEmoji(type) || "👤"}</div>
      <div class="popup-info">
        <div class="popup-name">${esc(p.playerName)}</div>
        <div class="popup-meta">
          ${type !== "unknown" ? `<span class="popup-type" data-type="${type}">${typeText}</span>` : ""}
          <span class="popup-hands">${p.hands} mains</span>
        </div>
      </div>
      <button class="popup-close" id="popupClose">✕</button>
    </div>
  `;

  // ── Stats grid ──
  const statDefs = [
    { label: "VPIP", value: p.vpip, color: vpipColor, unit: "%" },
    { label: "PFR", value: p.pfr, color: pfrColor, unit: "%" },
    { label: "3-Bet", value: p.threeBet, color: threeBetColor, unit: "%" },
    {
      label: "Fold 3B",
      value: p.foldToThreeBet,
      color: foldToThreeBetColor,
      unit: "%",
    },
    { label: "RFI", value: p.rfi, color: null, unit: "%" },
    { label: "Steal", value: p.steal, color: stealColor, unit: "%" },
    { label: "C-Bet F", value: p.cbetFlop, color: cbetColor, unit: "%" },
    { label: "Fold CB F", value: p.foldToCbetFlop, color: null, unit: "%" },
    { label: "C-Bet T", value: p.cbetTurn, color: null, unit: "%" },
    { label: "Fold CB T", value: p.foldToCbetTurn, color: null, unit: "%" },
    { label: "Squeeze", value: p.squeeze, color: null, unit: "%" },
    { label: "CR Flop", value: p.checkRaiseFlop, color: null, unit: "%" },
    { label: "Donk F", value: p.donkBetFlop, color: null, unit: "%" },
    { label: "Probe T", value: p.probeBetTurn, color: null, unit: "%" },
    { label: "WTSD", value: p.wtsd, color: wtsdColor, unit: "%" },
    { label: "W$SD", value: p.wsd, color: null, unit: "%" },
    { label: "AF", value: p.af, color: afColor, isRatio: true },
    { label: "Mains", value: p.hands, color: null, isCount: true },
  ];

  let statsHtml = '<div class="popup-stats">';
  for (const s of statDefs) {
    const color = s.color ? s.color(s.value) : "";
    const display =
      s.value == null
        ? "—"
        : s.isRatio
          ? /** @type {number} */ (s.value).toFixed(1)
          : s.isCount
            ? String(s.value)
            : Math.round(/** @type {number} */ (s.value)).toString();
    const na = s.value == null ? " na" : "";
    const pct =
      !s.isRatio && !s.isCount && s.value != null
        ? Math.min(
            100,
            Math.max(0, Math.round(/** @type {number} */ (s.value))),
          )
        : -1;
    const gaugeHtml =
      pct >= 0
        ? `<div class="popup-gauge"><div class="popup-gauge-fill" data-color="${color}" style="width:${pct}%"></div></div>`
        : "";

    statsHtml += `
      <div class="popup-stat">
        <span class="popup-stat-label">${s.label}</span>
        <div class="popup-stat-row">
          <span class="popup-stat-value${na}"${color ? ` data-color="${color}"` : ""}>${display}</span>
          ${!s.isRatio && !s.isCount ? '<span class="popup-stat-unit">%</span>' : ""}
        </div>
        ${gaugeHtml}
      </div>
    `;
  }
  statsHtml += "</div>";

  // ── Exploit tips ──
  const tips = generateExploitTips(p, type);
  let tipsHtml = "";
  if (tips.length > 0) {
    tipsHtml = '<div class="popup-exploits">';
    for (const tip of tips) {
      tipsHtml += `
        <div class="popup-exploit">
          <span class="popup-exploit-icon">${tip.icon}</span>
          <span class="popup-exploit-text">${tip.text}</span>
        </div>
      `;
    }
    tipsHtml += "</div>";
  }

  // ── AI exploit tips ──
  let aiTipsHtml = "";
  const cachedAiTips = aiExploitTipsCache.get(p.playerName);
  if (cachedAiTips) {
    aiTipsHtml = buildAiTipsSection(cachedAiTips);
  } else if (isAuthenticated && p.hands >= 15) {
    aiTipsHtml = `<div class="popup-ai-tips">
      <button class="popup-ai-btn" id="aiTipsBtn" type="button">
        <span class="popup-ai-btn-icon">✨</span><span>AI Exploit Tips</span><span class="popup-ai-btn-cost">1 crédit</span>
      </button>
    </div>`;
  }

  // ── Positional stats ──
  let posHtml = "";
  if (p.byPosition && p.byPosition.length > 0) {
    /** @param {number|null} v */
    const fmt = (v) => (v == null ? "—" : String(Math.round(v)));
    let posRows = "";
    for (const ps of p.byPosition) {
      posRows += `<tr>
        <td class="popup-pos-label">${esc(ps.position)}</td>
        <td class="popup-pos-val">${fmt(ps.vpip)}</td>
        <td class="popup-pos-val">${fmt(ps.pfr)}</td>
        <td class="popup-pos-val">${fmt(ps.rfi)}</td>
        <td class="popup-pos-val">${fmt(ps.steal)}</td>
      </tr>`;
    }
    posHtml = `<div class="popup-positional">
      <div class="popup-pos-title">📍 Par position</div>
      <table class="popup-pos-table">
        <thead><tr><th></th><th>V</th><th>P</th><th>RFI</th><th>STL</th></tr></thead>
        <tbody>${posRows}</tbody>
      </table>
    </div>`;
  }

  // Player note from config.
  const note = playerNotes[p.playerName];
  const noteHtml = note
    ? `<div class="popup-note"><span class="popup-note-icon">📝</span><span class="popup-note-text">${esc(note)}</span></div>`
    : "";

  // Coaching summary — condensed weaknesses + primary exploit.
  let coachingHtml = "";
  const coaching = generateCoachingSummary(p, type);
  if (coaching) {
    const weakHtml =
      coaching.weaknesses.length > 0
        ? coaching.weaknesses
            .map(
              (w) =>
                `<div class="popup-coaching-item"><span class="popup-coaching-bullet">–</span>${esc(w)}</div>`,
            )
            .join("")
        : "";
    const exploitHtml = coaching.exploit
      ? `<div class="popup-coaching-exploit"><span class="popup-coaching-exploit-icon">🎯</span>${esc(coaching.exploit)}</div>`
      : "";
    coachingHtml = `<div class="popup-coaching">
      <div class="popup-coaching-title">🧠 Coaching</div>
      ${weakHtml}${exploitHtml}
    </div>`;
  }

  popupEl.innerHTML =
    headerHtml +
    statsHtml +
    posHtml +
    noteHtml +
    coachingHtml +
    tipsHtml +
    aiTipsHtml;
  popupEl.classList.remove("hidden");

  // AI tips button handler.
  const aiTipsBtn = document.getElementById("aiTipsBtn");
  if (aiTipsBtn) {
    aiTipsBtn.addEventListener("click", () => requestAiExploitTips(p), {
      once: true,
    });
  }

  // Position: next to the stat box, prefer right side, flip if off-screen.
  const boxRect = anchor.getBoundingClientRect();
  const winW = window.innerWidth;
  const winH = window.innerHeight;
  const popW = 260;
  const popH = Math.min(380, popupEl.scrollHeight);
  let left = boxRect.right + 8;
  let top = boxRect.top;
  // Flip left if it overflows right.
  if (left + popW > winW - 8) left = boxRect.left - popW - 8;
  // Clamp vertical.
  if (top + popH > winH - 8) top = winH - popH - 8;
  if (top < 8) top = 8;

  popupEl.style.left = `${left}px`;
  popupEl.style.top = `${top}px`;

  // Close button.
  const closeBtn2 = document.getElementById("popupClose");
  if (closeBtn2)
    closeBtn2.addEventListener("click", closePopup, { once: true });
}

// Close popup on click outside.
document.addEventListener("mousedown", (e) => {
  if (openPopupPlayer && !popupEl.contains(/** @type {Node} */ (e.target))) {
    const clickedBox = /** @type {HTMLElement} */ (e.target).closest(
      ".stat-box",
    );
    if (!clickedBox) closePopup();
  }
});

// Click-through toggle for popup.
popupEl.addEventListener("mouseenter", () => {
  // @ts-ignore
  window.nutsiq.setIgnoreMouse(false);
});
popupEl.addEventListener("mouseleave", () => {
  if (!openPopupPlayer) {
    // @ts-ignore
    window.nutsiq.setIgnoreMouse(true);
  }
});

// ────────────────────────────────────────────
// AI exploit tips
// ────────────────────────────────────────────

/** Build a concise stats summary for the AI prompt. @param {PlayerStats} p @returns {string} */
function buildStatsTextForAi(p) {
  const fmt = (/** @type {number|null} */ v) =>
    v == null ? "N/A" : `${Math.round(v)}%`;
  const fmtR = (/** @type {number|null} */ v) =>
    v == null ? "N/A" : v.toFixed(1);
  return [
    `Hands: ${p.hands}`,
    `VPIP: ${fmt(p.vpip)}, PFR: ${fmt(p.pfr)}, 3-Bet: ${fmt(p.threeBet)}`,
    `RFI: ${fmt(p.rfi)}, Steal: ${fmt(p.steal)}, Fold to 3-Bet: ${fmt(p.foldToThreeBet)}`,
    `C-bet Flop: ${fmt(p.cbetFlop)}, Fold to C-bet Flop: ${fmt(p.foldToCbetFlop)}`,
    `C-bet Turn: ${fmt(p.cbetTurn)}, Fold to C-bet Turn: ${fmt(p.foldToCbetTurn)}`,
    `WTSD: ${fmt(p.wtsd)}, W$SD: ${fmt(p.wsd)}, AF: ${fmtR(p.af)}`,
    `Squeeze: ${fmt(p.squeeze)}, Check-Raise Flop: ${fmt(p.checkRaiseFlop)}`,
    `Donk Bet Flop: ${fmt(p.donkBetFlop)}, Probe Bet Turn: ${fmt(p.probeBetTurn)}`,
  ].join("\n");
}

/**
 * Render the AI tips text as a styled section.
 * @param {string} tipsText
 * @returns {string}
 */
function buildAiTipsSection(tipsText) {
  const lines = tipsText
    .split("\n")
    .map((l) => l.trim())
    .filter((l) => l.length > 0);
  let html = '<div class="popup-ai-tips popup-ai-tips-result">';
  html +=
    '<div class="popup-ai-tips-header"><span class="popup-ai-tips-icon">✨</span><span>AI Exploit Tips</span></div>';
  for (const line of lines) {
    html += `<div class="popup-ai-tip-line">${esc(line)}</div>`;
  }
  html += "</div>";
  return html;
}

/**
 * Request AI exploit tips for a player and update the popup.
 * @param {PlayerStats} p
 */
async function requestAiExploitTips(p) {
  const container = document.querySelector(".popup-ai-tips");
  if (!container) return;

  // Show loading state.
  container.innerHTML =
    '<div class="popup-ai-tips-loading"><span class="popup-ai-loading-dot"></span><span>Analyse en cours…</span></div>';

  try {
    const statsText = buildStatsTextForAi(p);
    // @ts-ignore
    const tips = await window.nutsiq.generateExploitTips(statsText);
    if (tips) {
      aiExploitTipsCache.set(p.playerName, tips);
      // Replace the container with the result (only if popup is still showing this player).
      if (openPopupPlayer === p.playerName) {
        container.outerHTML = buildAiTipsSection(tips);
      }
    } else {
      container.innerHTML =
        '<div class="popup-ai-tips-error">Indisponible — vérifiez vos crédits</div>';
    }
  } catch {
    container.innerHTML =
      '<div class="popup-ai-tips-error">Erreur de connexion</div>';
  }
}

// ────────────────────────────────────────────
// Coaching summary — condensed weaknesses + primary exploit
// ────────────────────────────────────────────
/**
 * Generate a compact coaching summary for the popup overlay.
 * @param {PlayerStats} p
 * @param {string} type
 * @returns {{ weaknesses: string[], exploit: string } | null}
 */
function generateCoachingSummary(p, type) {
  if (p.hands < MIN_HANDS_FOR_TYPE) return null;
  const vpip = p.vpip ?? 0;
  const pfr = p.pfr ?? 0;
  const gap = vpip - pfr;
  const af = p.af ?? 1.5;

  /** @type {string[]} */
  const weaknesses = [];

  if (vpip > 35) weaknesses.push(`VPIP trop large (${Math.round(vpip)})`);
  if (vpip < 15) weaknesses.push(`Trop serré (VPIP ${Math.round(vpip)})`);
  if (gap > 15) weaknesses.push(`Calling station (gap ${Math.round(gap)}pts)`);
  if (pfr < 10 && vpip > 25)
    weaknesses.push(`Ne relance pas (PFR ${Math.round(pfr)})`);
  if (af < 0.8) weaknesses.push(`Très passif postflop (AF ${af.toFixed(1)})`);
  if (af > 4) weaknesses.push(`Hyper agressif (AF ${af.toFixed(1)})`);
  if (p.foldToThreeBet != null && p.foldToThreeBet > 70)
    weaknesses.push(`Fold trop aux 3-bets (${Math.round(p.foldToThreeBet)}%)`);
  if (p.cbetFlop != null && p.cbetFlop > 80)
    weaknesses.push(`C-bet excessif (${Math.round(p.cbetFlop)}%)`);
  if (p.wtsd != null && p.wtsd > 35)
    weaknesses.push(`Showdown monkey (WTSD ${Math.round(p.wtsd)}%)`);
  if (p.wtsd != null && p.wtsd < 18)
    weaknesses.push(`Fold trop postflop (WTSD ${Math.round(p.wtsd)}%)`);

  // Primary exploit based on type.
  let exploit = "";
  if (type === "fish" || type === "whale") {
    exploit = "Value bet large et fréquent — il call trop";
  } else if (type === "nit" || type === "rock") {
    exploit = "Voler ses blinds, respecter ses raises";
  } else if (type === "tag") {
    exploit = "Jouer en position, float ses c-bets IP";
  } else if (type === "lag") {
    exploit = "Élargir les calls en position, check-raise les boards connectés";
  } else if (type === "maniac") {
    exploit = "Resserrer les bluffs, trap les monstres";
  } else if (p.foldToThreeBet != null && p.foldToThreeBet > 65) {
    exploit = "3-bet light profitable";
  } else if (p.foldToCbetFlop != null && p.foldToCbetFlop > 60) {
    exploit = "C-bet fréquent — il fold souvent";
  }

  if (weaknesses.length === 0 && !exploit) return null;
  return { weaknesses: weaknesses.slice(0, 3), exploit };
}

// ────────────────────────────────────────────
// Exploit tips engine — rule-based, no AI
// ────────────────────────────────────────────
/** @param {PlayerStats} p @param {string} type @returns {{ icon: string, text: string }[]} */
function generateExploitTips(p, type) {
  /** @type {{ icon: string, text: string }[]} */
  const tips = [];
  if (p.hands < 10) return tips; // Not enough data.

  // Fold to 3-bet exploits.
  if (p.foldToThreeBet != null && p.foldToThreeBet >= 70) {
    tips.push({
      icon: "🎯",
      text: `Fold to 3-bet <strong>${Math.round(p.foldToThreeBet)}%</strong> → 3-bet light profitable`,
    });
  } else if (p.foldToThreeBet != null && p.foldToThreeBet <= 35) {
    tips.push({
      icon: "⚠️",
      text: `Fold to 3-bet <strong>${Math.round(p.foldToThreeBet)}%</strong> → 3-bet value only`,
    });
  }

  // C-bet exploits.
  if (p.cbetFlop != null && p.cbetFlop >= 75) {
    tips.push({
      icon: "🛡️",
      text: `C-bet <strong>${Math.round(p.cbetFlop)}%</strong> → raise ou float les flops secs`,
    });
  }
  if (p.foldToCbetFlop != null && p.foldToCbetFlop >= 65) {
    tips.push({
      icon: "💰",
      text: `Fold to CB <strong>${Math.round(p.foldToCbetFlop)}%</strong> → c-bet large profitable`,
    });
  }

  // VPIP/PFR gap (calling station).
  if (p.vpip != null && p.pfr != null) {
    const gap = p.vpip - p.pfr;
    if (gap > 20 && p.vpip > 35) {
      tips.push({
        icon: "🐟",
        text: `Écart VPIP-PFR <strong>${Math.round(gap)}pts</strong> → calling station, value bet large`,
      });
    }
  }

  // Passive postflop.
  if (p.af != null && p.af < 0.8 && p.hands >= 15) {
    tips.push({
      icon: "😴",
      text: `AF <strong>${p.af.toFixed(1)}</strong> très passif → ses raises = strong, fold face aux raises`,
    });
  } else if (p.af != null && p.af > 3.5 && p.hands >= 15) {
    tips.push({
      icon: "🔥",
      text: `AF <strong>${p.af.toFixed(1)}</strong> hyper agressif → trap et call down plus large`,
    });
  }

  // Steal exploit.
  if (p.steal != null && p.steal >= 45) {
    tips.push({
      icon: "🪖",
      text: `Steal <strong>${Math.round(p.steal)}%</strong> → 3-bet défensif en BB`,
    });
  }

  // WTSD exploits.
  if (p.wtsd != null && p.wtsd >= 35 && p.hands >= 15) {
    tips.push({
      icon: "👀",
      text: `WTSD <strong>${Math.round(p.wtsd)}%</strong> → showdown monkey, bluff peu, value bet thin`,
    });
  } else if (p.wtsd != null && p.wtsd <= 20 && p.hands >= 15) {
    tips.push({
      icon: "💨",
      text: `WTSD <strong>${Math.round(p.wtsd)}%</strong> → fold souvent postflop, multi-barrel profitable`,
    });
  }

  // Nit/Rock advice.
  if (type === "nit" || type === "rock") {
    tips.push({
      icon: "🧊",
      text: `Joueur serré → respecter ses raises, voler ses blinds`,
    });
  }

  // Maniac advice.
  if (type === "maniac") {
    tips.push({
      icon: "💀",
      text: `Maniac → élargir les calls, resserrer les bluffs, le laisser se pendre`,
    });
  }

  return tips.slice(0, 4); // Max 4 tips.
}

// ────────────────────────────────────────────
// Color helpers for popup stats
// ────────────────────────────────────────────
/** @param {number|null} v @returns {string} */
function vpipColor(v) {
  return v == null
    ? ""
    : v > 40
      ? "hot"
      : v > 30
        ? "warm"
        : v < 15
          ? "cold"
          : "";
}
/** @param {number|null} v @returns {string} */
function pfrColor(v) {
  return v == null ? "" : v > 25 ? "warm" : v < 10 ? "cool" : "";
}
/** @param {number|null} v @returns {string} */
function threeBetColor(v) {
  return v == null ? "" : v > 12 ? "warm" : v < 4 ? "cool" : "";
}
/** @param {number|null} v @returns {string} */
function foldToThreeBetColor(v) {
  return v == null ? "" : v > 70 ? "hot" : v < 35 ? "cool" : "";
}
/** @param {number|null} v @returns {string} */
function stealColor(v) {
  return v == null ? "" : v > 40 ? "warm" : v < 20 ? "cool" : "";
}
/** @param {number|null} v @returns {string} */
function cbetColor(v) {
  return v == null ? "" : v > 75 ? "warm" : v < 40 ? "cool" : "";
}
/** @param {number|null} v @returns {string} */
function wtsdColor(v) {
  return v == null ? "" : v > 35 ? "warm" : v < 20 ? "cool" : "";
}
/** @param {number|null} v @returns {string} */
function afColor(v) {
  return v == null ? "" : v > 3 ? "warm" : v < 1 ? "cool" : "";
}

/** @param {string} type @returns {string} */
function typeFullLabel(type) {
  const labels = {
    // Backend domain types (authoritative)
    nit: "🧊 Nit",
    tag: "🎯 TAG",
    lag: "🔥 LAG",
    callingStation: "🐟 Fish",
    maniac: "💀 Maniac",
    shark: "🦈 Shark",
    // Legacy JS types
    fish: "🐟 Fish",
    whale: "🐳 Whale",
    rock: "🪨 Rock",
  };
  return labels[type] || "";
}

/**
 * Returns the player's classification type, preferring the server-provided value.
 * @param {PlayerStats} p @param {number} [maxPlayers] @returns {string}
 */
function getPlayerType(p, maxPlayers) {
  if (p.type && p.type !== "unknown") return p.type;
  return classifyPlayer(p, maxPlayers);
}

// ────────────────────────────────────────────
// Classification & colors
// Format-aware: Spin/3-max (≤ 4 players) uses wider thresholds.
// ────────────────────────────────────────────

/**
 * Thresholds per format family.
 * @typedef {{ whale: [number, number], fish: [number, number], nit: [number, number], rock: [number, number], tag: [number, number, number], lag: [number, number, number], maniac: [number, number] }} ClassifyThresholds
 */
/** @type {ClassifyThresholds} — [vpip>, pfr<] or [vpipMin, vpipMax, gapMax] */
const THRESHOLDS_6MAX = {
  whale:  [50, 15],       // vpip > 50, pfr < 15
  fish:   [40, 12],       // vpip > 40, pfr < 12
  nit:    [15, 12],       // vpip < 15, pfr < 12
  rock:   [22, 18],       // vpip < 22, pfr < 18
  tag:    [15, 25, 8],    // vpip 15-25, gap < 8
  lag:    [25, 50, 10],   // vpip 25-50, gap < 10
  maniac: [40, 25],       // vpip > 40, pfr > 25
};
/** @type {ClassifyThresholds} */
const THRESHOLDS_FR = {
  whale:  [40, 12],       // vpip > 40, pfr < 12
  fish:   [30, 10],       // vpip > 30, pfr < 10
  nit:    [10, 8],        // vpip < 10, pfr < 8
  rock:   [16, 13],       // vpip < 16, pfr < 13
  tag:    [10, 20, 6],    // vpip 10-20, gap < 6
  lag:    [20, 40, 8],    // vpip 20-40, gap < 8
  maniac: [35, 20],       // vpip > 35, pfr > 20
};
/** @type {ClassifyThresholds} */
const THRESHOLDS_SPIN = {
  whale:  [65, 20],       // vpip > 65, pfr < 20
  fish:   [55, 18],       // vpip > 55, pfr < 18
  nit:    [25, 20],       // vpip < 25, pfr < 20
  rock:   [30, 25],       // vpip < 30, pfr < 25
  tag:    [25, 38, 8],    // vpip 25-38, gap < 8
  lag:    [35, 60, 18],   // vpip 35-60, gap < 18
  maniac: [55, 40],       // vpip > 55, pfr > 40
};

/** @param {PlayerStats} p @param {number} [maxPlayers] @returns {string} */
function classifyPlayer(p, maxPlayers) {
  if (p.hands < MIN_HANDS_FOR_TYPE) return "unknown";
  const vpip = p.vpip != null ? p.vpip : 0;
  const pfr = p.pfr != null ? p.pfr : 0;
  const gap = vpip - pfr;
  const t = maxPlayers != null && maxPlayers <= 4
    ? THRESHOLDS_SPIN
    : maxPlayers != null && maxPlayers >= 7
      ? THRESHOLDS_FR
      : THRESHOLDS_6MAX;

  if (vpip > t.whale[0] && pfr < t.whale[1]) return "whale";
  if (vpip > t.fish[0] && pfr < t.fish[1]) return "fish";
  if (vpip < t.nit[0] && pfr < t.nit[1]) return "nit";
  if (vpip < t.rock[0] && pfr < t.rock[1]) return "rock";
  if (vpip >= t.tag[0] && vpip <= t.tag[1] && gap < t.tag[2]) return "tag";
  if (vpip > t.lag[0] && vpip <= t.lag[1] && gap < t.lag[2]) return "lag";
  if (vpip > t.maniac[0] && pfr > t.maniac[1]) return "maniac";
  return "unknown";
}

/** @param {string} type */
function typeEmoji(type) {
  const map = {
    nit: "🧊",
    tag: "🎯",
    lag: "🔥",
    callingStation: "🐟",
    maniac: "💀",
    shark: "🦈",
    fish: "🐟",
    whale: "🐳",
    rock: "🪨",
  };
  return map[type] || "";
}

/** @param {number|null} vpip @returns {string} */
function getCoreColor(vpip) {
  if (vpip == null) return "";
  if (vpip > 40) return "hot";
  if (vpip > 30) return "warm";
  if (vpip < 15) return "cold";
  return "";
}

/** @param {string} s */
function esc(s) {
  const d = document.createElement("div");
  d.textContent = s;
  return d.innerHTML;
}

// ────────────────────────────────────────────
// Click-through for badge & alert
// ────────────────────────────────────────────
overlayBadge.addEventListener("mouseenter", () => {
  // @ts-ignore
  window.nutsiq.setIgnoreMouse(false);
});
overlayBadge.addEventListener("mouseleave", () => {
  // @ts-ignore
  window.nutsiq.setIgnoreMouse(true);
});

// ────────────────────────────────────────────
// Tracking error (macOS Accessibility)
// ────────────────────────────────────────────
const accessAlert = /** @type {HTMLElement} */ (
  document.getElementById("accessAlert")
);

// @ts-ignore — exposed via preload
if (window.nutsiq.onTrackingError) {
  // @ts-ignore
  window.nutsiq.onTrackingError((/** @type {string} */ reason) => {
    if (reason === "accessibility") {
      accessAlert.classList.remove("hidden");
    }
  });
}

// ────────────────────────────────────────────
// Config change listener (from companion settings)
// ────────────────────────────────────────────
// @ts-ignore
if (window.nutsiq.onConfigChanged) {
  // @ts-ignore
  window.nutsiq.onConfigChanged((/** @type {any} */ config) => {
    if (config?.notes && typeof config.notes === "object")
      playerNotes = config.notes;
    if (Array.isArray(config?.overlayStats) && config.overlayStats.length > 0) {
      activeOverlayStats = config.overlayStats.filter(
        (/** @type {string} */ k) => OVERLAY_STATS.some((s) => s.key === k),
      );
      if (activeOverlayStats.length === 0)
        activeOverlayStats = [...DEFAULT_OVERLAY_STAT_KEYS];
    }
    applyOverlayConfig(config);
    render(); // Re-render to apply visual changes.
  });
}

// ────────────────────────────────────────────
// Responsive scaling — stat boxes adapt to window size
// ────────────────────────────────────────────
const REFERENCE_WIDTH = 1000;

function updateOverlayScale() {
  const scale = Math.max(0.55, Math.min(1.5, window.innerWidth / REFERENCE_WIDTH));
  document.documentElement.style.setProperty("--overlay-scale", String(scale));
}

window.addEventListener("resize", updateOverlayScale);
updateOverlayScale();

// ────────────────────────────────────────────
// Init
// ────────────────────────────────────────────
(async () => {
  await loadConfig();
  connect();
})();
