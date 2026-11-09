// @ts-check
"use strict";

/** @typedef {{ position: string, hands: number, vpip: number|null, pfr: number|null, rfi: number|null, steal: number|null }} PositionalStats */
/** @typedef {{ hands: number, vpip: number, pfr: number, rfiOpportunity: number, rfi: number, stealOpportunity: number, steal: number, threeBetOpportunity: number, threeBet: number, foldToThreeBetOpportunity: number, foldToThreeBet: number, sawFlop: number, cbetFlopOpportunity: number, cbetFlop: number, foldToCbetFlopOpportunity: number, foldToCbetFlop: number, wentToShowdown: number, wonAtShowdown: number, postflopAggressive: number, postflopDecisions: number, squeezeOpportunity: number, squeeze: number, cbetTurnOpportunity: number, cbetTurn: number, foldToCbetTurnOpportunity: number, foldToCbetTurn: number, checkRaiseFlopOpportunity: number, checkRaiseFlop: number, donkBetFlopOpportunity: number, donkBetFlop: number, probeBetTurnOpportunity: number, probeBetTurn: number, predominantMaxSeats: number }} PlayerStatCounts */
/** @typedef {{ playerName: string, hands: number, vpip: number|null, pfr: number|null, rfi: number|null, steal: number|null, threeBet: number|null, foldToThreeBet: number|null, cbetFlop: number|null, foldToCbetFlop: number|null, wtsd: number|null, wsd: number|null, af: number|null, squeeze: number|null, cbetTurn: number|null, foldToCbetTurn: number|null, checkRaiseFlop: number|null, donkBetFlop: number|null, probeBetTurn: number|null, type: string|null, confidence: string|null, seatNumber: number|null, byPosition: PositionalStats[]|null, counts: PlayerStatCounts|null }} PlayerStats */
/** @typedef {{ table: string, players: PlayerStats[] }} TableSnapshot */
/** @typedef {{ key: string, label: string, field: keyof PlayerStats, color?: (v: number|null) => string, isRatio?: boolean }} StatDef */
/** @typedef {{ profile: string, customStats: string[], notes: Record<string, string>, overlayFontSize: number, overlayOpacity: number, overlayStats: string[], hhDirectories: Record<string, string>, alertTypes: Record<string, boolean>, alertCooldown: number, alertSound: boolean, aiAutoNote: boolean }} HudConfig */

const WS_URL = "ws://localhost:9876/";
const RECONNECT_DELAY = 2000;
const MIN_HANDS_FOR_TYPE = 15;
/** Tables active in the last N ms are considered live. */
const ACTIVE_TABLE_TTL = 10 * 60 * 1000; // 10 minutes

// ────────────────────────────────────────────
// Stats catalog — single source of truth
// ────────────────────────────────────────────
/** @type {StatDef[]} */
const ALL_STATS = [
  { key: "vpip", label: "VPIP", field: "vpip", color: vpipColor },
  { key: "pfr", label: "PFR", field: "pfr", color: pfrColor },
  { key: "3bet", label: "3Bet", field: "threeBet", color: threeBetColor },
  { key: "f3b", label: "F3B", field: "foldToThreeBet" },
  { key: "rfi", label: "RFI", field: "rfi" },
  { key: "stl", label: "STL", field: "steal", color: stealColor },
  { key: "cb", label: "CB", field: "cbetFlop" },
  { key: "fcb", label: "FCB", field: "foldToCbetFlop" },
  { key: "wtsd", label: "WTSD", field: "wtsd" },
  { key: "wsd", label: "W$SD", field: "wsd" },
  { key: "af", label: "AF", field: "af", color: afColor, isRatio: true },
  { key: "sqz", label: "SQZ", field: "squeeze" },
  { key: "cbt", label: "CBT", field: "cbetTurn" },
  { key: "fcbt", label: "FCBT", field: "foldToCbetTurn" },
  { key: "crf", label: "CRF", field: "checkRaiseFlop" },
  { key: "dnk", label: "DNK", field: "donkBetFlop" },
  { key: "prb", label: "PRB", field: "probeBetTurn" },
];

/** @type {Record<string, { num: string, denom: string }>} stat key → counts fields for (n/N) display */
const STAT_SAMPLES = {
  vpip: { num: "vpip", denom: "hands" },
  pfr: { num: "pfr", denom: "hands" },
  "3bet": { num: "threeBet", denom: "threeBetOpportunity" },
  f3b: { num: "foldToThreeBet", denom: "foldToThreeBetOpportunity" },
  rfi: { num: "rfi", denom: "rfiOpportunity" },
  stl: { num: "steal", denom: "stealOpportunity" },
  cb: { num: "cbetFlop", denom: "cbetFlopOpportunity" },
  fcb: { num: "foldToCbetFlop", denom: "foldToCbetFlopOpportunity" },
  wtsd: { num: "wentToShowdown", denom: "sawFlop" },
  wsd: { num: "wonAtShowdown", denom: "wentToShowdown" },
  af: { num: "postflopAggressive", denom: "postflopDecisions" },
  sqz: { num: "squeeze", denom: "squeezeOpportunity" },
  cbt: { num: "cbetTurn", denom: "cbetTurnOpportunity" },
  fcbt: { num: "foldToCbetTurn", denom: "foldToCbetTurnOpportunity" },
  crf: { num: "checkRaiseFlop", denom: "checkRaiseFlopOpportunity" },
  dnk: { num: "donkBetFlop", denom: "donkBetFlopOpportunity" },
  prb: { num: "probeBetTurn", denom: "probeBetTurnOpportunity" },
};

/**
 * Returns sample text for a stat, e.g. "(5/40)" or "(12 dec.)" for AF.
 * @param {string} key stat key from ALL_STATS
 * @param {PlayerStatCounts|null|undefined} counts raw counters
 * @returns {string}
 */
function getSampleText(key, counts) {
  if (!counts) return "";
  const mapping = STAT_SAMPLES[key];
  if (!mapping) return "";
  const d = counts[mapping.denom] ?? 0;
  if (d === 0) return "";
  if (key === "af") return `(${d} dec.)`;
  const n = counts[mapping.num] ?? 0;
  return `(${n}/${d})`;
}

// ────────────────────────────────────────────
// HUD profiles
// ────────────────────────────────────────────
/** @type {Record<string, { name: string, desc: string, stats: string[] }>} */
const PROFILES = {
  essentiel: {
    name: "Essentiel",
    desc: "VPIP · PFR · 3Bet · AF — vue rapide",
    stats: ["vpip", "pfr", "3bet", "af"],
  },
  standard: {
    name: "Standard",
    desc: "VPIP · PFR · 3Bet · F3B · Steal · CB · AF",
    stats: ["vpip", "pfr", "3bet", "f3b", "stl", "cb", "af"],
  },
  complet: {
    name: "Complet",
    desc: "Toutes les stats — analyse détaillée",
    stats: ALL_STATS.map((s) => s.key),
  },
  tournoi: {
    name: "Tournoi",
    desc: "VPIP · PFR · RFI · Steal · 3Bet · F3B · WTSD · AF",
    stats: ["vpip", "pfr", "rfi", "stl", "3bet", "f3b", "wtsd", "af"],
  },
  custom: {
    name: "Personnalisé",
    desc: "Choisis tes stats",
    stats: ALL_STATS.map((s) => s.key), // default: all
  },
};

const PROFILE_ORDER = ["essentiel", "standard", "complet", "tournoi", "custom"];

// ────────────────────────────────────────────
// Config — active profile + custom stat selection
// ────────────────────────────────────────────
/** @type {HudConfig} */
const DEFAULT_OVERLAY_STATS = ["vpip", "pfr", "3bet", "af"];
const DEFAULT_ALERT_TYPES = {
  fish: true,
  tilt: true,
  "score-up": true,
  "score-down": true,
  steal: true,
  leak: true,
};
let hudConfig = {
  profile: "standard",
  customStats: ALL_STATS.map((s) => s.key),
  notes: /** @type {Record<string, string>} */ ({}),
  overlayFontSize: 12,
  overlayOpacity: 82,
  overlayStats: [...DEFAULT_OVERLAY_STATS],
  hhDirectories: /** @type {Record<string, string>} */ ({}),
  alertTypes: { ...DEFAULT_ALERT_TYPES },
  alertCooldown: 60,
  alertSound: true,
  aiAutoNote: true,
  taggedHands: /** @type {HandSummary[]} */ ([]),
};

async function loadConfig() {
  try {
    // @ts-ignore — exposed via preload
    const saved = await window.nutsiq.loadConfig();
    if (saved && saved.profile && PROFILES[saved.profile]) {
      hudConfig.profile = saved.profile;
    }
    if (
      saved &&
      Array.isArray(saved.customStats) &&
      saved.customStats.length > 0
    ) {
      hudConfig.customStats = saved.customStats.filter(
        (/** @type {string} */ k) => ALL_STATS.some((s) => s.key === k),
      );
    }
    if (saved && typeof saved.notes === "object" && saved.notes !== null) {
      hudConfig.notes = saved.notes;
    }
    if (saved && typeof saved.overlayFontSize === "number") {
      hudConfig.overlayFontSize = saved.overlayFontSize;
    }
    if (saved && typeof saved.overlayOpacity === "number") {
      hudConfig.overlayOpacity = saved.overlayOpacity;
    }
    if (
      saved &&
      Array.isArray(saved.overlayStats) &&
      saved.overlayStats.length > 0
    ) {
      hudConfig.overlayStats = saved.overlayStats.filter(
        (/** @type {string} */ k) => ALL_STATS.some((s) => s.key === k),
      );
    }
    if (
      saved &&
      typeof saved.hhDirectories === "object" &&
      saved.hhDirectories !== null
    ) {
      hudConfig.hhDirectories = saved.hhDirectories;
    } else if (
      saved &&
      typeof saved.hhDirectory === "string" &&
      saved.hhDirectory
    ) {
      // Migrate old single hhDirectory → per-room map (Winamax).
      hudConfig.hhDirectories = { winamax: saved.hhDirectory };
    }
    if (
      saved &&
      typeof saved.alertTypes === "object" &&
      saved.alertTypes !== null
    ) {
      hudConfig.alertTypes = { ...DEFAULT_ALERT_TYPES, ...saved.alertTypes };
    }
    if (saved && typeof saved.alertCooldown === "number") {
      hudConfig.alertCooldown = saved.alertCooldown;
    }
    if (saved && typeof saved.alertSound === "boolean") {
      hudConfig.alertSound = saved.alertSound;
    }
    if (saved && typeof saved.aiAutoNote === "boolean") {
      hudConfig.aiAutoNote = saved.aiAutoNote;
    }
    if (saved && Array.isArray(saved.taggedHands)) {
      hudConfig.taggedHands = saved.taggedHands.slice(0, 50);
    }
  } catch (e) {
    console.warn("[config] Load failed, using defaults:", e);
  }
}

async function saveConfig() {
  try {
    // @ts-ignore
    await window.nutsiq.saveConfig(hudConfig);
  } catch (e) {
    console.warn("[config] Save failed:", e);
  }
}

/** Returns the stat keys for the active profile. */
function getActiveStats() {
  if (hudConfig.profile === "custom") return hudConfig.customStats;
  return PROFILES[hudConfig.profile]?.stats ?? PROFILES.standard.stats;
}

/** Returns the grid column count based on stat count. */
function getGridColumns() {
  const count = getActiveStats().length;
  if (count <= 4) return 2;
  if (count <= 6) return 3;
  return 4;
}

// ────────────────────────────────────────────
// State
// ────────────────────────────────────────────
/** @type {Map<string, PlayerStats[]>} table name → players */
const tables = new Map();
/** @type {Map<string, number>} table name → last update timestamp */
const tableLastSeen = new Map();
let activeTable = /** @type {string|null} */ (null);
let heroName = /** @type {string|null} */ (null);
/** Number of players at the active table — drives format-aware classification. */
let currentMaxPlayers = 6;
function syncMaxPlayers() {
  // Max players across all active tables (drives format-aware classification).
  let max = 0;
  for (const name of getActiveTables()) {
    const p = tables.get(name);
    if (p && p.length > max) max = p.length;
  }
  currentMaxPlayers = max || 6;
}

/**
 * Merge all players from all active tables, deduplicated by name.
 * When a player appears on multiple tables, keep the entry with the most hands.
 * @returns {PlayerStats[]}
 */
function getAllPlayers() {
  /** @type {Map<string, PlayerStats>} */
  const merged = new Map();
  for (const name of getActiveTables()) {
    const players = tables.get(name);
    if (!players) continue;
    for (const p of players) {
      const existing = merged.get(p.playerName);
      if (!existing || p.hands > existing.hands) {
        merged.set(p.playerName, p);
      }
    }
  }
  return [...merged.values()];
}
/** @type {WebSocket|null} */
let ws = null;
let reconnectTimer = /** @type {number|null} */ (null);
let wsReconnectAttempt = 0;
let wsWasConnected = false;

// Alert detection state
/** @type {Map<string, Map<string, { type: string, vpip: number|null }>>} */
const prevPlayerState = new Map();
let prevTableScoreValue = /** @type {number|null} */ (null);
/** @type {{ id: number, icon: string, title: string, desc: string, colorType: string, timer: ReturnType<typeof setTimeout>|null }[]} */
const activeAlerts = [];
let alertIdCounter = 0;
/** @type {Map<string, number>} alert key → last fire timestamp */
const alertCooldowns = new Map();
const MAX_ALERTS = 3;
const ALERT_DURATION = 8000;
const ALERT_COOLDOWN_DEFAULT = 60000;
/** @type {{ icon: string, title: string, desc: string, colorType: string, time: number }[]} */
const alertHistory = [];
let unreadAlertCount = 0;
/** @type {Map<string, Record<string, number|null>>} playerName → previous stat values for trends */
const prevStatValues = new Map();

// Session state
/** @type {{ id: string, startedAt: string, endedAt: string|null, hands: number, tables: string[], vpip: number|null, pfr: number|null, af: number|null }|null} */
let currentSession = null;
/** @type {ReturnType<typeof setInterval>|null} */
let sessionDurationTimer = null;
/** @type {number|null} Timestamp of last handComplete received. */
let lastHandAt = null;

// Replayer state
/** @typedef {{ handId: string, table: string, smallBlind: number, bigBlind: number, buttonSeat: number, hero: string|null, heroCards: string[], board: string[], players: { name: string, seat: number, stack: number }[], actions: { street: string, player: string, type: string, amount: number, allIn: boolean }[], results: { player: string, amount: number }[] }} HandSummary */
/** @type {HandSummary|null} */
let lastHand = null;
let replayerStreet = 0;
let replayerVisible = true;

// Dashboard state
/** @type {{ t: number, vpip: number|null, pfr: number|null }[]} */
const dashStatsSeries = [];
/** @type {{ t: number, score: number }[]} */
const dashScoreSeries = [];
const DASH_MAX_POINTS = 120; // cap at ~120 data points
/** @type {HandSummary[]} */
const sessionHands = [];
const DASH_MAX_HANDS = 100;

// ────────────────────────────────────────────
// DOM refs
// ────────────────────────────────────────────
const statusDot = /** @type {HTMLElement} */ (
  document.getElementById("statusDot")
);
const statusText = /** @type {HTMLElement} */ (
  document.getElementById("statusText")
);
const statusInfo = /** @type {HTMLElement} */ (
  document.getElementById("statusInfo")
);
const playersContainer = /** @type {HTMLElement} */ (
  document.getElementById("playersContainer")
);
const emptyState = document.getElementById("emptyState");
const settingsPanel = /** @type {HTMLElement} */ (
  document.getElementById("settingsPanel")
);
const settingsBtn = /** @type {HTMLElement} */ (
  document.getElementById("settingsBtn")
);
const settingsClose = /** @type {HTMLElement} */ (
  document.getElementById("settingsClose")
);
const profileListEl = /** @type {HTMLElement} */ (
  document.getElementById("profileList")
);
const customSection = /** @type {HTMLElement} */ (
  document.getElementById("customSection")
);
const statTogglesEl = /** @type {HTMLElement} */ (
  document.getElementById("statToggles")
);
const tableScoreEl = /** @type {HTMLElement} */ (
  document.getElementById("tableScore")
);
const tsNumber = /** @type {HTMLElement} */ (
  document.getElementById("tsNumber")
);
const tsTag = /** @type {HTMLElement} */ (document.getElementById("tsTag"));
const tsGaugeFill = /** @type {HTMLElement} */ (
  document.getElementById("tsGaugeFill")
);
const alertsContainer = /** @type {HTMLElement} */ (
  document.getElementById("alertsContainer")
);
const notifBtn = /** @type {HTMLElement} */ (
  document.getElementById("notifBtn")
);
const notifBadge = /** @type {HTMLElement} */ (
  document.getElementById("notifBadge")
);
const notifPanel = /** @type {HTMLElement} */ (
  document.getElementById("notifPanel")
);
const notifList = /** @type {HTMLElement} */ (
  document.getElementById("notifList")
);
const notifClearBtn = /** @type {HTMLElement} */ (
  document.getElementById("notifClearBtn")
);
const hhRoomsContainer = /** @type {HTMLElement} */ (
  document.getElementById("hhRoomsContainer")
);
const sessionBar = /** @type {HTMLElement} */ (
  document.getElementById("sessionBar")
);
const sessionDurationEl = /** @type {HTMLElement} */ (
  document.getElementById("sessionDuration")
);
const sessionHandsEl = /** @type {HTMLElement} */ (
  document.getElementById("sessionHands")
);
const sessionStatsEl = /** @type {HTMLElement} */ (
  document.getElementById("sessionStats")
);
const sessionContextEl = /** @type {HTMLElement} */ (
  document.getElementById("sessionContext")
);
const alertTypeTogglesEl = /** @type {HTMLElement} */ (
  document.getElementById("alertTypeToggles")
);
const alertCooldownEl = /** @type {HTMLInputElement} */ (
  document.getElementById("alertCooldown")
);
const alertCooldownVal = /** @type {HTMLElement} */ (
  document.getElementById("alertCooldownVal")
);
const alertSoundToggle = /** @type {HTMLElement} */ (
  document.getElementById("alertSoundToggle")
);
const overlayStatTogglesEl = /** @type {HTMLElement} */ (
  document.getElementById("overlayStatToggles")
);
const coachingModal = /** @type {HTMLElement} */ (
  document.getElementById("coachingModal")
);
const coachingTitle = /** @type {HTMLElement} */ (
  document.getElementById("coachingTitle")
);
const coachingBody = /** @type {HTMLElement} */ (
  document.getElementById("coachingBody")
);
const coachingClose = /** @type {HTMLElement} */ (
  document.getElementById("coachingClose")
);
const recapModal = /** @type {HTMLElement} */ (
  document.getElementById("recapModal")
);
const recapBody = /** @type {HTMLElement} */ (
  document.getElementById("recapBody")
);
const recapCloseBtn = /** @type {HTMLElement} */ (
  document.getElementById("recapClose")
);
const playerDetailEl = /** @type {HTMLElement} */ (
  document.getElementById("playerDetail")
);
const pdNameEl = /** @type {HTMLElement} */ (document.getElementById("pdName"));
const pdMetaEl = /** @type {HTMLElement} */ (document.getElementById("pdMeta"));
const pdBodyEl = /** @type {HTMLElement} */ (document.getElementById("pdBody"));
const pdCloseEl = /** @type {HTMLElement} */ (
  document.getElementById("pdClose")
);
const replayerEl = document.getElementById("replayer");
const replayerHandId = document.getElementById("replayerHandId");
const replayerBlinds = document.getElementById("replayerBlinds");
const replayerHeroCards = document.getElementById("replayerHeroCards");
const replayerBoard = document.getElementById("replayerBoard");
const replayerActions = document.getElementById("replayerActions");
const replayerResults = document.getElementById("replayerResults");
const replayerCloseBtn = document.getElementById("replayerClose");
const replayerTagBtn = document.getElementById("replayerTag");
const taggedBtn = /** @type {HTMLElement} */ (
  document.getElementById("taggedBtn")
);
const taggedBadge = /** @type {HTMLElement} */ (
  document.getElementById("taggedBadge")
);
const taggedPanel = /** @type {HTMLElement} */ (
  document.getElementById("taggedPanel")
);
const taggedList = /** @type {HTMLElement} */ (
  document.getElementById("taggedList")
);
const taggedClearBtn = /** @type {HTMLElement} */ (
  document.getElementById("taggedClearBtn")
);
const sessionsListEl = /** @type {HTMLElement} */ (
  document.getElementById("sessionsList")
);
const osFontSize = /** @type {HTMLInputElement} */ (
  document.getElementById("osFontSize")
);
const osFontSizeVal = /** @type {HTMLElement} */ (
  document.getElementById("osFontSizeVal")
);
const osOpacity = /** @type {HTMLInputElement} */ (
  document.getElementById("osOpacity")
);
const osOpacityVal = /** @type {HTMLElement} */ (
  document.getElementById("osOpacityVal")
);

// Dashboard DOM refs
const dashStatsChartEl = document.getElementById("dashStatsChart");
const dashDonutChartEl = document.getElementById("dashDonutChart");
const dashScoreChartEl = document.getElementById("dashScoreChart");
const dashCoachEl = /** @type {HTMLElement} */ (
  document.getElementById("dashCoach")
);
const dashTimelineEl = /** @type {HTMLElement} */ (
  document.getElementById("dashTimeline")
);
const dashAlertCountEl = /** @type {HTMLElement} */ (
  document.getElementById("dashAlertCount")
);
const dashPositionEl = /** @type {HTMLElement} */ (
  document.getElementById("dashPosition")
);
const dashPositionBodyEl = /** @type {HTMLElement} */ (
  document.getElementById("dashPositionBody")
);
const dashHandsListEl = /** @type {HTMLElement} */ (
  document.getElementById("dashHandsList")
);
const dashHandsCountEl = /** @type {HTMLElement} */ (
  document.getElementById("dashHandsCount")
);
const dashHandsTableFilter = /** @type {HTMLSelectElement} */ (
  document.getElementById("dashHandsTableFilter")
);
const dashHandsPlayerFilter = /** @type {HTMLInputElement} */ (
  document.getElementById("dashHandsPlayerFilter")
);

// ────────────────────────────────────────────
// WebSocket
// ────────────────────────────────────────────
function connect() {
  if (
    ws &&
    (ws.readyState === WebSocket.OPEN || ws.readyState === WebSocket.CONNECTING)
  )
    return;

  setStatus("connecting", "Connexion…");
  ws = new WebSocket(WS_URL);

  ws.onopen = () => {
    const wasReconnect = wsWasConnected;
    wsReconnectAttempt = 0;
    wsWasConnected = true;
    setStatus("connected", wasReconnect ? "Reconnecté ✓" : "Connecté");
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
      console.error("[ws] Parse error:", e);
    }
  };

  ws.onclose = () => {
    wsReconnectAttempt++;
    if (wsReconnectAttempt <= 1) {
      setStatus("error", "Déconnecté — reconnexion…");
    } else {
      setStatus("error", `Déconnecté — tentative ${wsReconnectAttempt}…`);
    }
    scheduleReconnect();
  };

  ws.onerror = () => {
    // onclose will fire after this.
  };
}

function scheduleReconnect() {
  if (reconnectTimer) return;
  reconnectTimer = /** @type {any} */ (
    setTimeout(() => {
      reconnectTimer = null;
      connect();
    }, RECONNECT_DELAY)
  );
}

/** @param {'connected'|'connecting'|'error'} state @param {string} text */
function setStatus(state, text) {
  statusDot.dataset.state = state;
  statusText.textContent = text;
}

// ────────────────────────────────────────────
// Message handling
// ────────────────────────────────────────────
/** @param {any} msg */
function handleMessage(msg) {
  switch (msg.type) {
    case "init":
      heroName = msg.hero;
      tables.clear();
      tableLastSeen.clear();
      for (const t of msg.tables || []) {
        tables.set(t.table, t.players);
        tableLastSeen.set(t.table, Date.now());
      }
      activeTable = tables.size > 0 ? tables.keys().next().value : null;
      syncMaxPlayers();
      currentSession = msg.session || null;
      updateInfo();
      renderTableTabs();
      renderPlayers();
      renderTableScore();
      renderSession();
      // Seed alert tracking so first tableUpdate doesn't fire false positives.
      prevPlayerState.clear();
      for (const t of msg.tables || []) {
        const m = new Map();
        for (const p of t.players) {
          if (p.playerName !== heroName)
            m.set(p.playerName, {
              type: getPlayerType(p),
              vpip: p.vpip,
            });
        }
        prevPlayerState.set(t.table, m);
      }
      {
        const allP = getAllPlayers();
        if (allP.length > 0) prevTableScoreValue = computeTableScore(allP);
      }
      dashRecordStats();
      dashRecordScore();
      renderDashboard();
      break;

    case "tableUpdate": {
      // Save previous stats for trend indicators.
      const prevPlayers = tables.get(msg.table);
      if (prevPlayers) {
        for (const pp of prevPlayers) {
          /** @type {Record<string, number|null>} */
          const snap = {};
          for (const def of ALL_STATS)
            snap[def.field] = /** @type {number|null} */ (pp[def.field]);
          prevStatValues.set(pp.playerName, snap);
        }
      }
      tables.set(msg.table, msg.players);
      tableLastSeen.set(msg.table, Date.now());
      activeTable = msg.table;
      syncMaxPlayers();

      updateInfo();
      renderTableTabs();
      renderPlayers(true);
      renderTableScore();
      checkAlerts(msg.table, msg.players);
      dashRecordScore();
      renderDashboard();
      break;
    }

    case "sessionUpdate":
      currentSession = msg.session || null;
      renderSession();
      dashRecordStats();
      renderDashboard();
      break;

    case "leakAlert":
      handleLeakAlert(msg);
      break;

    case "handComplete":
      if (msg.hand) {
        lastHand = msg.hand;
        lastHandAt = Date.now();
        replayerStreet = getMaxStreet(lastHand);
        replayerVisible = true;
        renderReplayer();
        sessionHands.unshift(msg.hand);
        if (sessionHands.length > DASH_MAX_HANDS) sessionHands.pop();
        renderDashboard();
      }
      break;

    case "sessionEnd":
      currentSession = null;
      lastHandAt = null;
      renderSession();
      if (msg.session) {
        showSessionRecap(msg.session, msg.leaks || []);
      }
      dashClearSeries();
      renderDashboard();
      break;
  }
}

/** @returns {string[]} table names updated within ACTIVE_TABLE_TTL */
function getActiveTables() {
  const now = Date.now();
  const active = [];
  for (const [name, ts] of tableLastSeen) {
    if (now - ts < ACTIVE_TABLE_TTL) active.push(name);
  }
  return active;
}

function updateInfo() {
  const active = getActiveTables();
  const totalPlayers = new Set();
  for (const name of active) {
    const players = tables.get(name);
    if (players) for (const p of players) totalPlayers.add(p.playerName);
  }
  statusInfo.textContent = `${active.length} table${active.length !== 1 ? "s" : ""} · ${totalPlayers.size} joueur${totalPlayers.size !== 1 ? "s" : ""}`;
}

// ────────────────────────────────────────────
// Render — table tabs + player cards
// ────────────────────────────────────────────

const tableTabsEl = /** @type {HTMLElement} */ (
  document.getElementById("tableTabs")
);

/** Render table tabs — one per active table, auto-select activeTable. */
function renderTableTabs() {
  const active = getActiveTables();
  tableTabsEl.innerHTML = "";
  if (active.length === 0) return;
  for (const name of active) {
    const btn = document.createElement("button");
    btn.className = "table-tab" + (name === activeTable ? " active" : "");
    btn.textContent = name;
    btn.title = name;
    btn.dataset.table = name;
    tableTabsEl.appendChild(btn);
  }
}

tableTabsEl.addEventListener("click", (e) => {
  const btn = /** @type {HTMLElement} */ (e.target).closest(".table-tab");
  if (!btn || !btn.dataset.table) return;
  activeTable = btn.dataset.table;
  syncMaxPlayers();
  renderTableTabs();
  renderPlayers();
});

// ────────────────────────────────────────────
// Render — player cards (active table only)
// ────────────────────────────────────────────
/** @type {Map<string, HTMLElement>} playerName → existing card element */
const cardElements = new Map();
/** @type {HTMLElement|null} */
let currentGrid = null;

/** @param {boolean} [isUpdate] true when triggered by a live tableUpdate (not init). */
function renderPlayers(isUpdate) {
  const players = activeTable ? tables.get(activeTable) || [] : [];

  if (players.length === 0) {
    if (emptyState) emptyState.style.display = "flex";
    for (const el of [...playersContainer.children]) {
      if (el !== emptyState) el.remove();
    }
    cardElements.clear();
    currentGrid = null;
    return;
  }

  if (emptyState) emptyState.style.display = "none";

  // Hero first, then opponents sorted by most hands.
  const sorted = [...players].sort((a, b) => {
    const aHero = heroName && a.playerName === heroName ? 1 : 0;
    const bHero = heroName && b.playerName === heroName ? 1 : 0;
    if (aHero !== bHero) return bHero - aHero;
    return b.hands - a.hands;
  });

  // Ensure grid exists.
  if (!currentGrid || !currentGrid.parentNode) {
    for (const el of [...playersContainer.children]) {
      if (el !== emptyState) el.remove();
    }
    currentGrid = document.createElement("div");
    currentGrid.className = "players-grid";
    playersContainer.appendChild(currentGrid);
    cardElements.clear();
  }

  const sortedNames = sorted.map((p) => p.playerName);

  if (isUpdate) {
    // In-place update: patch existing cards, add new ones, remove gone ones.
    for (const p of sorted) {
      const existing = cardElements.get(p.playerName);
      if (existing) {
        updatePlayerCard(existing, p);
      } else {
        const card = createPlayerCard(p);
        cardElements.set(p.playerName, card);
        currentGrid.appendChild(card);
      }
    }
    // Remove players who left the table.
    for (const [name, el] of cardElements) {
      if (!sortedNames.includes(name)) {
        el.remove();
        cardElements.delete(name);
      }
    }
  } else {
    // Full rebuild (init, tab switch, config change).
    cardElements.clear();
    currentGrid.innerHTML = "";
    for (const p of sorted) {
      const card = createPlayerCard(p);
      cardElements.set(p.playerName, card);
      currentGrid.appendChild(card);
    }
  }

  // Ensure correct order (only reorder DOM if needed).
  let needsReorder = false;
  const currentChildren = [...currentGrid.children];
  if (currentChildren.length === sortedNames.length) {
    for (let i = 0; i < sortedNames.length; i++) {
      if (currentChildren[i] !== cardElements.get(sortedNames[i])) {
        needsReorder = true;
        break;
      }
    }
  }
  if (needsReorder) {
    for (const name of sortedNames) {
      const el = cardElements.get(name);
      if (el) currentGrid.appendChild(el); // moves existing node
    }
  }
}

/**
 * Patch an existing card in place — only text content and attributes that changed.
 * @param {HTMLElement} card
 * @param {PlayerStats} p
 */
function updatePlayerCard(card, p) {
  const activeStats = getActiveStats();

  // Update hands count.
  const handsEl = card.querySelector(".player-hands");
  if (handsEl) {
    const newHands = `${p.hands}h`;
    if (handsEl.textContent !== newHands) handsEl.textContent = newHands;
  }

  // Update player type.
  const type = getPlayerType(p);
  const typeEl = card.querySelector(".player-type");
  if (type !== "unknown") {
    const newLabel = typeLabel(type);
    if (typeEl) {
      if (typeEl.textContent !== newLabel) {
        typeEl.textContent = newLabel;
        /** @type {HTMLElement} */ (typeEl).dataset.type = type;
      }
    } else {
      // Type appeared — insert before hands.
      const meta = card.querySelector(".player-meta");
      if (meta && handsEl) {
        const span = document.createElement("span");
        span.className = "player-type";
        span.dataset.type = type;
        span.textContent = newLabel;
        meta.insertBefore(span, handsEl);
      }
    }
  } else if (typeEl) {
    typeEl.remove();
  }

  // Update stat values in place.
  const statEls = card.querySelectorAll(".stat");
  for (let i = 0; i < activeStats.length && i < statEls.length; i++) {
    const def = ALL_STATS.find((s) => s.key === activeStats[i]);
    if (!def) continue;
    const value = /** @type {number|null} */ (p[def.field]);
    const display =
      value == null
        ? "—"
        : def.isRatio
          ? value.toFixed(1)
          : Math.round(value).toString();
    const color = def.color ? def.color(value) : "";

    const valueEl = statEls[i].querySelector(".stat-value");
    if (valueEl) {
      // Update text (strip old trend arrow).
      const currentText = valueEl.childNodes[0]?.textContent ?? "";
      if (currentText !== display) {
        valueEl.childNodes[0].textContent = display;
      }
      // Update color.
      if (color) {
        /** @type {HTMLElement} */ (valueEl).dataset.color = color;
      } else {
        delete (/** @type {HTMLElement} */ (valueEl).dataset.color);
      }

      // Update sample (n/N).
      const newSample = getSampleText(activeStats[i], p.counts);
      const existingSample = valueEl.querySelector(".stat-sample");
      if (newSample) {
        if (existingSample) {
          if (existingSample.textContent !== newSample)
            existingSample.textContent = newSample;
        } else {
          const span = document.createElement("span");
          span.className = "stat-sample";
          span.textContent = newSample;
          const trendEl = valueEl.querySelector(".trend");
          if (trendEl) valueEl.insertBefore(span, trendEl);
          else valueEl.appendChild(span);
        }
      } else if (existingSample) {
        existingSample.remove();
      }

      // Update trend.
      const trend = getTrend(p.playerName, def.field, value, !!def.isRatio);
      const existingTrend = valueEl.querySelector(".trend");
      if (trend > 0) {
        if (existingTrend) {
          existingTrend.className = "trend trend-up";
          existingTrend.textContent = "↑";
        } else {
          valueEl.insertAdjacentHTML(
            "beforeend",
            '<span class="trend trend-up">↑</span>',
          );
        }
      } else if (trend < 0) {
        if (existingTrend) {
          existingTrend.className = "trend trend-down";
          existingTrend.textContent = "↓";
        } else {
          valueEl.insertAdjacentHTML(
            "beforeend",
            '<span class="trend trend-down">↓</span>',
          );
        }
      } else if (existingTrend) {
        existingTrend.remove();
      }
    }

    // Update gauge.
    const gaugeFill = statEls[i].querySelector(".stat-gauge-fill");
    if (gaugeFill && value != null) {
      const pct = Math.min(100, Math.max(0, Math.round(value)));
      /** @type {HTMLElement} */ (gaugeFill).style.width = `${pct}%`;
      if (color) /** @type {HTMLElement} */ (gaugeFill).dataset.color = color;
    }
  }

  // Update positional stats section.
  const existingPosSection = card.querySelector(".positional-section");
  const newPosHtml = buildPositionalHtml(p.byPosition);
  if (newPosHtml) {
    if (existingPosSection) {
      // Preserve open/closed state, update table body.
      const wasOpen = existingPosSection.classList.contains("open");
      const tbody = existingPosSection.querySelector("tbody");
      const tempDiv = document.createElement("div");
      tempDiv.innerHTML = newPosHtml;
      const newTbody = tempDiv.querySelector("tbody");
      if (tbody && newTbody) tbody.innerHTML = newTbody.innerHTML;
      if (wasOpen) existingPosSection.classList.add("open");
    } else {
      // Insert before the note section.
      const noteSection = card.querySelector(".player-note-section");
      if (noteSection) {
        noteSection.insertAdjacentHTML("beforebegin", newPosHtml);
        const posToggle = card.querySelector(".positional-toggle");
        if (posToggle)
          posToggle.addEventListener("click", (e) => {
            e.stopPropagation();
            const section = card.querySelector(".positional-section");
            if (section) section.classList.toggle("open");
          });
      }
    }
  } else if (existingPosSection) {
    existingPosSection.remove();
  }

  // Auto-note trigger (silent, no DOM change).
  const isHero = heroName != null && p.playerName === heroName;
  if (!isHero) maybeAutoNote(p);
}

/**
 * Builds the HTML for the positional stats collapsible section.
 * @param {PositionalStats[]|null|undefined} byPosition
 * @returns {string} HTML string (empty if no data).
 */
function buildPositionalHtml(byPosition) {
  if (!byPosition || byPosition.length === 0) return "";
  /** @param {number|null} v */
  const fmt = (v) => (v == null ? "—" : String(Math.round(v)));
  let rows = "";
  for (const ps of byPosition) {
    rows += `<tr>
      <td class="pos-cell-label">${esc(ps.position)}</td>
      <td class="pos-cell">${fmt(ps.vpip)}</td>
      <td class="pos-cell">${fmt(ps.pfr)}</td>
      <td class="pos-cell">${fmt(ps.rfi)}</td>
      <td class="pos-cell">${fmt(ps.steal)}</td>
      <td class="pos-cell pos-cell-hands">${ps.hands}</td>
    </tr>`;
  }
  return `
    <div class="positional-section">
      <button class="positional-toggle" type="button">
        <span class="positional-toggle-icon">📍</span>
        <span>Par position</span>
        <span class="positional-toggle-arrow">▸</span>
      </button>
      <div class="positional-body">
        <table class="positional-table">
          <thead><tr><th></th><th>VPIP</th><th>PFR</th><th>RFI</th><th>STL</th><th class="pos-th-hands">h</th></tr></thead>
          <tbody>${rows}</tbody>
        </table>
      </div>
    </div>
  `;
}

/** @param {PlayerStats} p @returns {HTMLElement} */
function createPlayerCard(p) {
  const isHero = heroName != null && p.playerName === heroName;
  const card = document.createElement("div");
  card.className = `player-card${isHero ? " player-card--hero" : ""}`;
  // data-init triggers value-pop animation; removed after it plays.
  card.dataset.init = "";
  setTimeout(() => {
    delete card.dataset.init;
  }, 600);

  const type = getPlayerType(p);
  const activeStats = getActiveStats();
  const cols = getGridColumns();

  // Build stats HTML with trend arrows and sample info.
  let statsHtml = "";
  for (const key of activeStats) {
    const def = ALL_STATS.find((s) => s.key === key);
    if (!def) continue;
    const value = /** @type {number|null} */ (p[def.field]);
    const color = def.color ? def.color(value) : "";
    const trend = getTrend(p.playerName, def.field, value, !!def.isRatio);
    const sample = getSampleText(key, p.counts);
    statsHtml += statCell(def.label, value, color, def.isRatio, trend, sample);
  }
  // Pad to fill the grid row.
  const remainder = activeStats.length % cols;
  if (remainder > 0) {
    for (let i = 0; i < cols - remainder; i++)
      statsHtml += '<div class="stat"></div>';
  }

  // Note section.
  const note = hudConfig.notes[p.playerName] || "";
  const isGenerating = aiNoteInFlight.has(p.playerName);
  const canGenAi = !isHero && authUser && p.hands >= AI_NOTE_MIN_HANDS;
  const aiBtn =
    canGenAi && !isGenerating
      ? `<button class="ai-note-btn" title="Générer note IA">✨</button>`
      : "";
  const spinnerHtml = isGenerating
    ? `<div class="ai-note-spinner"><span class="spinner-dot"></span> Génération IA…</div>`
    : "";
  const noteHtml = isGenerating
    ? spinnerHtml
    : note
      ? `<div class="player-note">
         <span class="note-icon">📝</span>
         <span class="note-text">${esc(note)}</span>
         ${aiBtn}
         <button class="note-edit-btn" title="Modifier">✎</button>
       </div>`
      : `<div class="player-note-empty">
         ${aiBtn}
         <button class="note-add-btn"><span>📝</span> Ajouter une note</button>
       </div>`;

  const positionalHtml = buildPositionalHtml(p.byPosition);

  card.innerHTML = `
    <div class="player-header">
      <span class="player-name">${esc(p.playerName)}${isHero ? '<span class="hero-badge">YOU</span>' : ""}</span>
      <div class="player-meta">
        ${!isHero ? '<button class="coaching-btn" title="Coaching IA">🤖</button>' : ""}
        ${type !== "unknown" ? `<span class="player-type" data-type="${type}">${typeLabel(type)}</span>` : ""}
        ${p.confidence && p.confidence !== "high" ? `<span class="confidence-badge" data-confidence="${p.confidence}">${confidenceLabel(p.confidence)}</span>` : ""}
        <span class="player-hands">${p.hands}h</span>
      </div>
    </div>
    <div class="stats-grid" style="grid-template-columns: repeat(${cols}, 1fr);">
      ${statsHtml}
    </div>
    ${positionalHtml}
    <div class="player-note-section">${noteHtml}</div>
  `;

  // Coaching button.
  const coachBtn = card.querySelector(".coaching-btn");
  if (coachBtn)
    coachBtn.addEventListener("click", (e) => {
      e.stopPropagation();
      openCoachingModal(p);
    });

  // Note add/edit.
  const noteBtn =
    card.querySelector(".note-add-btn") || card.querySelector(".note-edit-btn");
  if (noteBtn)
    noteBtn.addEventListener("click", (e) => {
      e.stopPropagation();
      openNoteEditor(p.playerName, card);
    });

  // AI note generation.
  const aiNoteBtn = card.querySelector(".ai-note-btn");
  if (aiNoteBtn)
    aiNoteBtn.addEventListener("click", (e) => {
      e.stopPropagation();
      generateAiNote(p, true);
    });

  // Positional stats toggle.
  const posToggle = card.querySelector(".positional-toggle");
  if (posToggle)
    posToggle.addEventListener("click", (e) => {
      e.stopPropagation();
      const section = card.querySelector(".positional-section");
      if (section) section.classList.toggle("open");
    });

  // Auto-note trigger.
  if (!isHero) maybeAutoNote(p);

  // Click on card → open player detail panel (not for hero).
  if (!isHero) {
    card.style.cursor = "pointer";
    card.addEventListener("click", (e) => {
      // Don't trigger if clicking a button or interactive element inside the card.
      const target = /** @type {HTMLElement} */ (e.target);
      if (target.closest("button, textarea, .note-add-btn, .note-edit-btn, .ai-note-btn, .coaching-btn, .positional-toggle"))
        return;
      openPlayerDetail(p);
    });
  }

  // Spotlight: update CSS custom properties on pointer move.
  card.addEventListener("mousemove", (e) => {
    const rect = card.getBoundingClientRect();
    card.style.setProperty("--spot-x", `${e.clientX - rect.left}px`);
    card.style.setProperty("--spot-y", `${e.clientY - rect.top}px`);
  });

  return card;
}

/**
 * @param {string} label
 * @param {number|null} value
 * @param {string} [color]
 * @param {boolean} [isRatio]
 * @param {number} [trend] 1=up, -1=down, 0=none
 * @param {string} [sampleText] e.g. "(5/40)" from getSampleText
 */
function statCell(label, value, color, isRatio, trend, sampleText) {
  if (!label && value == null) return '<div class="stat"></div>';
  const display =
    value == null
      ? "—"
      : isRatio
        ? value.toFixed(1)
        : Math.round(value).toString();
  const colorAttr = color ? ` data-color="${color}"` : "";
  const naClass = value == null ? " na" : "";
  const sampleHtml = sampleText
    ? `<span class="stat-sample">${sampleText}</span>`
    : "";
  const trendHtml =
    trend && trend > 0
      ? '<span class="trend trend-up">↑</span>'
      : trend && trend < 0
        ? '<span class="trend trend-down">↓</span>'
        : "";
  // Gauge bar for percentage stats (not ratio, not N/A).
  const showGauge = !isRatio && value != null;
  const pct = showGauge
    ? Math.min(100, Math.max(0, Math.round(/** @type {number} */ (value))))
    : 0;
  const gaugeHtml = showGauge
    ? `<div class="stat-gauge"><div class="stat-gauge-fill" data-color="${color || ""}" style="width:${pct}%"></div></div>`
    : "";
  return `
    <div class="stat">
      <span class="stat-label">${esc(label)}</span>
      <span class="stat-value${naClass}"${colorAttr}>${display}${sampleHtml}${trendHtml}</span>
      ${gaugeHtml}
    </div>
  `;
}

// ────────────────────────────────────────────
// Player classification (format-aware)
// ────────────────────────────────────────────
/** @typedef {{ whale: number[], fish: number[], nit: number[], rock: number[], tag: number[], lag: number[], maniac: number[] }} ClassifyThresholds */
/** @type {ClassifyThresholds} — [vpip>, pfr<] or [vpipMin, vpipMax, gapMax] */
const THRESHOLDS_6MAX = {
  whale: [50, 15], // vpip > 50, pfr < 15
  fish: [40, 12], // vpip > 40, pfr < 12
  nit: [15, 12], // vpip < 15, pfr < 12
  rock: [22, 18], // vpip < 22, pfr < 18
  tag: [15, 25, 8], // vpip 15-25, gap < 8
  lag: [25, 50, 10], // vpip 25-50, gap < 10
  maniac: [40, 25], // vpip > 40, pfr > 25
};
/** @type {ClassifyThresholds} */
const THRESHOLDS_FR = {
  whale: [40, 12], // vpip > 40, pfr < 12
  fish: [30, 10], // vpip > 30, pfr < 10
  nit: [10, 8], // vpip < 10, pfr < 8
  rock: [16, 13], // vpip < 16, pfr < 13
  tag: [10, 20, 6], // vpip 10-20, gap < 6
  lag: [20, 40, 8], // vpip 20-40, gap < 8
  maniac: [35, 20], // vpip > 35, pfr > 20
};
/** @type {ClassifyThresholds} */
const THRESHOLDS_SPIN = {
  whale: [65, 20], // vpip > 65, pfr < 20
  fish: [55, 18], // vpip > 55, pfr < 18
  nit: [25, 20], // vpip < 25, pfr < 20
  rock: [30, 25], // vpip < 30, pfr < 25
  tag: [25, 38, 8], // vpip 25-38, gap < 8
  lag: [35, 60, 18], // vpip 35-60, gap < 18
  maniac: [55, 40], // vpip > 55, pfr > 40
};

/** @param {PlayerStats} p @param {number} [maxPlayers] @returns {string} */
function classifyPlayer(p, maxPlayers) {
  if (p.hands < MIN_HANDS_FOR_TYPE) return "unknown";
  const vpip = p.vpip != null ? p.vpip : 0;
  const pfr = p.pfr != null ? p.pfr : 0;
  const gap = vpip - pfr;
  const t =
    maxPlayers != null && maxPlayers <= 4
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

/**
 * Returns the player's classification type, preferring the server-provided value
 * (unified domain classification) over the local JS heuristic.
 * @param {PlayerStats} p @returns {string}
 */
function getPlayerType(p) {
  if (p.type && p.type !== "unknown") return p.type;
  return classifyPlayer(p, currentMaxPlayers);
}

/** @param {string} type */
function typeLabel(type) {
  const labels = {
    // Backend domain types (authoritative, from sidecar Classify())
    unknown: "?",
    nit: "🧊 Nit",
    tag: "🎯 TAG",
    lag: "🔥 LAG",
    callingStation: "🐟 Fish",
    maniac: "💀 Maniac",
    shark: "🦈 Shark",
    // Legacy JS types (kept for transition / overlay fallback)
    fish: "🐟 Fish",
    whale: "🐳 Whale",
    rock: "🪨 Rock",
  };
  return labels[type] || type;
}

/** @param {string} confidence @returns {string} */
function confidenceLabel(confidence) {
  const labels = { none: "⚠ Peu fiable", low: "⚠ ~", medium: "~" };
  return labels[confidence] || "";
}

// ────────────────────────────────────────────
// Color helpers
// ────────────────────────────────────────────
/** @param {number|null} v @returns {string} */
function vpipColor(v) {
  if (v == null) return "";
  if (v > 40) return "hot";
  if (v > 30) return "warm";
  if (v < 15) return "cold";
  return "";
}

/** @param {number|null} v @returns {string} */
function pfrColor(v) {
  if (v == null) return "";
  if (v > 25) return "warm";
  if (v < 10) return "cool";
  return "";
}

/** @param {number|null} v @returns {string} */
function threeBetColor(v) {
  if (v == null) return "";
  if (v > 12) return "warm";
  if (v < 4) return "cool";
  return "";
}

/** @param {number|null} v @returns {string} */
function stealColor(v) {
  if (v == null) return "";
  if (v > 40) return "warm";
  if (v < 20) return "cool";
  return "";
}

/** @param {number|null} v @returns {string} */
function afColor(v) {
  if (v == null) return "";
  if (v > 3) return "warm";
  if (v < 1) return "cool";
  return "";
}

// ────────────────────────────────────────────
// AI auto-note
// ────────────────────────────────────────────
const AI_NOTE_MIN_HANDS = 30;
/** @type {Set<string>} players currently being generated */
const aiNoteInFlight = new Set();
/** @type {Set<string>} players already auto-noted this session (avoid repeat) */
const aiNoteGenerated = new Set();

/**
 * Build a stats summary string for the AI prompt.
 * @param {PlayerStats} p
 */
function statsForPrompt(p) {
  const parts = [];
  parts.push(`Player: ${p.playerName}, ${p.hands} hands`);
  if (p.vpip != null) parts.push(`VPIP: ${Math.round(p.vpip)}%`);
  if (p.pfr != null) parts.push(`PFR: ${Math.round(p.pfr)}%`);
  if (p.threeBet != null) parts.push(`3-Bet: ${Math.round(p.threeBet)}%`);
  if (p.foldToThreeBet != null)
    parts.push(`Fold to 3-Bet: ${Math.round(p.foldToThreeBet)}%`);
  if (p.rfi != null) parts.push(`RFI: ${Math.round(p.rfi)}%`);
  if (p.steal != null) parts.push(`Steal: ${Math.round(p.steal)}%`);
  if (p.cbetFlop != null) parts.push(`C-Bet Flop: ${Math.round(p.cbetFlop)}%`);
  if (p.foldToCbetFlop != null)
    parts.push(`Fold to C-Bet: ${Math.round(p.foldToCbetFlop)}%`);
  if (p.wtsd != null) parts.push(`WTSD: ${Math.round(p.wtsd)}%`);
  if (p.wsd != null) parts.push(`W$SD: ${Math.round(p.wsd)}%`);
  if (p.af != null) parts.push(`AF: ${p.af.toFixed(1)}`);
  const type = getPlayerType(p);
  if (type !== "unknown") parts.push(`Archetype: ${type}`);
  return parts.join(", ");
}

/**
 * Request an AI-generated note for a player.
 * @param {PlayerStats} p
 * @param {boolean} [force] skip the "already generated" check
 */
async function generateAiNote(p, force) {
  if (!authUser) {
    console.warn("[ai-note] generateAiNote: not authenticated");
    return;
  }
  if (aiNoteInFlight.has(p.playerName)) {
    console.log("[ai-note] generateAiNote: already in flight", p.playerName);
    return;
  }
  if (!force && aiNoteGenerated.has(p.playerName)) {
    console.log("[ai-note] generateAiNote: already generated", p.playerName);
    return;
  }

  console.log(`[ai-note] 🚀 calling API for ${p.playerName}…`);
  aiNoteInFlight.add(p.playerName);
  renderPlayers();

  try {
    const stats = statsForPrompt(p);
    console.log("[ai-note] prompt:", stats);
    // @ts-ignore
    const note = await window.nutsiq.generateAiNote(stats);
    console.log("[ai-note] response:", note);
    if (note && typeof note === "string") {
      hudConfig.notes[p.playerName] = note;
      aiNoteGenerated.add(p.playerName);
      await saveConfig();
      console.log(`[ai-note] ✅ note saved for ${p.playerName}`);
    } else {
      console.warn(`[ai-note] ⚠️ empty response for ${p.playerName}`);
    }
  } catch (e) {
    console.error("[ai-note] ❌ Generation failed:", e);
  } finally {
    aiNoteInFlight.delete(p.playerName);
    renderPlayers();
  }
}

/**
 * Check if a player should get an auto-generated note.
 * @param {PlayerStats} p
 */
function maybeAutoNote(p) {
  if (!hudConfig.aiAutoNote) {
    console.log(`[ai-note] skip ${p.playerName}: aiAutoNote disabled`);
    return;
  }
  if (!authUser) {
    console.log(`[ai-note] skip ${p.playerName}: not authenticated`);
    return;
  }
  if (heroName && p.playerName === heroName) return; // silent skip for hero
  if (p.hands < AI_NOTE_MIN_HANDS) {
    console.log(
      `[ai-note] skip ${p.playerName}: ${p.hands}/${AI_NOTE_MIN_HANDS} hands`,
    );
    return;
  }
  if (hudConfig.notes[p.playerName]) {
    console.log(`[ai-note] skip ${p.playerName}: note exists`);
    return;
  }
  if (aiNoteGenerated.has(p.playerName)) {
    console.log(
      `[ai-note] skip ${p.playerName}: already generated this session`,
    );
    return;
  }
  if (aiNoteInFlight.has(p.playerName)) {
    console.log(`[ai-note] skip ${p.playerName}: in flight`);
    return;
  }
  console.log(`[ai-note] ✨ triggering for ${p.playerName} (${p.hands} hands)`);
  generateAiNote(p);
}

// ────────────────────────────────────────────
// Settings panel — menu/page navigation
// ────────────────────────────────────────────
const settingsNav = /** @type {HTMLElement} */ (
  document.getElementById("settingsNav")
);

function openSettings() {
  renderAccountState();
  renderProfileList();
  renderStatToggles();
  renderOverlayStatToggles();
  initOverlaySettings();
  renderAlertSettings();
  initAiSettings();
  renderHhRooms();
  settingsPanel.classList.add("open");
}

function closeSettings() {
  settingsPanel.classList.remove("open");
}

/** @param {string} pageId */
function switchSettingsPage(pageId) {
  for (const btn of settingsNav.querySelectorAll(".settings-nav-btn")) {
    btn.classList.toggle("active", btn.getAttribute("data-page") === pageId);
  }
  for (const page of settingsPanel.querySelectorAll(".settings-page")) {
    page.classList.toggle("active", page.getAttribute("data-page") === pageId);
  }
  if (pageId === "sessions") fetchSessions();
}

settingsNav.addEventListener("click", (e) => {
  const btn = /** @type {HTMLElement} */ (e.target).closest(
    ".settings-nav-btn",
  );
  if (!btn) return;
  const page = btn.getAttribute("data-page");
  if (page) switchSettingsPage(page);
});

settingsBtn.addEventListener("click", () => {
  if (settingsPanel.classList.contains("open")) {
    closeSettings();
  } else {
    openSettings();
  }
});

settingsClose.addEventListener("click", closeSettings);

function renderProfileList() {
  profileListEl.innerHTML = "";
  for (const id of PROFILE_ORDER) {
    const profile = PROFILES[id];
    const btn = document.createElement("button");
    btn.className = `profile-option${hudConfig.profile === id ? " active" : ""}`;
    btn.innerHTML = `
      <div class="profile-radio"></div>
      <div class="profile-info">
        <div class="profile-name">${esc(profile.name)}</div>
        <div class="profile-desc">${esc(profile.desc)}</div>
      </div>
    `;
    btn.onclick = () => {
      hudConfig.profile = id;
      saveConfig();
      renderProfileList();
      renderStatToggles();
      renderPlayers();
    };
    profileListEl.appendChild(btn);
  }
}

function renderStatToggles() {
  customSection.style.display = hudConfig.profile === "custom" ? "" : "none";
  if (hudConfig.profile !== "custom") return;

  statTogglesEl.innerHTML = "";
  for (const stat of ALL_STATS) {
    const isOn = hudConfig.customStats.includes(stat.key);
    const btn = document.createElement("button");
    btn.className = `stat-toggle${isOn ? " on" : ""}`;
    btn.innerHTML = `<span class="check">✓</span> ${esc(stat.label)}`;
    btn.onclick = () => {
      if (isOn) {
        // Don't allow removing the last stat.
        if (hudConfig.customStats.length <= 1) return;
        hudConfig.customStats = hudConfig.customStats.filter(
          (k) => k !== stat.key,
        );
      } else {
        hudConfig.customStats.push(stat.key);
      }
      saveConfig();
      renderStatToggles();
      renderPlayers();
    };
    statTogglesEl.appendChild(btn);
  }
}

function renderOverlayStatToggles() {
  overlayStatTogglesEl.innerHTML = "";
  for (const stat of ALL_STATS) {
    const isOn = hudConfig.overlayStats.includes(stat.key);
    const btn = document.createElement("button");
    btn.className = `stat-toggle${isOn ? " on" : ""}`;
    btn.innerHTML = `<span class="check">✓</span> ${esc(stat.label)}`;
    btn.onclick = () => {
      if (isOn) {
        if (hudConfig.overlayStats.length <= 2) return; // min 2 stats
        hudConfig.overlayStats = hudConfig.overlayStats.filter(
          (k) => k !== stat.key,
        );
      } else {
        if (hudConfig.overlayStats.length >= 6) return; // max 6 for compactness
        hudConfig.overlayStats.push(stat.key);
      }
      saveConfig();
      renderOverlayStatToggles();
    };
    overlayStatTogglesEl.appendChild(btn);
  }
}

// ────────────────────────────────────────────
// Alert settings
// ────────────────────────────────────────────
/** @type {{ key: string, icon: string, label: string }[]} */
const ALERT_TYPE_DEFS = [
  { key: "fish", icon: "🐟", label: "Fish / Whale détecté" },
  { key: "tilt", icon: "🔥", label: "Joueur en tilt" },
  { key: "score-up", icon: "📈", label: "Table s'adoucit" },
  { key: "score-down", icon: "📉", label: "Table se durcit" },
  { key: "steal", icon: "🎯", label: "Steal profitable" },
  { key: "leak", icon: "⚠️", label: "Leak détecté (héros)" },
];

function renderAlertSettings() {
  // Alert type toggles.
  alertTypeTogglesEl.innerHTML = "";
  for (const def of ALERT_TYPE_DEFS) {
    const isOn = hudConfig.alertTypes[def.key] !== false;
    const btn = document.createElement("button");
    btn.className = `stat-toggle${isOn ? " on" : ""}`;
    btn.innerHTML = `<span class="check">✓</span> ${def.icon} ${esc(def.label)}`;
    btn.onclick = () => {
      hudConfig.alertTypes[def.key] = !isOn;
      saveConfig();
      renderAlertSettings();
    };
    alertTypeTogglesEl.appendChild(btn);
  }

  // Cooldown slider.
  alertCooldownEl.value = String(hudConfig.alertCooldown);
  alertCooldownVal.textContent = `${hudConfig.alertCooldown}s`;

  // Sound toggle.
  alertSoundToggle.textContent = hudConfig.alertSound
    ? "🔔 Activé"
    : "🔕 Désactivé";
  alertSoundToggle.classList.toggle("off", !hudConfig.alertSound);
}

alertCooldownEl.addEventListener("input", () => {
  hudConfig.alertCooldown = Number(alertCooldownEl.value);
  alertCooldownVal.textContent = `${hudConfig.alertCooldown}s`;
  saveConfig();
});

alertSoundToggle.addEventListener("click", () => {
  hudConfig.alertSound = !hudConfig.alertSound;
  saveConfig();
  renderAlertSettings();
  // Play a sample beep if just enabled.
  if (hudConfig.alertSound) playAlertSound();
});

// ────────────────────────────────────────────
// AI settings
// ────────────────────────────────────────────
const aiAutoNoteToggle = /** @type {HTMLElement} */ (
  document.getElementById("aiAutoNoteToggle")
);

function initAiSettings() {
  aiAutoNoteToggle.textContent = hudConfig.aiAutoNote
    ? "✨ Activé"
    : "✨ Désactivé";
  aiAutoNoteToggle.classList.toggle("off", !hudConfig.aiAutoNote);
}

aiAutoNoteToggle.addEventListener("click", () => {
  hudConfig.aiAutoNote = !hudConfig.aiAutoNote;
  saveConfig();
  initAiSettings();
});

// ────────────────────────────────────────────
// Auth gate + Account
// ────────────────────────────────────────────
const authGate = /** @type {HTMLElement} */ (
  document.getElementById("authGate")
);
const authGateLoginBtn = /** @type {HTMLElement} */ (
  document.getElementById("authGateLoginBtn")
);
const authGateForm = /** @type {HTMLFormElement} */ (
  document.getElementById("authGateForm")
);
const authGateEmail = /** @type {HTMLInputElement} */ (
  document.getElementById("authGateEmail")
);
const authGatePassword = /** @type {HTMLInputElement} */ (
  document.getElementById("authGatePassword")
);
const authGateError = /** @type {HTMLElement} */ (
  document.getElementById("authGateError")
);
const authGateSubmit = /** @type {HTMLButtonElement} */ (
  authGateForm.querySelector(".auth-gate-submit")
);
const appMain = /** @type {HTMLElement} */ (document.getElementById("appMain"));
const accountLoggedIn = /** @type {HTMLElement} */ (
  document.getElementById("accountLoggedIn")
);
const accountUserName = /** @type {HTMLElement} */ (
  document.getElementById("accountUserName")
);
const accountLogoutBtn = /** @type {HTMLElement} */ (
  document.getElementById("accountLogoutBtn")
);
const accountPlanBadge = /** @type {HTMLElement} */ (
  document.getElementById("accountPlanBadge")
);
const accountCredits = /** @type {HTMLElement} */ (
  document.getElementById("accountCredits")
);
const accountCreditsCount = /** @type {HTMLElement} */ (
  document.getElementById("accountCreditsCount")
);
const accountCreditsFill = /** @type {HTMLElement} */ (
  document.getElementById("accountCreditsFill")
);
const accountUpgrade = /** @type {HTMLElement} */ (
  document.getElementById("accountUpgrade")
);
const accountUpgradeLink = /** @type {HTMLAnchorElement} */ (
  document.getElementById("accountUpgradeLink")
);

/** @type {{ userId: string, displayName?: string, email?: string, plan?: string, monthlyCredits?: number, creditsUsed?: number, purchasedCreditsBalance?: number } | null} */
let authUser = null;

const PRO_PLANS = ["Pro", "Elite", "Ultimate"];

/** Shows/hides the auth gate and the main app. */
function renderAuthGate() {
  if (authUser) {
    authGate.classList.add("hidden");
    appMain.classList.remove("hidden");
  } else {
    authGate.classList.remove("hidden");
    appMain.classList.add("hidden");
  }
}

function renderAccountState() {
  renderAuthGate();
  if (!authUser) return;

  accountUserName.textContent =
    authUser.displayName || authUser.email || authUser.userId;

  // Plan badge
  const plan = authUser.plan || "—";
  accountPlanBadge.textContent = plan;
  accountPlanBadge.setAttribute("data-plan", plan);

  const hasPro = PRO_PLANS.includes(plan);

  // Credits gauge
  if (hasPro && typeof authUser.monthlyCredits === "number") {
    accountCredits.classList.remove("hidden");
    const total =
      authUser.monthlyCredits + (authUser.purchasedCreditsBalance || 0);
    const used = authUser.creditsUsed || 0;
    const remaining = Math.max(0, total - used);
    accountCreditsCount.textContent = `${remaining} / ${total}`;
    const pct =
      total > 0 ? Math.min(100, Math.round((remaining / total) * 100)) : 0;
    accountCreditsFill.style.width = `${pct}%`;
    // Color: green > 50%, gold 20-50%, red < 20%
    if (pct > 50) accountCreditsFill.style.background = "#7ee787";
    else if (pct > 20) accountCreditsFill.style.background = "var(--accent)";
    else accountCreditsFill.style.background = "#f85149";
  } else {
    accountCredits.classList.add("hidden");
  }

  // Upgrade prompt
  if (!hasPro) {
    accountUpgrade.classList.remove("hidden");
    accountUpgradeLink.href = "https://nutsiq.com/billing";
  } else {
    accountUpgrade.classList.add("hidden");
  }
}

/** Runs the login flow and updates the gate. */
async function doLogin() {
  try {
    // @ts-ignore
    const status = await window.nutsiq.authLogin();
    authUser = status;
  } catch {
    authUser = null;
  }
  renderAccountState();
}

async function checkAuth() {
  try {
    // @ts-ignore
    const status = await window.nutsiq.authStatus();
    authUser = status;
  } catch {
    authUser = null;
  }
  renderAccountState();
}

const ERROR_MESSAGES = /** @type {Record<string, string>} */ ({
  INVALID_CREDENTIALS: "Email ou mot de passe incorrect.",
  EMAIL_NOT_CONFIRMED: "Confirme d'abord ton adresse email.",
  ACCOUNT_LOCKED: "Trop de tentatives. Réessaie plus tard.",
  NETWORK_ERROR: "Serveur injoignable. Vérifie ta connexion.",
});

function showGateError(/** @type {string | null} */ code) {
  if (code) {
    authGateError.textContent =
      ERROR_MESSAGES[code] || ERROR_MESSAGES.INVALID_CREDENTIALS;
    authGateError.classList.remove("hidden");
  } else {
    authGateError.classList.add("hidden");
  }
}

// Auth gate — Google button
authGateLoginBtn.addEventListener("click", async () => {
  showGateError(null);
  authGateLoginBtn.querySelector("span").textContent = "Connexion…";
  authGateLoginBtn.setAttribute("disabled", "");
  await doLogin();
  authGateLoginBtn.querySelector("span").textContent =
    "Se connecter avec Google";
  authGateLoginBtn.removeAttribute("disabled");
});

// Auth gate — email/password form
authGateForm.addEventListener("submit", async (e) => {
  e.preventDefault();
  showGateError(null);
  const email = authGateEmail.value.trim();
  const password = authGatePassword.value;
  if (!email || !password) return;

  authGateSubmit.disabled = true;
  authGateSubmit.textContent = "Connexion…";

  try {
    // @ts-ignore
    const result = await window.nutsiq.authLoginPassword(email, password);
    if (result && result.error) {
      showGateError(result.error);
    } else if (result && result.userId) {
      authUser = result;
      renderAccountState();
    } else {
      showGateError("NETWORK_ERROR");
    }
  } catch {
    showGateError("NETWORK_ERROR");
  }

  authGateSubmit.disabled = false;
  authGateSubmit.textContent = "Se connecter";
});

// Logout from account settings
accountLogoutBtn.addEventListener("click", async () => {
  // @ts-ignore
  await window.nutsiq.authLogout();
  authUser = null;
  renderAccountState();
});

// Check auth on startup.
checkAuth();

// ────────────────────────────────────────────
// Overlay toggle
// ────────────────────────────────────────────
const overlayBtn = document.getElementById("overlayBtn");
if (overlayBtn) {
  overlayBtn.addEventListener("click", () => {
    // @ts-ignore
    window.nutsiq.toggleOverlay();
  });
}

// ────────────────────────────────────────────
// Utilities
// ────────────────────────────────────────────
/** @param {string} name */
function shortenTableName(name) {
  // "ACCELERATOR(1169257027)#0026" → "ACCELERATOR #26"
  return name
    .replace(/\([^)]+\)/, "")
    .replace(/#0*(\d+)/, "#$1")
    .trim();
}

/** @param {string} s */
function esc(s) {
  const d = document.createElement("div");
  d.textContent = s;
  return d.innerHTML;
}

// ────────────────────────────────────────────
// Trend indicators
// ────────────────────────────────────────────
/**
 * @param {string} playerName
 * @param {string} field
 * @param {number|null} currentValue
 * @param {boolean} isRatio
 * @returns {number} 1=up, -1=down, 0=none
 */
function getTrend(playerName, field, currentValue, isRatio) {
  const prev = prevStatValues.get(playerName);
  if (!prev || prev[field] == null || currentValue == null) return 0;
  const delta =
    /** @type {number} */ (currentValue) - /** @type {number} */ (prev[field]);
  const threshold = isRatio ? 0.5 : 5;
  if (delta >= threshold) return 1;
  if (delta <= -threshold) return -1;
  return 0;
}

// ────────────────────────────────────────────
// Player notes
// ────────────────────────────────────────────
/** @param {string} playerName @param {HTMLElement} card */
function openNoteEditor(playerName, card) {
  const section = card.querySelector(".player-note-section");
  if (!section) return;
  const current = hudConfig.notes[playerName] || "";
  section.innerHTML = `
    <div class="note-editor">
      <textarea class="note-textarea" placeholder="Note sur ce joueur…" maxlength="200">${esc(current)}</textarea>
      <div class="note-actions">
        <button class="note-save" title="Enregistrer">✓</button>
        <button class="note-cancel" title="Annuler">✕</button>
      </div>
    </div>
  `;
  const textarea = /** @type {HTMLTextAreaElement} */ (
    section.querySelector(".note-textarea")
  );
  textarea.focus();
  textarea.setSelectionRange(textarea.value.length, textarea.value.length);

  const save = () => {
    const text = textarea.value.trim();
    if (text) {
      hudConfig.notes[playerName] = text;
    } else {
      delete hudConfig.notes[playerName];
    }
    saveConfig();
    renderPlayers();
  };

  /** @type {HTMLElement} */ (
    section.querySelector(".note-save")
  ).addEventListener("click", save);
  /** @type {HTMLElement} */ (
    section.querySelector(".note-cancel")
  ).addEventListener("click", () => renderPlayers());
  textarea.addEventListener("keydown", (e) => {
    if (e.key === "Enter" && !e.shiftKey) {
      e.preventDefault();
      save();
    }
    if (e.key === "Escape") renderPlayers();
  });
}

// ────────────────────────────────────────────
// Coaching engine — comprehensive analysis
// ────────────────────────────────────────────
/** @param {PlayerStats} p */
function openCoachingModal(p) {
  const type = getPlayerType(p);
  const vpip = p.vpip ?? 0;
  const pfr = p.pfr ?? 0;
  const gap = vpip - pfr;
  const af = p.af ?? 1.5;

  // Strengths
  const strengths = [];
  if (vpip >= 18 && vpip <= 28 && pfr >= 15 && pfr <= 22)
    strengths.push("Range preflop équilibré");
  if (af >= 1.5 && af <= 3) strengths.push("Agressivité postflop correcte");
  if (p.threeBet != null && p.threeBet >= 5 && p.threeBet <= 10)
    strengths.push("Fréquence de 3-bet raisonnable");
  if (p.wtsd != null && p.wtsd >= 22 && p.wtsd <= 30)
    strengths.push("Bon ratio showdown");
  if (p.steal != null && p.steal >= 25 && p.steal <= 40)
    strengths.push("Steal efficace sans excès");
  if (p.cbetFlop != null && p.cbetFlop >= 50 && p.cbetFlop <= 70)
    strengths.push("C-bet fréquence saine");

  // Weaknesses
  const weaknesses = [];
  if (vpip > 35)
    weaknesses.push(`Joue trop de mains preflop (VPIP ${Math.round(vpip)})`);
  if (vpip < 15)
    weaknesses.push(`Trop serré preflop (VPIP ${Math.round(vpip)})`);
  if (pfr < 10 && vpip > 25)
    weaknesses.push(`Ne relance presque jamais (PFR ${Math.round(pfr)})`);
  if (gap > 15)
    weaknesses.push(
      `Calling station — écart VPIP-PFR de ${Math.round(gap)} pts`,
    );
  if (af < 0.8) weaknesses.push(`Très passif postflop (AF ${af.toFixed(1)})`);
  if (af > 4)
    weaknesses.push(
      `Hyper agressif — sur-bluff fréquent (AF ${af.toFixed(1)})`,
    );
  if (p.foldToThreeBet != null && p.foldToThreeBet > 70)
    weaknesses.push(`Fold trop aux 3-bets (${Math.round(p.foldToThreeBet)}%)`);
  if (p.foldToThreeBet != null && p.foldToThreeBet < 30)
    weaknesses.push(
      `Ne fold jamais aux 3-bets (${Math.round(p.foldToThreeBet)}%)`,
    );
  if (p.cbetFlop != null && p.cbetFlop > 80)
    weaknesses.push(`C-bet trop fréquent (${Math.round(p.cbetFlop)}%)`);
  if (p.wtsd != null && p.wtsd > 35)
    weaknesses.push(`Showdown monkey (WTSD ${Math.round(p.wtsd)}%)`);
  if (p.wtsd != null && p.wtsd < 18)
    weaknesses.push(
      `Fold trop facilement postflop (WTSD ${Math.round(p.wtsd)}%)`,
    );

  // Exploits by type
  const exploits = [];
  if (type === "fish" || type === "whale") {
    exploits.push("Value bet large et fréquent — il call trop");
    exploits.push("Ne bluff pas ou très rarement");
    exploits.push("Isoler en position avec un range large");
    if (af < 1)
      exploits.push(
        "C-bet à haute fréquence — il fold flop ou call passivement",
      );
    if (p.foldToCbetFlop != null && p.foldToCbetFlop > 55)
      exploits.push("C-bet 75%+ pot — il fold trop au flop");
  } else if (type === "nit" || type === "rock") {
    exploits.push("Voler ses blinds systématiquement");
    exploits.push("Respecter ses raises — c'est toujours fort");
    exploits.push("Barrel les boards dynamiques — il fold tout sauf les nuts");
    if (p.foldToThreeBet != null && p.foldToThreeBet > 65)
      exploits.push("3-bet light très profitable");
  } else if (type === "tag") {
    exploits.push("Jouer en position — il est compétent mais prévisible");
    if (p.foldToThreeBet != null && p.foldToThreeBet > 60)
      exploits.push("4-bet bluff occasionnel — il fold trop aux 3-bets");
    if (p.cbetFlop != null && p.cbetFlop > 70)
      exploits.push("Float ses c-bets IP — il abandonne souvent au turn");
  } else if (type === "lag") {
    exploits.push("Élargir les calls preflop en position");
    exploits.push("Check-raise les boards qui connectent avec ton range");
    exploits.push("Ne pas le 4-bet light sans reads solides");
  } else if (type === "maniac") {
    exploits.push("Resserrer les bluffs — il ne fold pas");
    exploits.push("Élargir significativement les calls");
    exploits.push("Trap et slowplay les monstres — let him hang himself");
    exploits.push("Pot control avec les mains moyennes");
  }
  if (exploits.length === 0) {
    if (p.foldToThreeBet != null && p.foldToThreeBet > 65)
      exploits.push("3-bet light profitable");
    if (p.foldToCbetFlop != null && p.foldToCbetFlop > 60)
      exploits.push("C-bet fréquent — il fold souvent");
    if (p.steal != null && p.steal > 40)
      exploits.push("3-bet défensif en BB vs ses steals");
  }

  // Suggested ranges
  /** @type {{ label: string, value: string, detail: string }[]} */
  const ranges = [];
  if (type === "fish" || type === "whale") {
    ranges.push({
      label: "Open vs ce joueur",
      value: "Top 30-40%",
      detail: "Élargir pour isoler",
    });
    ranges.push({
      label: "3-bet value",
      value: "Top 4-6%",
      detail: "QQ+, AKs, AKo",
    });
    ranges.push({
      label: "Call ses raises",
      value: "Top 15%",
      detail: "Ses raises sont larges",
    });
  } else if (type === "nit" || type === "rock") {
    ranges.push({
      label: "Open standard",
      value: "Top 20%",
      detail: "Pas besoin d'élargir",
    });
    ranges.push({
      label: "3-bet value",
      value: "Top 3%",
      detail: "KK+, AKs seulement",
    });
    ranges.push({
      label: "Fold vs 3-bet",
      value: "Tout sauf AA-QQ",
      detail: "Il a toujours premium",
    });
  } else if (type === "tag") {
    ranges.push({
      label: "Open",
      value: "Top 22-25%",
      detail: "Standard, dépend position",
    });
    ranges.push({
      label: "3-bet",
      value: "Top 5-8%",
      detail: "Mix value/bluff",
    });
    ranges.push({
      label: "Call sa 3-bet",
      value: "Top 8-12%",
      detail: "En position uniquement",
    });
  } else if (type === "lag" || type === "maniac") {
    ranges.push({
      label: "Call preflop",
      value: "Top 25-35%",
      detail: "Élargir en position",
    });
    ranges.push({
      label: "4-bet value",
      value: "Top 3-4%",
      detail: "JJ+, AKs",
    });
    ranges.push({
      label: "Call sa 3-bet",
      value: "Top 12-18%",
      detail: "Ses 3-bets sont larges",
    });
  } else {
    ranges.push({ label: "Open", value: "Top 20-25%", detail: "Standard" });
    ranges.push({
      label: "3-bet",
      value: "Top 5-7%",
      detail: "Value standard",
    });
  }

  // Render
  const strengthsHtml =
    strengths.length > 0
      ? strengths.map((s) => `<li>${esc(s)}</li>`).join("")
      : '<li class="none">Aucune identifiée</li>';
  const weaknessesHtml =
    weaknesses.length > 0
      ? weaknesses.map((w) => `<li>${esc(w)}</li>`).join("")
      : '<li class="none">Aucune identifiée</li>';
  const exploitsHtml =
    exploits.length > 0
      ? exploits.map((e) => `<li>${e}</li>`).join("")
      : '<li class="none">Pas assez de données</li>';
  const rangesHtml = ranges
    .map(
      (r) => `
    <div class="range-item">
      <span class="range-label">${esc(r.label)}</span>
      <span class="range-value">${esc(r.value)}</span>
      <span class="range-detail">${esc(r.detail)}</span>
    </div>
  `,
    )
    .join("");

  coachingTitle.textContent = `🤖 Coaching — ${p.playerName}`;
  coachingBody.innerHTML = `
    <div class="coaching-section">
      <div class="coaching-section-title">📋 Profil</div>
      <div class="coaching-profile">
        <span class="coaching-type">${typeLabel(type)}</span>
        <span class="coaching-stats">VPIP ${Math.round(vpip)} / PFR ${Math.round(pfr)} / AF ${af.toFixed(1)} · ${p.hands} mains</span>
      </div>
    </div>
    <div class="coaching-section">
      <div class="coaching-section-title">✅ Forces</div>
      <ul class="coaching-list coaching-list--strengths">${strengthsHtml}</ul>
    </div>
    <div class="coaching-section">
      <div class="coaching-section-title">❌ Faiblesses</div>
      <ul class="coaching-list coaching-list--weaknesses">${weaknessesHtml}</ul>
    </div>
    <div class="coaching-section">
      <div class="coaching-section-title">🎯 Exploits recommandés</div>
      <ul class="coaching-list coaching-list--exploits">${exploitsHtml}</ul>
    </div>
    <div class="coaching-section">
      <div class="coaching-section-title">📊 Ranges suggérés</div>
      <div class="coaching-ranges">${rangesHtml}</div>
    </div>
  `;
  coachingModal.classList.remove("hidden");
}

function closeCoachingModal() {
  coachingModal.classList.add("hidden");
}

coachingClose.addEventListener("click", closeCoachingModal);
coachingModal.addEventListener("click", (e) => {
  if (e.target === coachingModal) closeCoachingModal();
});

// ────────────────────────────────────────────
// Player detail panel (slide-in)
// ────────────────────────────────────────────
/** @type {PlayerStats|null} */
let detailPlayer = null;

/** @param {PlayerStats} p */
function openPlayerDetail(p) {
  detailPlayer = p;
  const type = getPlayerType(p);
  const vpip = p.vpip ?? 0;
  const pfr = p.pfr ?? 0;
  const af = p.af ?? 0;
  const format =
    (p.counts?.predominantMaxSeats ?? 6) <= 2
      ? "HU"
      : (p.counts?.predominantMaxSeats ?? 6) <= 3
        ? "3-max"
        : (p.counts?.predominantMaxSeats ?? 6) <= 6
          ? "6-max"
          : "FR";

  // Header
  pdNameEl.textContent = p.playerName;
  const typeBadge =
    type !== "unknown"
      ? `<span class="player-type" data-type="${type}">${typeLabel(type)}</span>`
      : "";
  const confBadge =
    p.confidence && p.confidence !== "high"
      ? `<span class="confidence-badge" data-confidence="${p.confidence}">${confidenceLabel(p.confidence)}</span>`
      : "";
  pdMetaEl.innerHTML = `${typeBadge}${confBadge}<span class="pd-hands">${p.hands} mains</span><span class="pd-format">${format}</span>`;

  // Body — all stats grid (always all 17)
  let statsRows = "";
  for (const def of ALL_STATS) {
    const value = /** @type {number|null} */ (p[def.field]);
    const display =
      value == null
        ? "—"
        : def.isRatio
          ? value.toFixed(1)
          : Math.round(value).toString();
    const sample = getSampleText(def.key, p.counts);
    const color = def.color ? ` data-color="${def.color(value)}"` : "";
    statsRows += `
      <div class="pd-stat">
        <span class="pd-stat-label">${esc(def.label)}</span>
        <span class="pd-stat-value"${color}>${display}</span>
        ${sample ? `<span class="pd-stat-sample">${sample}</span>` : ""}
      </div>`;
  }

  // Positional stats (reuse existing builder)
  const posHtml = buildPositionalHtml(p.byPosition);

  // Notes
  const note = hudConfig.notes[p.playerName] || "";
  const noteHtml = note
    ? `<div class="pd-note"><span class="note-icon">📝</span> ${esc(note)}</div>`
    : '<div class="pd-note pd-note--empty">Aucune note</div>';

  // Coaching — delegate to existing modal logic on button click
  pdBodyEl.innerHTML = `
    <section class="pd-section">
      <div class="pd-section-title">📊 Statistiques complètes</div>
      <div class="pd-stats-grid">${statsRows}</div>
    </section>
    ${posHtml ? `<section class="pd-section"><div class="pd-section-title">📍 Par position</div>${posHtml}</section>` : ""}
    <section class="pd-section">
      <div class="pd-section-title">📝 Notes</div>
      ${noteHtml}
    </section>
    <section class="pd-section">
      <div class="pd-section-title">🤖 Coaching</div>
      <button class="pd-coaching-btn" type="button">Ouvrir l'analyse coaching</button>
    </section>
  `;

  // Wire coaching button
  const coachBtn = pdBodyEl.querySelector(".pd-coaching-btn");
  if (coachBtn)
    coachBtn.addEventListener("click", () => {
      openCoachingModal(p);
    });

  // Wire positional toggle if present
  const posToggle = pdBodyEl.querySelector(".positional-toggle");
  if (posToggle) {
    // Start expanded in detail view
    const posSection = pdBodyEl.querySelector(".positional-section");
    if (posSection) posSection.classList.add("open");
    posToggle.addEventListener("click", () => {
      if (posSection) posSection.classList.toggle("open");
    });
  }

  playerDetailEl.classList.remove("hidden");
}

function closePlayerDetail() {
  playerDetailEl.classList.add("hidden");
  detailPlayer = null;
}

pdCloseEl.addEventListener("click", closePlayerDetail);
document.addEventListener("keydown", (e) => {
  if (e.key === "Escape" && detailPlayer) closePlayerDetail();
});

// ────────────────────────────────────────────
// Overlay settings
// ────────────────────────────────────────────
function initOverlaySettings() {
  osFontSize.value = String(hudConfig.overlayFontSize);
  osFontSizeVal.textContent = `${hudConfig.overlayFontSize}px`;
  osOpacity.value = String(hudConfig.overlayOpacity);
  osOpacityVal.textContent = `${hudConfig.overlayOpacity}%`;
}

osFontSize.addEventListener("input", () => {
  hudConfig.overlayFontSize = Number(osFontSize.value);
  osFontSizeVal.textContent = `${hudConfig.overlayFontSize}px`;
  saveConfig();
});

osOpacity.addEventListener("input", () => {
  hudConfig.overlayOpacity = Number(osOpacity.value);
  osOpacityVal.textContent = `${hudConfig.overlayOpacity}%`;
  saveConfig();
});

// ────────────────────────────────────────────
// Hand history directories — per room
// ────────────────────────────────────────────
/** @type {{ key: string, name: string, icon: string, active: boolean }[]} */
const HH_ROOMS = [
  { key: "winamax", name: "Winamax", icon: "img/winamax.svg", active: true },
];

function renderHhRooms() {
  hhRoomsContainer.innerHTML = "";
  for (const room of HH_ROOMS) {
    const dir = hudConfig.hhDirectories[room.key] || "";
    const el = document.createElement("div");
    el.className = "hh-room";

    el.innerHTML = `
      <div class="hh-room-header">
        <img class="hh-room-icon" src="${room.icon}" alt="${esc(room.name)}" />
        <span>${esc(room.name)}</span>
      </div>
      <div class="hh-dir-row">
        <div class="hh-dir-path" title="${esc(dir)}">${dir || "Auto-détecté"}</div>
        <button class="hh-dir-btn" data-room="${room.key}">Parcourir</button>
      </div>
      ${dir ? `<button class="hh-dir-reset" data-room-reset="${room.key}">↩ Réinitialiser</button>` : ""}
    `;

    // Wire browse button.
    const browseBtn = el.querySelector(`.hh-dir-btn[data-room="${room.key}"]`);
    if (browseBtn) {
      browseBtn.addEventListener("click", async () => {
        try {
          // @ts-ignore — exposed via preload
          const selected = await window.nutsiq.selectDirectory();
          if (!selected) return;
          hudConfig.hhDirectories[room.key] = selected;
          await saveConfig();
          renderHhRooms();
          // Restart sidecar if it's the active room (Winamax).
          if (room.key === "winamax") {
            // @ts-ignore
            await window.nutsiq.restartSidecar(selected);
          }
        } catch (e) {
          console.error(`[hh-dir] Browse failed for ${room.key}:`, e);
        }
      });
    }

    // Wire reset button.
    const resetBtn = el.querySelector(
      `.hh-dir-reset[data-room-reset="${room.key}"]`,
    );
    if (resetBtn) {
      resetBtn.addEventListener("click", async () => {
        delete hudConfig.hhDirectories[room.key];
        await saveConfig();
        renderHhRooms();
        if (room.key === "winamax") {
          // @ts-ignore
          await window.nutsiq.restartSidecar("");
        }
      });
    }

    hhRoomsContainer.appendChild(el);
  }
}

// ────────────────────────────────────────────
// Table Score — softness gauge (0-100)
// ────────────────────────────────────────────
/** @param {PlayerStats[]} players @returns {number|null} */
function computeTableScore(players) {
  const opponents = players.filter(
    (p) => p.playerName !== heroName && p.hands >= 5,
  );
  if (opponents.length < 2) return null;

  // Average VPIP → 0-40 pts (higher VPIP = softer table)
  const avgVpip =
    opponents.reduce((s, p) => s + (p.vpip ?? 22), 0) / opponents.length;
  const vpipScore = Math.min(40, Math.max(0, (avgVpip - 15) * (40 / 35)));

  // Fish/Whale proportion → 0-30 pts
  const fishCount = opponents.filter((p) => {
    const t = getPlayerType(p);
    return t === "fish" || t === "whale";
  }).length;
  const fishScore = Math.min(30, (fishCount / opponents.length) * 60);

  // Average AF — low = passive = softer → 0-15 pts
  const afPlayers = opponents.filter((p) => p.af != null);
  let passiveScore = 7.5;
  if (afPlayers.length >= 2) {
    const avgAf =
      afPlayers.reduce((s, p) => s + /** @type {number} */ (p.af), 0) /
      afPlayers.length;
    passiveScore =
      avgAf < 1 ? 15 : avgAf < 1.5 ? 12 : avgAf < 2 ? 8 : avgAf < 3 ? 5 : 2;
  }

  // VPIP-PFR gap — large gap = calling stations → 0-15 pts
  const gaps = opponents
    .filter((p) => p.vpip != null && p.pfr != null)
    .map((p) => /** @type {number} */ (p.vpip) - /** @type {number} */ (p.pfr));
  let gapScore = 7.5;
  if (gaps.length >= 2) {
    const avgGap = gaps.reduce((s, g) => s + g, 0) / gaps.length;
    gapScore = Math.min(15, Math.max(0, avgGap * 0.75));
  }

  return Math.round(
    Math.min(100, Math.max(0, vpipScore + fishScore + passiveScore + gapScore)),
  );
}

/** @param {number} score @returns {{ text: string, colorType: string }} */
function getScoreInfo(score) {
  if (score >= 80) return { text: "Jackpot 🎰", colorType: "jackpot" };
  if (score >= 65) return { text: "Très soft", colorType: "soft-high" };
  if (score >= 50) return { text: "Soft", colorType: "soft" };
  if (score >= 35) return { text: "Standard", colorType: "neutral" };
  if (score >= 20) return { text: "Tough", colorType: "tough" };
  return { text: "Nit city 🧊", colorType: "tough-high" };
}

function renderTableScore() {
  const players = getAllPlayers();
  if (players.length === 0) {
    tableScoreEl.classList.add("hidden");
    return;
  }

  const score = computeTableScore(players);
  if (score == null) {
    tableScoreEl.classList.add("hidden");
    return;
  }

  const info = getScoreInfo(score);
  tableScoreEl.classList.remove("hidden");

  tsNumber.textContent = score.toString();
  tsNumber.dataset.score = info.colorType;
  tsTag.textContent = info.text;
  tsTag.dataset.score = info.colorType;
  tsGaugeFill.style.width = `${score}%`;
  tsGaugeFill.dataset.score = info.colorType;
}

// ────────────────────────────────────────────
// Dynamic Alerts
// ────────────────────────────────────────────
/**
 * Detect notable events from a table update and push alerts.
 * @param {string} tableName
 * @param {PlayerStats[]} players
 */
function checkAlerts(tableName, players) {
  const shortTable = shortenTableName(tableName);
  const prev = prevPlayerState.get(tableName) || new Map();
  const now = new Map();

  /** @type {{ name: string, type: string, vpip: number }[]} */
  const newFish = [];

  for (const p of players) {
    if (p.playerName === heroName) continue;
    const type = getPlayerType(p);
    now.set(p.playerName, { type, vpip: p.vpip });

    const prevP = prev.get(p.playerName);

    // New fish/whale detected — collect for grouping.
    if (
      (type === "fish" || type === "whale") &&
      p.hands >= MIN_HANDS_FOR_TYPE
    ) {
      if (!prevP || (prevP.type !== "fish" && prevP.type !== "whale")) {
        newFish.push({ name: p.playerName, type, vpip: Math.round(p.vpip ?? 0) });
      }
    }

    // Player tilt — VPIP jump ≥15pp between updates
    if (prevP && prevP.vpip != null && p.vpip != null && p.hands >= 10) {
      if (
        /** @type {number} */ (p.vpip) - /** @type {number} */ (prevP.vpip) >=
        15
      ) {
        pushAlert(
          `tilt:${tableName}:${p.playerName}`,
          "🔥",
          "Joueur en tilt ?",
          `${p.playerName} — VPIP ${Math.round(/** @type {number} */ (prevP.vpip))} → ${Math.round(/** @type {number} */ (p.vpip))} · ${shortTable}`,
          "tilt",
        );
      }
    }
  }

  // Push grouped fish alerts.
  if (newFish.length > 1) {
    const hasWhale = newFish.some((f) => f.type === "whale");
    const icon = hasWhale ? "🐳" : "🐟";
    const names = newFish.map((f) => f.name).join(", ");
    pushAlert(
      `fish:${tableName}:batch`,
      icon,
      `${newFish.length} nouveaux fish`,
      `${names} · ${shortTable}`,
      "fish",
    );
  } else if (newFish.length === 1) {
    const f = newFish[0];
    const icon = f.type === "whale" ? "🐳" : "🐟";
    const label = f.type === "whale" ? "Whale" : "Fish";
    pushAlert(
      `fish:${tableName}:${f.name}`,
      icon,
      `Nouveau ${label} détecté`,
      `${f.name} — VPIP ${f.vpip} · ${shortTable}`,
      "fish",
    );
  }

  prevPlayerState.set(tableName, now);

  // Table score significant change
  const score = computeTableScore(players);
  if (score != null && prevTableScoreValue != null) {
    const delta = score - prevTableScoreValue;
    if (delta >= 15) {
      pushAlert(
        `score-up:${tableName}`,
        "📈",
        "Table s'adoucit",
        `${shortTable} — Score ${prevTableScoreValue} → ${score}`,
        "score-up",
      );
    } else if (delta <= -15) {
      pushAlert(
        `score-down:${tableName}`,
        "📉",
        "Table se durcit",
        `${shortTable} — Score ${prevTableScoreValue} → ${score}`,
        "score-down",
      );
    }
  }
  prevTableScoreValue = score;

  // Steal opportunity — 3+ tight opponents
  const tightCount = players.filter((p) => {
    if (p.playerName === heroName) return false;
    const t = getPlayerType(p);
    return t === "nit" || t === "rock";
  }).length;
  if (tightCount >= 3) {
    pushAlert(
      `steal:${tableName}`,
      "🎯",
      "Steal profitable",
      `${tightCount} joueurs tight · ${shortTable}`,
      "steal",
    );
  }
}

/**
 * @param {string} key  dedup key (cooldown per key)
 * @param {string} icon
 * @param {string} title
 * @param {string} desc
 * @param {string} colorType
 */
function pushAlert(key, icon, title, desc, colorType) {
  // Check if this alert type is enabled.
  if (hudConfig.alertTypes[colorType] === false) return;

  const now = Date.now();
  const cooldownMs = hudConfig.alertCooldown * 1000;
  const last = alertCooldowns.get(key);
  if (last && now - last < cooldownMs) return;
  alertCooldowns.set(key, now);

  // Store in history for the notification panel.
  alertHistory.unshift({ icon, title, desc, colorType, time: now });
  if (alertHistory.length > 50) alertHistory.pop(); // cap history
  unreadAlertCount++;
  updateNotifBadge();

  // Play notification sound.
  if (hudConfig.alertSound) playAlertSound();

  while (activeAlerts.length >= MAX_ALERTS) {
    const old = activeAlerts.shift();
    if (old && old.timer) clearTimeout(old.timer);
  }

  const id = ++alertIdCounter;
  /** @type {ReturnType<typeof setTimeout>|null} */
  const timer = setTimeout(() => dismissAlert(id), ALERT_DURATION);
  activeAlerts.push({ id, icon, title, desc, colorType, timer });
  renderAlerts();
}

/** @param {number} id */
function dismissAlert(id) {
  const idx = activeAlerts.findIndex((a) => a.id === id);
  if (idx === -1) return;
  if (activeAlerts[idx].timer) clearTimeout(activeAlerts[idx].timer);
  activeAlerts.splice(idx, 1);

  const el = alertsContainer.querySelector(`[data-alert-id="${id}"]`);
  if (el) {
    el.classList.add("alert-out");
    el.addEventListener("animationend", () => el.remove(), { once: true });
  } else {
    renderAlerts();
  }
}

function renderAlerts() {
  const existing = new Set();
  for (const el of [...alertsContainer.children]) {
    const elId = Number(el.getAttribute("data-alert-id"));
    if (
      activeAlerts.some((a) => a.id === elId) ||
      el.classList.contains("alert-out")
    ) {
      existing.add(elId);
    } else {
      el.remove();
    }
  }

  for (const a of activeAlerts) {
    if (existing.has(a.id)) continue;
    const el = document.createElement("div");
    el.className = `alert alert--${a.colorType}`;
    el.setAttribute("data-alert-id", String(a.id));
    el.innerHTML = `
      <span class="alert-icon">${a.icon}</span>
      <div class="alert-body">
        <span class="alert-title">${esc(a.title)}</span>
        <span class="alert-desc">${esc(a.desc)}</span>
      </div>
      <button class="alert-close" title="Fermer">✕</button>
      <div class="alert-timer"><div class="alert-timer-fill"></div></div>
    `;
    /** @type {HTMLElement} */ (
      el.querySelector(".alert-close")
    ).addEventListener("click", () => dismissAlert(a.id));
    alertsContainer.appendChild(el);
  }
}

// ────────────────────────────────────────────
// Alert sound
// ────────────────────────────────────────────
/** @type {AudioContext|null} */
let audioCtx = null;

function playAlertSound() {
  try {
    if (!audioCtx) audioCtx = new AudioContext();
    const osc = audioCtx.createOscillator();
    const gain = audioCtx.createGain();
    osc.type = "sine";
    osc.frequency.setValueAtTime(880, audioCtx.currentTime);
    osc.frequency.exponentialRampToValueAtTime(
      440,
      audioCtx.currentTime + 0.15,
    );
    gain.gain.setValueAtTime(0.15, audioCtx.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.001, audioCtx.currentTime + 0.2);
    osc.connect(gain).connect(audioCtx.destination);
    osc.start();
    osc.stop(audioCtx.currentTime + 0.2);
  } catch {
    /* audio not available */
  }
}

// ────────────────────────────────────────────
// Notification history panel
// ────────────────────────────────────────────
function updateNotifBadge() {
  if (unreadAlertCount > 0) {
    notifBadge.textContent =
      unreadAlertCount > 9 ? "9+" : String(unreadAlertCount);
    notifBadge.classList.remove("hidden");
    notifBtn.classList.add("has-unread");
  } else {
    notifBadge.classList.add("hidden");
    notifBtn.classList.remove("has-unread");
  }
}

/** @param {number} ts */
function timeAgo(ts) {
  const s = Math.floor((Date.now() - ts) / 1000);
  if (s < 60) return "à l'instant";
  const m = Math.floor(s / 60);
  if (m < 60) return `il y a ${m}min`;
  const h = Math.floor(m / 60);
  return `il y a ${h}h`;
}

function renderNotifPanel() {
  if (alertHistory.length === 0) {
    notifList.innerHTML = '<div class="notif-empty">Aucune alerte</div>';
    return;
  }
  notifList.innerHTML = "";
  for (const a of alertHistory) {
    const item = document.createElement("div");
    item.className = "notif-item";
    item.innerHTML = `
      <span class="notif-item-icon">${a.icon}</span>
      <div class="notif-item-body">
        <div class="notif-item-title">${esc(a.title)}</div>
        <div class="notif-item-desc">${esc(a.desc)}</div>
      </div>
      <span class="notif-item-time">${timeAgo(a.time)}</span>
    `;
    notifList.appendChild(item);
  }
}

function toggleNotifPanel() {
  const isOpen = !notifPanel.classList.contains("hidden");
  if (isOpen) {
    notifPanel.classList.add("hidden");
  } else {
    unreadAlertCount = 0;
    updateNotifBadge();
    renderNotifPanel();
    notifPanel.classList.remove("hidden");
  }
}

notifBtn.addEventListener("click", toggleNotifPanel);

notifClearBtn.addEventListener("click", () => {
  alertHistory.length = 0;
  unreadAlertCount = 0;
  updateNotifBadge();
  renderNotifPanel();
});

// Close panel on click outside.
document.addEventListener("mousedown", (e) => {
  if (
    !notifPanel.classList.contains("hidden") &&
    !notifPanel.contains(/** @type {Node} */ (e.target)) &&
    !notifBtn.contains(/** @type {Node} */ (e.target))
  ) {
    notifPanel.classList.add("hidden");
  }
});

// ────────────────────────────────────────────
// Leak alert handling
// ────────────────────────────────────────────
/** @type {Record<string, string>} LeakStat enum name → short display label */
const LEAK_STAT_LABELS = {
  Vpip: "VPIP",
  Pfr: "PFR",
  VpipPfrGap: "VPIP-PFR Gap",
  Rfi: "RFI",
  Limp: "Limp",
  Steal: "Steal",
  ThreeBet: "3-Bet",
  FoldToThreeBet: "Fold to 3-Bet",
  CbetFlop: "C-Bet Flop",
  WentToShowdown: "WTSD",
  WonAtShowdown: "W$SD",
  FoldToCbetFlop: "Fold to C-Bet",
  CbetTurn: "C-Bet Turn",
  CheckRaiseFlop: "Check-Raise Flop",
  WonWhenSawFlop: "Won When Saw Flop",
  PostflopAggression: "Aggression",
  FoldToCbetTurn: "Fold to C-Bet Turn",
  DonkBetFlop: "Donk Bet",
  ProbeBetTurn: "Probe Bet Turn",
  Squeeze: "Squeeze",
  CbetRiver: "C-Bet River",
  FoldToCbetRiver: "Fold to C-Bet River",
};

/** @param {{ stat: string, direction: string, rate: number, rangeMin: number, rangeMax: number }} msg */
function handleLeakAlert(msg) {
  const label = LEAK_STAT_LABELS[msg.stat] || msg.stat;
  const dir = msg.direction === "TooLow" ? "trop bas" : "trop haut";
  pushAlert(
    `leak:${msg.stat}`,
    "⚠️",
    `Leak : ${label} ${dir}`,
    `Votre ${label}: ${msg.rate.toFixed(1)}% — range normal ${msg.rangeMin.toFixed(0)}–${msg.rangeMax.toFixed(0)}%`,
    "leak",
  );
}

// ────────────────────────────────────────────
// Sidecar status listener
// ────────────────────────────────────────────
// @ts-ignore
if (window.nutsiq.onSidecarStatus) {
  // @ts-ignore
  window.nutsiq.onSidecarStatus(
    (/** @type {string} */ event, /** @type {string|undefined} */ detail) => {
      if (event === "crashed") {
        setStatus("error", "Sidecar crash — redémarrage…");
      } else if (event === "restarting") {
        setStatus("connecting", `Redémarrage sidecar (${detail || ""})`);
      } else if (event === "failed") {
        setStatus("error", "Sidecar arrêté — redémarrez le HUD");
      }
    },
  );
}

// ────────────────────────────────────────────
// Auto-update banner
// ────────────────────────────────────────────
// @ts-ignore
if (window.nutsiq.onUpdateStatus) {
  // @ts-ignore
  window.nutsiq.onUpdateStatus(
    (/** @type {string} */ status, /** @type {string|undefined} */ version) => {
      if (status === "downloaded") {
        showUpdateBanner(version || "");
      }
    },
  );
}

function showUpdateBanner(/** @type {string} */ version) {
  // Don't duplicate.
  if (document.getElementById("updateBanner")) return;
  const banner = document.createElement("div");
  banner.id = "updateBanner";
  banner.className = "update-banner";
  banner.innerHTML = `
    <span>🚀 NutsIQ <strong>v${version}</strong> prêt — </span>
    <button class="update-banner-btn" id="updateInstallBtn">Installer & redémarrer</button>
    <button class="update-banner-dismiss" id="updateDismissBtn">✕</button>
  `;
  document.body.prepend(banner);
  /** @type {HTMLElement} */ (
    document.getElementById("updateInstallBtn")
  ).addEventListener("click", () => {
    // @ts-ignore
    window.nutsiq.installUpdate();
  });
  /** @type {HTMLElement} */ (
    document.getElementById("updateDismissBtn")
  ).addEventListener("click", () => {
    banner.remove();
  });
}

// ────────────────────────────────────────────
// Onboarding (first run)
// ────────────────────────────────────────────
const onboardingModal = /** @type {HTMLElement} */ (
  document.getElementById("onboardingModal")
);
const onboardingSelectBtn = /** @type {HTMLElement} */ (
  document.getElementById("onboardingSelectBtn")
);
const onboardingSkipBtn = /** @type {HTMLElement} */ (
  document.getElementById("onboardingSkipBtn")
);

function showOnboarding() {
  onboardingModal.classList.remove("hidden");
}

function hideOnboarding() {
  onboardingModal.classList.add("hidden");
}

onboardingSelectBtn.addEventListener("click", async () => {
  // @ts-ignore
  const dir = await window.nutsiq.selectDirectory();
  if (dir) {
    hudConfig.hhDirectories = { winamax: dir };
    await saveConfig();
    // @ts-ignore
    await window.nutsiq.restartSidecar(dir);
  }
  hideOnboarding();
});

onboardingSkipBtn.addEventListener("click", () => {
  hideOnboarding();
});

// ────────────────────────────────────────────
// Session bar
// ────────────────────────────────────────────
function renderSession() {
  if (!currentSession || currentSession.endedAt) {
    sessionBar.classList.add("hidden");
    if (sessionDurationTimer) {
      clearInterval(sessionDurationTimer);
      sessionDurationTimer = null;
    }
    return;
  }

  sessionBar.classList.remove("hidden");

  // Hands.
  sessionHandsEl.textContent = `${currentSession.hands} main${currentSession.hands !== 1 ? "s" : ""}`;

  // Context: tables count + format + activity indicator.
  const activeTables = getActiveTables();
  const tableCount = activeTables.length;
  const formatLabel =
    currentMaxPlayers <= 2
      ? "HU"
      : currentMaxPlayers <= 3
        ? "3-max"
        : currentMaxPlayers <= 6
          ? "6-max"
          : "FR";
  const activityClass =
    lastHandAt && Date.now() - lastHandAt < 30_000 ? "live" : "idle";
  sessionContextEl.innerHTML =
    `<span class="session-tables">${tableCount} table${tableCount !== 1 ? "s" : ""}</span>` +
    `<span class="session-format">${formatLabel}</span>` +
    `<span class="session-activity ${activityClass}" title="Dernière main reçue"></span>`;

  // Stats.
  const parts = [];
  if (currentSession.vpip != null)
    parts.push(
      `<span class="session-stat"><span class="session-stat-label">VPIP</span><span class="session-stat-value">${Math.round(currentSession.vpip)}</span></span>`,
    );
  if (currentSession.pfr != null)
    parts.push(
      `<span class="session-stat"><span class="session-stat-label">PFR</span><span class="session-stat-value">${Math.round(currentSession.pfr)}</span></span>`,
    );
  if (currentSession.af != null)
    parts.push(
      `<span class="session-stat"><span class="session-stat-label">AF</span><span class="session-stat-value">${currentSession.af.toFixed(1)}</span></span>`,
    );
  sessionStatsEl.innerHTML = parts.join("");

  // Duration timer — update every second.
  updateSessionDuration();
  if (!sessionDurationTimer) {
    sessionDurationTimer = setInterval(updateSessionDuration, 1000);
  }
}

function updateSessionDuration() {
  if (!currentSession || !currentSession.startedAt) return;
  const start = new Date(currentSession.startedAt).getTime();
  const elapsed = Math.max(0, Math.floor((Date.now() - start) / 1000));
  const h = Math.floor(elapsed / 3600);
  const m = Math.floor((elapsed % 3600) / 60);
  const s = elapsed % 60;
  sessionDurationEl.textContent =
    h > 0
      ? `${h}:${String(m).padStart(2, "0")}:${String(s).padStart(2, "0")}`
      : `${String(m).padStart(2, "0")}:${String(s).padStart(2, "0")}`;
}

// ────────────────────────────────────────────
// Mini-replayer
// ────────────────────────────────────────────
/** @type {Record<string, { symbol: string, name: string }>} */
const SUITS = {
  s: { symbol: "♠", name: "spades" },
  h: { symbol: "♥", name: "hearts" },
  d: { symbol: "♦", name: "diamonds" },
  c: { symbol: "♣", name: "clubs" },
};

const STREET_NAMES = ["Preflop", "Flop", "Turn", "River"];
const STREET_KEYS = ["Preflop", "Flop", "Turn", "River"];

/** @type {Record<string, string>} action type → display label */
const ACTION_LABELS = {
  Fold: "fold",
  Check: "check",
  Call: "call",
  Bet: "bet",
  Raise: "raise",
};

/**
 * Render a single card as HTML.
 * @param {string} card  e.g. "Ah", "Tc", "2d"
 * @param {number} [index] for stagger animation delay
 * @returns {string}
 */
function renderCard(card, index) {
  if (!card || card.length !== 2 || !SUITS[card[1]]) {
    return '<span class="hud-card-back"></span>';
  }
  const rank = card[0] === "T" ? "10" : card[0];
  const suit = SUITS[card[1]];
  const style =
    typeof index === "number" ? ` style="--card-index:${index}"` : "";
  const boardAttr = typeof index === "number" ? " data-board" : "";
  return `<span class="hud-card" data-suit="${suit.name}"${boardAttr}${style}><span class="hud-card-rank">${rank}</span><span class="hud-card-suit">${suit.symbol}</span></span>`;
}

/**
 * Get the maximum street index present in the hand's actions or board.
 * @param {HandSummary} hand
 * @returns {number} 0=Preflop, 1=Flop, 2=Turn, 3=River
 */
function getMaxStreet(hand) {
  let max = 0;
  for (const a of hand.actions) {
    const idx = STREET_KEYS.indexOf(a.street);
    if (idx > max) max = idx;
  }
  // Also check board length: 3=Flop, 4=Turn, 5=River.
  if (hand.board.length >= 5) max = Math.max(max, 3);
  else if (hand.board.length >= 4) max = Math.max(max, 2);
  else if (hand.board.length >= 3) max = Math.max(max, 1);
  return max;
}

/**
 * Get the board cards visible at a given street.
 * @param {string[]} board
 * @param {number} street
 * @returns {string[]}
 */
function boardAtStreet(board, street) {
  if (street <= 0) return [];
  if (street === 1) return board.slice(0, 3);
  if (street === 2) return board.slice(0, 4);
  return board.slice(0, 5);
}

/**
 * Format a chip amount as a compact string.
 * @param {number} amount
 * @returns {string}
 */
function formatChips(amount) {
  if (amount >= 1000000) return `${(amount / 1000000).toFixed(1)}M`;
  if (amount >= 10000) return `${(amount / 1000).toFixed(0)}k`;
  if (amount >= 1000) return `${(amount / 1000).toFixed(1)}k`;
  return amount.toLocaleString("fr-FR");
}

function renderReplayer() {
  if (!replayerEl) return;
  if (!lastHand || !replayerVisible) {
    replayerEl.classList.add("hidden");
    return;
  }

  replayerEl.classList.remove("hidden");

  // Header.
  const shortId =
    lastHand.handId.length > 12
      ? "…" + lastHand.handId.slice(-10)
      : lastHand.handId;
  replayerHandId.textContent = `Main ${shortId}`;
  replayerBlinds.textContent = `${formatChips(lastHand.smallBlind)}/${formatChips(lastHand.bigBlind)}`;

  // Hero cards.
  if (lastHand.heroCards && lastHand.heroCards.length > 0) {
    replayerHeroCards.innerHTML = lastHand.heroCards
      .map((c) => renderCard(c))
      .join("");
  } else {
    replayerHeroCards.innerHTML =
      '<span class="hud-card-back"></span><span class="hud-card-back"></span>';
  }

  // Board cards (revealed per street).
  const visibleBoard = boardAtStreet(lastHand.board, replayerStreet);
  replayerBoard.innerHTML =
    visibleBoard.length > 0
      ? visibleBoard.map((c, i) => renderCard(c, i)).join("")
      : "";

  // Street buttons.
  const maxStreet = getMaxStreet(lastHand);
  const streetBtns = replayerEl.querySelectorAll(".replayer-street-btn");
  for (const btn of streetBtns) {
    const s = Number(btn.getAttribute("data-street"));
    btn.classList.toggle("active", s === replayerStreet);
    /** @type {HTMLButtonElement} */ (btn).disabled = s > maxStreet;
  }

  // Actions for current street.
  const streetKey = STREET_KEYS[replayerStreet];
  const streetActions = lastHand.actions.filter((a) => a.street === streetKey);
  if (streetActions.length > 0) {
    replayerActions.innerHTML = streetActions
      .map((a) => {
        const isHero = lastHand.hero && a.player === lastHand.hero;
        const heroClass = isHero ? " hero" : "";
        const label = ACTION_LABELS[a.type] || a.type.toLowerCase();
        const amountHtml =
          a.amount > 0
            ? `<span class="replayer-action-amount">${formatChips(a.amount)}</span>`
            : "";
        const allInHtml = a.allIn
          ? '<span class="replayer-action-allin">all-in</span>'
          : "";
        return `<div class="replayer-action"><span class="replayer-action-player${heroClass}">${esc(a.player)}</span><span class="replayer-action-type">${label}</span>${amountHtml}${allInHtml}</div>`;
      })
      .join("");
  } else {
    replayerActions.innerHTML = "";
  }

  // Results.
  if (lastHand.results && lastHand.results.length > 0) {
    replayerResults.innerHTML = lastHand.results
      .map((r) => {
        const isHero = lastHand.hero && r.player === lastHand.hero;
        const heroClass = isHero ? " hero" : "";
        return `<span class="replayer-result"><span class="replayer-result-player${heroClass}">${esc(r.player)}</span><span class="replayer-result-amount">+${formatChips(r.amount)}</span></span>`;
      })
      .join("");
  } else {
    replayerResults.innerHTML = "";
  }

  // Tag button state.
  updateTagButton();
}

// Street navigation — event delegation.
if (replayerEl) {
  replayerEl.addEventListener("click", (e) => {
    const btn = /** @type {HTMLElement} */ (e.target).closest(
      ".replayer-street-btn",
    );
    if (!btn || /** @type {HTMLButtonElement} */ (btn).disabled) return;
    replayerStreet = Number(btn.getAttribute("data-street"));
    renderReplayer();
  });
}

if (replayerCloseBtn) {
  replayerCloseBtn.addEventListener("click", () => {
    replayerVisible = false;
    replayerEl.classList.add("hidden");
  });
}

// ── Hand tagging ──

/** Check if a hand is tagged. */
function isHandTagged(handId) {
  return hudConfig.taggedHands.some((h) => h.handId === handId);
}

/** Toggle tag on the current hand. */
function toggleTagHand() {
  if (!lastHand) return;
  const idx = hudConfig.taggedHands.findIndex(
    (h) => h.handId === lastHand.handId,
  );
  if (idx >= 0) {
    hudConfig.taggedHands.splice(idx, 1);
  } else {
    if (hudConfig.taggedHands.length >= 50) hudConfig.taggedHands.pop();
    hudConfig.taggedHands.unshift(lastHand);
  }
  saveConfig();
  updateTagButton();
  updateTaggedBadge();
}

function updateTagButton() {
  if (!lastHand || !replayerTagBtn) return;
  const tagged = isHandTagged(lastHand.handId);
  replayerTagBtn.textContent = tagged ? "★" : "☆";
  replayerTagBtn.classList.toggle("active", tagged);
  replayerTagBtn.title = tagged ? "Retirer le tag" : "Taguer cette main";
}

function updateTaggedBadge() {
  const count = hudConfig.taggedHands.length;
  if (count > 0) {
    taggedBadge.textContent = count > 9 ? "9+" : String(count);
    taggedBadge.classList.remove("hidden");
  } else {
    taggedBadge.classList.add("hidden");
  }
}

if (replayerTagBtn) replayerTagBtn.addEventListener("click", toggleTagHand);

// Tagged hands panel.
function renderTaggedPanel() {
  if (hudConfig.taggedHands.length === 0) {
    taggedList.innerHTML = '<div class="notif-empty">Aucune main tagguée</div>';
    return;
  }
  taggedList.innerHTML = "";
  for (const h of hudConfig.taggedHands) {
    const item = document.createElement("div");
    item.className = "tagged-item";
    const cardsHtml =
      h.heroCards && h.heroCards.length > 0
        ? h.heroCards.map((c) => renderCard(c)).join("")
        : "";
    const shortId = h.handId.length > 12 ? "…" + h.handId.slice(-10) : h.handId;
    item.innerHTML = `
      <div class="tagged-item-cards">${cardsHtml}</div>
      <div class="tagged-item-info">
        <span class="tagged-item-id">${esc(shortId)}</span>
        <span class="tagged-item-blinds">${formatChips(h.smallBlind)}/${formatChips(h.bigBlind)}</span>
      </div>
      <button class="tagged-item-del" title="Supprimer">✕</button>
    `;
    // Click to load in replayer.
    item.querySelector(".tagged-item-info")?.addEventListener("click", () => {
      lastHand = h;
      replayerStreet = getMaxStreet(h);
      replayerVisible = true;
      renderReplayer();
      updateTagButton();
      taggedPanel.classList.add("hidden");
    });
    // Delete.
    item.querySelector(".tagged-item-del")?.addEventListener("click", () => {
      hudConfig.taggedHands = hudConfig.taggedHands.filter(
        (t) => t.handId !== h.handId,
      );
      saveConfig();
      updateTaggedBadge();
      updateTagButton();
      renderTaggedPanel();
    });
    taggedList.appendChild(item);
  }
}

function toggleTaggedPanel() {
  const isOpen = !taggedPanel.classList.contains("hidden");
  if (isOpen) {
    taggedPanel.classList.add("hidden");
  } else {
    renderTaggedPanel();
    taggedPanel.classList.remove("hidden");
  }
}

taggedBtn.addEventListener("click", toggleTaggedPanel);

taggedClearBtn.addEventListener("click", () => {
  hudConfig.taggedHands = [];
  saveConfig();
  updateTaggedBadge();
  updateTagButton();
  renderTaggedPanel();
});

// Close tagged panel on click outside.
document.addEventListener("mousedown", (e) => {
  if (
    !taggedPanel.classList.contains("hidden") &&
    !taggedPanel.contains(/** @type {Node} */ (e.target)) &&
    !taggedBtn.contains(/** @type {Node} */ (e.target))
  ) {
    taggedPanel.classList.add("hidden");
  }
});

// ────────────────────────────────────────────
// Session recap
// ────────────────────────────────────────────
/**
 * Show the session recap modal when a session ends.
 * @param {{ id: string, startedAt: string, endedAt: string|null, hands: number, tables: string[], vpip: number|null, pfr: number|null, af: number|null }} session
 * @param {{ stat: string, direction: string, rate: number, rangeMin: number, rangeMax: number }[]} leaks
 */
function showSessionRecap(session, leaks) {
  // Duration.
  const start = new Date(session.startedAt).getTime();
  const end = session.endedAt
    ? new Date(session.endedAt).getTime()
    : Date.now();
  const elapsed = Math.max(0, Math.floor((end - start) / 1000));
  const h = Math.floor(elapsed / 3600);
  const m = Math.floor((elapsed % 3600) / 60);
  const durationStr = h > 0 ? `${h}h${String(m).padStart(2, "0")}` : `${m}min`;

  // Tables.
  const tableNames = (session.tables || [])
    .map((t) => shortenTableName(t))
    .join(", ");

  // Metrics row.
  const metricsHtml = `
    <div class="recap-metrics">
      <div class="recap-metric">
        <span class="recap-metric-value">${durationStr}</span>
        <span class="recap-metric-label">Durée</span>
      </div>
      <div class="recap-metric">
        <span class="recap-metric-value">${session.hands}</span>
        <span class="recap-metric-label">Mains</span>
      </div>
      <div class="recap-metric">
        <span class="recap-metric-value">${(session.tables || []).length}</span>
        <span class="recap-metric-label">Table${(session.tables || []).length !== 1 ? "s" : ""}</span>
      </div>
    </div>
  `;

  // Hero stats — enriched with gap analysis.
  let statsHtml = "";
  const statItems = [];
  if (session.vpip != null)
    statItems.push({ label: "VPIP", value: Math.round(session.vpip), ref: "20–28%" });
  if (session.pfr != null)
    statItems.push({ label: "PFR", value: Math.round(session.pfr), ref: "15–22%" });
  if (session.af != null)
    statItems.push({ label: "AF", value: session.af.toFixed(1), ref: "1.5–3.0" });
  if (session.vpip != null && session.pfr != null) {
    const gap = Math.round(session.vpip - session.pfr);
    statItems.push({ label: "Gap V-P", value: gap, ref: "≤ 8 pts" });
  }
  if (statItems.length > 0) {
    statsHtml = `
      <div>
        <div class="recap-section-title">🎯 Tes stats</div>
        <div class="recap-stats">
          ${statItems.map((s) => `<div class="recap-stat"><span class="recap-stat-value">${s.value}</span><span class="recap-stat-label">${s.label}</span><span class="recap-stat-ref">${s.ref}</span></div>`).join("")}
        </div>
      </div>
    `;
  }

  // Tagged hands summary.
  const taggedCount = sessionHands.filter((h) => hudConfig.notes[`tag:${h.handId}`]).length;
  let taggedHtml = "";
  if (taggedCount > 0) {
    taggedHtml = `
      <div>
        <div class="recap-section-title">⭐ Mains marquées</div>
        <div class="recap-tagged">${taggedCount} main${taggedCount > 1 ? "s" : ""} à revoir</div>
      </div>
    `;
  }

  // Leaks section.
  let leaksHtml = "";
  if (leaks.length > 0) {
    const leakItems = leaks
      .map((l) => {
        const label = LEAK_STAT_LABELS[l.stat] || l.stat;
        const dir = l.direction === "TooLow" ? "↓" : "↑";
        return `
        <div class="recap-leak">
          <span class="recap-leak-icon">⚠️</span>
          <span class="recap-leak-label">${esc(label)} ${dir}</span>
          <span class="recap-leak-detail">${l.rate.toFixed(1)}% vs ${l.rangeMin.toFixed(0)}–${l.rangeMax.toFixed(0)}%</span>
        </div>`;
      })
      .join("");
    leaksHtml = `
      <div>
        <div class="recap-section-title">⚠️ Leaks détectés (${leaks.length})</div>
        <div class="recap-leaks">${leakItems}</div>
      </div>
    `;
  } else {
    leaksHtml = `
      <div>
        <div class="recap-section-title">✅ Leaks</div>
        <div class="recap-clean">
          <span>✅</span>
          <span>Aucun leak détecté — bien joué !</span>
        </div>
      </div>
    `;
  }

  // Tables.
  const tablesHtml = tableNames
    ? `<div class="recap-tables">📍 ${esc(tableNames)}</div>`
    : "";

  // Post-session coaching summary based on hero session stats.
  let coachingHtml = "";
  const coachNotes = [];
  if (session.vpip != null && session.vpip > 30)
    coachNotes.push("⚠️ VPIP élevé — travaille la discipline preflop");
  if (session.vpip != null && session.pfr != null && session.vpip - session.pfr > 12)
    coachNotes.push("📉 Gap VPIP-PFR important — relance davantage tes mains jouées");
  if (session.af != null && session.af < 1)
    coachNotes.push("😴 AF passif — augmente l'agressivité postflop");
  if (session.af != null && session.af > 4)
    coachNotes.push("🔥 AF très agressif — attention au sur-bluff");
  if (leaks.length === 0 && session.hands >= 50)
    coachNotes.push("✅ Session solide, aucun leak détecté");
  if (leaks.length >= 3)
    coachNotes.push("📋 Plusieurs leaks détectés — priorise le travail sur le plus impactant");

  if (coachNotes.length > 0) {
    coachingHtml = `
      <div>
        <div class="recap-section-title">🤖 Bilan coaching</div>
        <div class="recap-coaching-notes">
          ${coachNotes.map((n) => `<div class="recap-coaching-note">${n}</div>`).join("")}
        </div>
      </div>
    `;
  }

  recapBody.innerHTML = metricsHtml + statsHtml + taggedHtml + leaksHtml + coachingHtml + tablesHtml;
  recapModal.classList.remove("hidden");
}

function closeRecap() {
  recapModal.classList.add("hidden");
}

recapCloseBtn.addEventListener("click", closeRecap);
recapModal.addEventListener("click", (e) => {
  if (e.target === recapModal) closeRecap();
});

// ────────────────────────────────────────────
// Session history
// ────────────────────────────────────────────
const SESSIONS_URL = "http://localhost:9876/sessions";
const MONTH_NAMES = [
  "jan",
  "fév",
  "mar",
  "avr",
  "mai",
  "jun",
  "jul",
  "aoû",
  "sep",
  "oct",
  "nov",
  "déc",
];

async function fetchSessions() {
  sessionsListEl.innerHTML = '<div class="sessions-loading">Chargement…</div>';
  try {
    const res = await fetch(SESSIONS_URL);
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    const sessions = await res.json();
    renderSessionHistory(sessions);
  } catch (e) {
    console.error("[sessions]", e);
    sessionsListEl.innerHTML =
      '<div class="sessions-error">Impossible de charger les sessions</div>';
  }
}

/**
 * @param {{ id: string, startedAt: string, endedAt: string|null, hands: number, tables: string[], vpip: number|null, pfr: number|null, af: number|null }[]} sessions
 */
function renderSessionHistory(sessions) {
  if (!sessions || sessions.length === 0) {
    sessionsListEl.innerHTML =
      '<div class="sessions-empty">Aucune session enregistrée</div>';
    return;
  }

  sessionsListEl.innerHTML = "";
  for (const s of sessions) {
    const start = new Date(s.startedAt);
    const end = s.endedAt ? new Date(s.endedAt) : null;

    // Duration.
    const elapsed = end
      ? Math.max(0, Math.floor((end.getTime() - start.getTime()) / 1000))
      : 0;
    const h = Math.floor(elapsed / 3600);
    const m = Math.floor((elapsed % 3600) / 60);
    const durationStr =
      h > 0 ? `${h}h${String(m).padStart(2, "0")}` : `${m}min`;

    // Date.
    const day = start.getDate();
    const month = MONTH_NAMES[start.getMonth()];

    // Tables.
    const tableNames = (s.tables || [])
      .map((t) => shortenTableName(t))
      .join(", ");

    // Stats.
    let statsHtml = "";
    const parts = [];
    if (s.vpip != null)
      parts.push(
        `<span class="shi-stat"><span class="shi-stat-label">VPIP</span><span class="shi-stat-value">${Math.round(s.vpip)}</span></span>`,
      );
    if (s.pfr != null)
      parts.push(
        `<span class="shi-stat"><span class="shi-stat-label">PFR</span><span class="shi-stat-value">${Math.round(s.pfr)}</span></span>`,
      );
    if (s.af != null)
      parts.push(
        `<span class="shi-stat"><span class="shi-stat-label">AF</span><span class="shi-stat-value">${s.af.toFixed(1)}</span></span>`,
      );
    if (parts.length > 0)
      statsHtml = `<div class="shi-stats">${parts.join("")}</div>`;

    const item = document.createElement("div");
    item.className = "session-history-item";
    item.innerHTML = `
      <div class="shi-date">
        <span class="shi-day">${day}</span>
        <span class="shi-month">${month}</span>
      </div>
      <div class="shi-body">
        <div class="shi-row">
          <span class="shi-duration">${esc(durationStr)}</span>
          <span class="shi-hands">${s.hands} main${s.hands !== 1 ? "s" : ""}</span>
        </div>
        ${statsHtml}
        ${tableNames ? `<div class="shi-tables">${esc(tableNames)}</div>` : ""}
      </div>
    `;
    sessionsListEl.appendChild(item);
  }
}

// ────────────────────────────────────────────
// Dashboard
// ────────────────────────────────────────────

/** Record a data point for hero stats sparkline. */
function dashRecordStats() {
  if (!currentSession) return;
  dashStatsSeries.push({
    t: Date.now(),
    vpip: currentSession.vpip,
    pfr: currentSession.pfr,
  });
  if (dashStatsSeries.length > DASH_MAX_POINTS) dashStatsSeries.shift();
}

/** Record a data point for table score timeline. */
function dashRecordScore() {
  const players = getAllPlayers();
  const score = computeTableScore(players);
  if (score == null) return;
  dashScoreSeries.push({ t: Date.now(), score });
  if (dashScoreSeries.length > DASH_MAX_POINTS) dashScoreSeries.shift();
}

/** Clear dashboard series (call on session end). */
function dashClearSeries() {
  dashStatsSeries.length = 0;
  dashScoreSeries.length = 0;
  sessionHands.length = 0;
}

/** Full dashboard render. */
function renderDashboard() {
  renderDashStatsChart();
  renderDashDonut();
  renderDashScoreChart();
  renderDashCoach();
  renderDashPosition();
  renderDashHands();
  renderDashTimeline();
}

// ── SVG sparkline (VPIP / PFR) ──
function renderDashStatsChart() {
  if (!dashStatsChartEl) return;
  if (dashStatsSeries.length < 2) {
    dashStatsChartEl.innerHTML =
      '<div class="dash-chart-empty">En attente de données…</div>';
    return;
  }

  const W = 320;
  const H = 100;
  const pad = { t: 8, r: 8, b: 18, l: 30 };
  const iw = W - pad.l - pad.r;
  const ih = H - pad.t - pad.b;

  // Find value range
  let minV = Infinity;
  let maxV = -Infinity;
  for (const pt of dashStatsSeries) {
    if (pt.vpip != null) {
      minV = Math.min(minV, pt.vpip);
      maxV = Math.max(maxV, pt.vpip);
    }
    if (pt.pfr != null) {
      minV = Math.min(minV, pt.pfr);
      maxV = Math.max(maxV, pt.pfr);
    }
  }
  if (!isFinite(minV)) {
    minV = 0;
    maxV = 50;
  }
  const range = Math.max(maxV - minV, 5);
  minV = Math.max(0, minV - range * 0.1);
  maxV = maxV + range * 0.1;

  const tMin = dashStatsSeries[0].t;
  const tMax = dashStatsSeries[dashStatsSeries.length - 1].t;
  const tRange = Math.max(tMax - tMin, 1);

  /** @param {number} v @returns {number} */
  const yPos = (v) => pad.t + ih - ((v - minV) / (maxV - minV)) * ih;
  /** @param {number} t @returns {number} */
  const xPos = (t) => pad.l + ((t - tMin) / tRange) * iw;

  // Build paths
  /** @param {'vpip'|'pfr'} field */
  const buildPath = (field) => {
    const points = dashStatsSeries
      .filter((pt) => pt[field] != null)
      .map((pt) => ({
        x: xPos(pt.t),
        y: yPos(/** @type {number} */ (pt[field])),
      }));
    if (points.length < 2) return "";
    return points
      .map(
        (p, i) => `${i === 0 ? "M" : "L"}${p.x.toFixed(1)},${p.y.toFixed(1)}`,
      )
      .join(" ");
  };

  const vpipPath = buildPath("vpip");
  const pfrPath = buildPath("pfr");

  // Y-axis labels
  const yLabels = [minV, (minV + maxV) / 2, maxV];
  const yLabelsSvg = yLabels
    .map(
      (v) =>
        `<text x="${pad.l - 4}" y="${yPos(v) + 3}" text-anchor="end" fill="var(--text-muted)" font-size="9" font-family="var(--font-display)">${Math.round(v)}</text>`,
    )
    .join("");

  // Grid lines
  const gridLines = yLabels
    .map(
      (v) =>
        `<line x1="${pad.l}" y1="${yPos(v)}" x2="${W - pad.r}" y2="${yPos(v)}" stroke="var(--border-subtle)" stroke-dasharray="3,3" />`,
    )
    .join("");

  dashStatsChartEl.innerHTML = `
    <svg viewBox="0 0 ${W} ${H}" preserveAspectRatio="none">
      ${gridLines}
      ${yLabelsSvg}
      ${vpipPath ? `<path d="${vpipPath}" fill="none" stroke="var(--accent)" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" />` : ""}
      ${pfrPath ? `<path d="${pfrPath}" fill="none" stroke="var(--success)" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" />` : ""}
      <text x="${pad.l + 4}" y="${H - 2}" fill="var(--accent)" font-size="9" font-family="var(--font-display)" font-weight="600">VPIP</text>
      <text x="${pad.l + 40}" y="${H - 2}" fill="var(--success)" font-size="9" font-family="var(--font-display)" font-weight="600">PFR</text>
    </svg>
  `;
}

// ── Donut chart (player types) ──
/** @type {Record<string, { label: string, color: string }>} */
const DASH_TYPE_COLORS = {
  fish: { label: "Fish", color: "#3ddc97" },
  whale: { label: "Whale", color: "#2ab87c" },
  nit: { label: "Nit", color: "#5fb3e6" },
  rock: { label: "Rock", color: "#4a9ede" },
  tag: { label: "TAG", color: "#a78bfa" },
  lag: { label: "LAG", color: "#f59e0b" },
  maniac: { label: "Maniac", color: "#ff6b6b" },
  unknown: { label: "Inconnu", color: "#87978e" },
};

function renderDashDonut() {
  if (!dashDonutChartEl) return;
  const players = getAllPlayers().filter((p) => p.playerName !== heroName);
  if (players.length === 0) {
    dashDonutChartEl.innerHTML =
      '<div class="dash-chart-empty">Aucun adversaire</div>';
    return;
  }

  /** @type {Record<string, number>} */
  const counts = {};
  for (const p of players) {
    const type =
      p.hands >= MIN_HANDS_FOR_TYPE
        ? getPlayerType(p)
        : "unknown";
    counts[type] = (counts[type] || 0) + 1;
  }

  const total = players.length;
  const entries = Object.entries(counts).sort((a, b) => b[1] - a[1]);

  // SVG donut
  const cx = 60;
  const cy = 60;
  const r = 48;
  const strokeW = 14;
  const circumference = 2 * Math.PI * r;
  let offset = 0;
  const arcs = [];

  for (const [type, count] of entries) {
    const frac = count / total;
    const dashLen = frac * circumference;
    const gap = circumference - dashLen;
    const color = DASH_TYPE_COLORS[type]?.color || "#87978e";
    arcs.push(
      `<circle cx="${cx}" cy="${cy}" r="${r}" fill="none" stroke="${color}" stroke-width="${strokeW}" stroke-dasharray="${dashLen.toFixed(1)} ${gap.toFixed(1)}" stroke-dashoffset="${(-offset).toFixed(1)}" transform="rotate(-90 ${cx} ${cy})" />`,
    );
    offset += dashLen;
  }

  // Center label
  const centerText = `<text x="${cx}" y="${cy - 4}" text-anchor="middle" fill="var(--text-primary)" font-size="18" font-family="var(--font-display)" font-weight="700">${total}</text>
    <text x="${cx}" y="${cy + 10}" text-anchor="middle" fill="var(--text-muted)" font-size="9" font-family="var(--font-display)">joueurs</text>`;

  // Legend
  const legendHtml = entries
    .map(
      ([type, count]) =>
        `<span class="dash-donut-legend-item"><span class="dash-donut-legend-dot" style="background:${DASH_TYPE_COLORS[type]?.color || "#87978e"}"></span>${DASH_TYPE_COLORS[type]?.label || type} <span class="dash-donut-legend-count">${count}</span></span>`,
    )
    .join("");

  dashDonutChartEl.innerHTML = `
    <svg viewBox="0 0 120 120" width="120" height="120">
      ${arcs.join("")}
      ${centerText}
    </svg>
    <div class="dash-donut-legend">${legendHtml}</div>
  `;
}

// ── Table Score timeline ──
function renderDashScoreChart() {
  if (!dashScoreChartEl) return;
  if (dashScoreSeries.length < 2) {
    dashScoreChartEl.innerHTML =
      '<div class="dash-chart-empty">En attente de données…</div>';
    return;
  }

  const W = 320;
  const H = 100;
  const pad = { t: 8, r: 8, b: 18, l: 30 };
  const iw = W - pad.l - pad.r;
  const ih = H - pad.t - pad.b;

  const tMin = dashScoreSeries[0].t;
  const tMax = dashScoreSeries[dashScoreSeries.length - 1].t;
  const tRange = Math.max(tMax - tMin, 1);

  const yPos = (/** @type {number} */ v) => pad.t + ih - (v / 100) * ih;
  const xPos = (/** @type {number} */ t) => pad.l + ((t - tMin) / tRange) * iw;

  // Build path
  const points = dashScoreSeries.map((pt) => ({
    x: xPos(pt.t),
    y: yPos(pt.score),
  }));
  const path = points
    .map((p, i) => `${i === 0 ? "M" : "L"}${p.x.toFixed(1)},${p.y.toFixed(1)}`)
    .join(" ");

  // Gradient fill area
  const area =
    path +
    ` L${points[points.length - 1].x.toFixed(1)},${(H - pad.b).toFixed(1)} L${points[0].x.toFixed(1)},${(H - pad.b).toFixed(1)} Z`;

  // Grid + labels
  const yVals = [0, 25, 50, 75, 100];
  const gridLines = yVals
    .map(
      (v) =>
        `<line x1="${pad.l}" y1="${yPos(v)}" x2="${W - pad.r}" y2="${yPos(v)}" stroke="var(--border-subtle)" stroke-dasharray="3,3" />`,
    )
    .join("");
  const yLabels = yVals
    .map(
      (v) =>
        `<text x="${pad.l - 4}" y="${yPos(v) + 3}" text-anchor="end" fill="var(--text-muted)" font-size="9" font-family="var(--font-display)">${v}</text>`,
    )
    .join("");

  // Score zones (soft ≥50, tough <35)
  const lastScore = dashScoreSeries[dashScoreSeries.length - 1].score;
  const lineColor =
    lastScore >= 65
      ? "var(--success)"
      : lastScore >= 50
        ? "var(--accent)"
        : lastScore >= 35
          ? "var(--text-secondary)"
          : "var(--info)";

  dashScoreChartEl.innerHTML = `
    <svg viewBox="0 0 ${W} ${H}" preserveAspectRatio="none">
      <defs>
        <linearGradient id="scoreGrad" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" stop-color="${lineColor}" stop-opacity="0.2" />
          <stop offset="100%" stop-color="${lineColor}" stop-opacity="0" />
        </linearGradient>
      </defs>
      ${gridLines}
      ${yLabels}
      <path d="${area}" fill="url(#scoreGrad)" />
      <path d="${path}" fill="none" stroke="${lineColor}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" />
      <circle cx="${points[points.length - 1].x.toFixed(1)}" cy="${points[points.length - 1].y.toFixed(1)}" r="3" fill="${lineColor}" />
      <text x="${W - pad.r}" y="${H - 2}" text-anchor="end" fill="${lineColor}" font-size="9" font-family="var(--font-display)" font-weight="600">${lastScore}</text>
    </svg>
  `;
}

// ── Coach rapide ──
/** @typedef {{ icon: string, text: string, detail?: string }} CoachTip */

/**
 * Formats a hero stat detail line: "VPIP: 35% (sur 50 mains) · Réf: 20–28%".
 * @param {string} label
 * @param {number} value
 * @param {number} sample
 * @param {string} ref reference range
 * @returns {string}
 */
function heroStatDetail(label, value, sample, ref) {
  const conf =
    sample < 30 ? "⚠ Faible échantillon" : sample < 100 ? "~ Échantillon moyen" : "";
  return `${label}: <strong>${Math.round(value)}%</strong> (sur ${sample} mains) · Réf: ${ref}${conf ? ` · ${conf}` : ""}`;
}

function renderDashCoach() {
  const players = getAllPlayers().filter(
    (p) => p.playerName !== heroName && p.hands >= MIN_HANDS_FOR_TYPE,
  );
  if (players.length === 0) {
    dashCoachEl.innerHTML =
      '<div class="dash-coach-empty">En attente de données…</div>';
    return;
  }

  /** @type {CoachTip[]} */
  const tips = [];

  // Count types
  /** @type {Record<string, number>} */
  const typeCounts = {};
  for (const p of players) {
    const type = getPlayerType(p);
    typeCounts[type] = (typeCounts[type] || 0) + 1;
  }

  const fishCount = (typeCounts["fish"] || 0) + (typeCounts["whale"] || 0);
  const nitCount = (typeCounts["nit"] || 0) + (typeCounts["rock"] || 0);
  const lagCount = (typeCounts["lag"] || 0) + (typeCounts["maniac"] || 0);

  if (fishCount >= 2) {
    const fishNames = players
      .filter((p) => { const t = getPlayerType(p); return t === "fish" || t === "whale"; })
      .map((p) => p.playerName)
      .join(", ");
    tips.push({
      icon: "🐟",
      text: `<strong>${fishCount} fish/whale</strong> à la table — élargis tes ranges d'isolation et value bet gros`,
      detail: fishNames,
    });
  } else if (fishCount === 1) {
    const fishP = players.find((p) => {
      const t = getPlayerType(p);
      return t === "fish" || t === "whale";
    });
    if (fishP) {
      const vpipSample = fishP.counts ? `(${fishP.counts.vpip}/${fishP.counts.hands})` : "";
      tips.push({
        icon: "🎯",
        text: `<strong>${fishP.playerName}</strong> est fish — isole-le en position, value bet large`,
        detail: `VPIP ${Math.round(fishP.vpip ?? 0)}% ${vpipSample} · ${fishP.hands} mains`,
      });
    }
  }

  if (nitCount >= 3) {
    tips.push({
      icon: "🎰",
      text: `<strong>${nitCount} nits/rocks</strong> — steal les blinds agressivement, 3-bet light profitable`,
    });
  }

  if (lagCount >= 2) {
    tips.push({
      icon: "🔥",
      text: `<strong>${lagCount} LAG/maniac</strong> — resserrer les bluffs, élargir les calls, trap les monsters`,
    });
  }

  // Session-level hero tips with stat details.
  if (currentSession && currentSession.hands >= 10) {
    const hands = currentSession.hands;

    if (currentSession.vpip != null && currentSession.vpip > 30) {
      tips.push({
        icon: "⚠️",
        text: "Ton <strong>VPIP est élevé</strong> — resserre tes ranges preflop",
        detail: heroStatDetail("VPIP", currentSession.vpip, hands, "20–28%"),
      });
    }
    if (currentSession.vpip != null && currentSession.pfr != null) {
      const gap = currentSession.vpip - currentSession.pfr;
      if (gap > 12) {
        tips.push({
          icon: "📉",
          text: `Écart VPIP-PFR de <strong>${Math.round(gap)} pts</strong> — tu limpes/call trop, relance davantage`,
          detail: `VPIP ${Math.round(currentSession.vpip)}% / PFR ${Math.round(currentSession.pfr)}% · Écart normal: ≤8 pts`,
        });
      }
    }
    if (currentSession.af != null && currentSession.af < 1) {
      tips.push({
        icon: "😴",
        text: "AF trop bas — <strong>augmente l'agressivité</strong> postflop (bet/raise vs check/call)",
        detail: `AF: ${currentSession.af.toFixed(1)} (sur ${hands} mains) · Réf: 1.5–3.0`,
      });
    }
    if (currentSession.vpip != null && currentSession.vpip < 15 && hands >= 30) {
      tips.push({
        icon: "🧊",
        text: "Ton <strong>VPIP est très serré</strong> — tu pourrais manquer des spots profitables",
        detail: heroStatDetail("VPIP", currentSession.vpip, hands, "20–28%"),
      });
    }
  }

  // Table softness tip
  const score = computeTableScore(getAllPlayers());
  if (score != null) {
    if (score >= 65) {
      tips.push({
        icon: "💰",
        text: `Table très soft <strong>(score ${score})</strong> — profite, value bet thin, bluff moins`,
      });
    } else if (score < 30) {
      tips.push({
        icon: "🧊",
        text: `Table tough <strong>(score ${score})</strong> — joue tight, choisis tes spots, évite les gros pots marginaux`,
      });
    }
  }

  if (tips.length === 0) {
    dashCoachEl.innerHTML =
      '<div class="dash-coach-empty">Pas assez de données pour des conseils</div>';
    return;
  }

  dashCoachEl.innerHTML = `
    <div class="dash-coach-tips">
      ${tips
        .slice(0, 5)
        .map(
          (t) =>
            `<div class="dash-coach-tip">
              <span class="dash-coach-tip-icon">${t.icon}</span>
              <div class="dash-coach-tip-body">
                <span class="dash-coach-tip-text">${t.text}</span>
                ${t.detail ? `<span class="dash-coach-tip-detail">${t.detail}</span>` : ""}
              </div>
            </div>`,
        )
        .join("")}
    </div>
  `;
}

// ── Hero position analysis ──
function renderDashPosition() {
  // Find the hero player across all tables to get their byPosition data.
  if (!heroName) {
    dashPositionEl.classList.add("hidden");
    return;
  }
  let heroPlayer = null;
  for (const name of getActiveTables()) {
    const players = tables.get(name);
    if (!players) continue;
    const h = players.find((p) => p.playerName === heroName);
    if (h && h.byPosition && h.byPosition.length > 0) {
      // Prefer the entry with most positions.
      if (!heroPlayer || h.byPosition.length > (heroPlayer.byPosition?.length ?? 0))
        heroPlayer = h;
    }
  }

  if (!heroPlayer || !heroPlayer.byPosition || heroPlayer.byPosition.length === 0) {
    dashPositionEl.classList.add("hidden");
    return;
  }

  dashPositionEl.classList.remove("hidden");

  /** @param {number|null} v */
  const fmt = (v) => (v == null ? "—" : String(Math.round(v)));
  /** @param {number|null} v @param {number} lo @param {number} hi */
  const colorClass = (v, lo, hi) => {
    if (v == null) return "";
    if (v < lo) return ' class="pos-cold"';
    if (v > hi) return ' class="pos-hot"';
    return "";
  };

  let rows = "";
  for (const ps of heroPlayer.byPosition) {
    rows += `<tr>
      <td class="pos-cell-label">${esc(ps.position)}</td>
      <td class="pos-cell"${colorClass(ps.vpip, 18, 32)}>${fmt(ps.vpip)}</td>
      <td class="pos-cell"${colorClass(ps.pfr, 14, 24)}>${fmt(ps.pfr)}</td>
      <td class="pos-cell">${fmt(ps.rfi)}</td>
      <td class="pos-cell">${fmt(ps.steal)}</td>
      <td class="pos-cell pos-cell-hands">${ps.hands}</td>
    </tr>`;
  }

  dashPositionBodyEl.innerHTML = `
    <table class="positional-table positional-table--hero">
      <thead><tr><th></th><th>VPIP</th><th>PFR</th><th>RFI</th><th>STL</th><th class="pos-th-hands">h</th></tr></thead>
      <tbody>${rows}</tbody>
    </table>
    <div class="dash-position-hint">Vert = dans la norme · Rouge = hors norme · Gris = données insuffisantes</div>
  `;
}

// ── Hand history ──
function renderDashHands() {
  dashHandsCountEl.textContent = String(sessionHands.length);

  // Update table filter dropdown with unique table names.
  const uniqueTables = [...new Set(sessionHands.map((h) => h.table))];
  const currentFilter = dashHandsTableFilter.value;
  const opts = ['<option value="">Toutes les tables</option>'];
  for (const t of uniqueTables) {
    const sel = t === currentFilter ? " selected" : "";
    opts.push(`<option value="${esc(t)}"${sel}>${esc(shortenTableName(t))}</option>`);
  }
  dashHandsTableFilter.innerHTML = opts.join("");

  // Apply filters.
  const tableFilter = dashHandsTableFilter.value;
  const playerFilter = dashHandsPlayerFilter.value.trim().toLowerCase();
  const filtered = sessionHands.filter((h) => {
    if (tableFilter && h.table !== tableFilter) return false;
    if (playerFilter && !h.players.some((p) => p.name.toLowerCase().includes(playerFilter)))
      return false;
    return true;
  });

  if (filtered.length === 0) {
    dashHandsListEl.innerHTML =
      sessionHands.length === 0
        ? '<div class="dash-timeline-empty">Aucune main cette session</div>'
        : '<div class="dash-timeline-empty">Aucun résultat pour ces filtres</div>';
    return;
  }

  dashHandsListEl.innerHTML = filtered
    .slice(0, 30)
    .map((h) => {
      const idx = sessionHands.indexOf(h);
      const shortId =
        h.handId.length > 10 ? "…" + h.handId.slice(-8) : h.handId;
      const cards =
        h.heroCards && h.heroCards.length > 0
          ? h.heroCards.map((c) => renderCard(c)).join("")
          : '<span class="hud-card-back"></span><span class="hud-card-back"></span>';
      const blinds = `${formatChips(h.smallBlind)}/${formatChips(h.bigBlind)}`;
      const maxSt = getMaxStreet(h);
      const streetLabel = STREET_NAMES[maxSt] || "Preflop";
      const heroResult = h.results.find((r) => h.hero && r.player === h.hero);
      const resultHtml = heroResult
        ? `<span class="dash-hand-won">+${formatChips(heroResult.amount)}</span>`
        : "";
      const shortTable = shortenTableName(h.table);
      return `
      <div class="dash-hand-item" data-hand-idx="${idx}">
        <div class="dash-hand-cards">${cards}</div>
        <div class="dash-hand-info">
          <span class="dash-hand-id">${esc(shortId)}</span>
          <span class="dash-hand-blinds">${esc(blinds)}</span>
          <span class="dash-hand-street">${esc(streetLabel)}</span>
        </div>
        <div class="dash-hand-right">
          ${resultHtml}
          <span class="dash-hand-table">${esc(shortTable)}</span>
        </div>
      </div>`;
    })
    .join("");
}

// Re-render hand list when filters change.
dashHandsTableFilter.addEventListener("change", renderDashHands);
dashHandsPlayerFilter.addEventListener("input", renderDashHands);

// Hand click → open in replayer
dashHandsListEl.addEventListener("click", (e) => {
  const item = /** @type {HTMLElement} */ (e.target).closest(".dash-hand-item");
  if (!item) return;
  const idx = Number(item.getAttribute("data-hand-idx"));
  const hand = sessionHands[idx];
  if (!hand) return;

  lastHand = hand;
  replayerStreet = getMaxStreet(hand);
  replayerVisible = true;
  renderReplayer();
  // Scroll to the replayer so the user sees it.
  if (replayerEl)
    replayerEl.scrollIntoView({ behavior: "smooth", block: "nearest" });
});

// ── Alert timeline ──
function renderDashTimeline() {
  const alerts = alertHistory.slice(0, 20);
  dashAlertCountEl.textContent = String(alertHistory.length);

  if (alerts.length === 0) {
    dashTimelineEl.innerHTML =
      '<div class="dash-timeline-empty">Aucune alerte cette session</div>';
    return;
  }

  dashTimelineEl.innerHTML = alerts
    .map((a) => {
      const d = new Date(a.time);
      const timeStr = `${String(d.getHours()).padStart(2, "0")}:${String(d.getMinutes()).padStart(2, "0")}`;
      return `
        <div class="dash-timeline-item">
          <span class="dash-timeline-time">${timeStr}</span>
          <span class="dash-timeline-icon">${a.icon}</span>
          <span class="dash-timeline-title">${esc(a.title)}</span>
          <span class="dash-timeline-desc">${esc(a.desc)}</span>
        </div>
      `;
    })
    .join("");
}

// ────────────────────────────────────────────
// Quick Ranges widget
// ────────────────────────────────────────────

const qrGrid = /** @type {HTMLElement} */ (document.getElementById("qrGrid"));
const qrSpotTabs = /** @type {HTMLElement} */ (
  document.getElementById("qrSpotTabs")
);
const qrBandSelect = /** @type {HTMLSelectElement} */ (
  document.getElementById("qrBandSelect")
);
const qrBandGroup = /** @type {HTMLElement} */ (
  document.getElementById("qrBandGroup")
);
const qrPositionSelect = /** @type {HTMLSelectElement} */ (
  document.getElementById("qrPositionSelect")
);
const qrVsSelect = /** @type {HTMLSelectElement} */ (
  document.getElementById("qrVsSelect")
);
const qrVsGroup = /** @type {HTMLElement} */ (
  document.getElementById("qrVsGroup")
);
const qrVsLabel = /** @type {HTMLElement} */ (
  document.getElementById("qrVsLabel")
);
const qrPosLabel = /** @type {HTMLElement} */ (
  document.getElementById("qrPosLabel")
);
const qrLegend = /** @type {HTMLElement} */ (
  document.getElementById("qrLegend")
);
const qrComboCount = /** @type {HTMLElement} */ (
  document.getElementById("qrComboCount")
);
const qrSourceEl = /** @type {HTMLElement} */ (
  document.getElementById("qrSource")
);

const qrStackSelect = /** @type {HTMLSelectElement} */ (
  document.getElementById("qrStackSelect")
);
const qrStackGroup = /** @type {HTMLElement} */ (
  document.getElementById("qrStackGroup")
);

let qrSpot = "open"; // "open" | "defence" | "vs3bet" | "pushfold"

/** Build the 13×13 cell grid once. */
function initQrGrid() {
  qrGrid.innerHTML = "";
  for (let r = 0; r < 13; r++) {
    for (let c = 0; c < 13; c++) {
      const cell = document.createElement("div");
      cell.className = "qr-cell" + (r === c ? " qr-cell--pair" : "");
      cell.textContent = HAND_NAMES[r][c];
      cell.dataset.hand = HAND_NAMES[r][c];
      cell.title = HAND_NAMES[r][c];
      qrGrid.appendChild(cell);
    }
  }
}

/** Get the current table format string. */
function qrFormat() {
  return detectFormat(currentMaxPlayers);
}

/** Populate position dropdown based on spot & format. */
function qrPopulatePositions() {
  const format = qrFormat();
  qrPositionSelect.innerHTML = "";

  if (qrSpot === "open") {
    const positions = OPEN_POSITIONS[format] || OPEN_POSITIONS.sixMax;
    for (const pos of positions) {
      const opt = document.createElement("option");
      opt.value = pos;
      opt.textContent = pos;
      qrPositionSelect.appendChild(opt);
    }
    // Default to CO or the last available
    const defaultPos = positions.includes("CO")
      ? "CO"
      : positions[positions.length - 1];
    qrPositionSelect.value = defaultPos;
  } else if (qrSpot === "defence") {
    const defenders = DEFENDER_POSITIONS[format] || DEFENDER_POSITIONS.sixMax;
    for (const pos of defenders) {
      const opt = document.createElement("option");
      opt.value = pos;
      opt.textContent = pos;
      qrPositionSelect.appendChild(opt);
    }
    qrPositionSelect.value = defenders[0]; // BB by default
  } else if (qrSpot === "vs3bet") {
    const openers = availableVs3BetOpeners(format);
    for (const pos of openers) {
      const opt = document.createElement("option");
      opt.value = pos;
      opt.textContent = pos;
      qrPositionSelect.appendChild(opt);
    }
    const defaultPos = openers.includes("CO") ? "CO" : openers[0];
    qrPositionSelect.value = defaultPos;
  } else if (qrSpot === "pushfold") {
    const positions = pushShovePositions(format);
    for (const pos of positions) {
      const opt = document.createElement("option");
      opt.value = pos;
      opt.textContent = POSITION_LABELS[pos] || pos;
      qrPositionSelect.appendChild(opt);
    }
    const defaultPos = positions.includes("BTN")
      ? "BTN"
      : positions[positions.length - 1];
    qrPositionSelect.value = defaultPos;
  }

  qrPopulateVs();
}

/** Populate the "Vs" dropdown (for defence & vs3bet spots). */
function qrPopulateVs() {
  const format = qrFormat();
  qrVsSelect.innerHTML = "";

  if (qrSpot === "defence") {
    const defender = qrPositionSelect.value;
    const openers = availableOpeners(format, defender);
    for (const pos of openers) {
      const opt = document.createElement("option");
      opt.value = pos;
      opt.textContent = pos;
      qrVsSelect.appendChild(opt);
    }
    // Default: latest position available (BTN or last)
    if (openers.includes("BTN")) qrVsSelect.value = "BTN";
    else if (openers.length > 0) qrVsSelect.value = openers[openers.length - 1];
  } else if (qrSpot === "vs3bet") {
    const opener = qrPositionSelect.value;
    const bettors = available3Bettors(format, opener);
    for (const pos of bettors) {
      const opt = document.createElement("option");
      opt.value = pos;
      opt.textContent = pos;
      qrVsSelect.appendChild(opt);
    }
    if (bettors.includes("BB")) qrVsSelect.value = "BB";
    else if (bettors.length > 0) qrVsSelect.value = bettors[bettors.length - 1];
  } else if (qrSpot === "pushfold") {
    const shover = qrPositionSelect.value;
    const stack = Number(qrStackSelect.value);
    const callers = availableCallers(format, stack, shover);
    for (const pos of callers) {
      const opt = document.createElement("option");
      opt.value = pos;
      opt.textContent = POSITION_LABELS[pos] || pos;
      qrVsSelect.appendChild(opt);
    }
    if (callers.length > 0) qrVsSelect.value = callers[0];
  }
}

/** Update legend based on spot. */
function qrUpdateLegend() {
  if (qrSpot === "open") {
    qrLegend.innerHTML = `
      <span class="qr-legend-item qr-legend--open"><span class="qr-legend-dot"></span>Open</span>
      <span class="qr-legend-item qr-legend--fold"><span class="qr-legend-dot"></span>Fold</span>`;
  } else if (qrSpot === "defence") {
    qrLegend.innerHTML = `
      <span class="qr-legend-item qr-legend--call"><span class="qr-legend-dot"></span>Call</span>
      <span class="qr-legend-item qr-legend--raise"><span class="qr-legend-dot"></span>3-Bet</span>
      <span class="qr-legend-item qr-legend--fold"><span class="qr-legend-dot"></span>Fold</span>`;
  } else if (qrSpot === "vs3bet") {
    qrLegend.innerHTML = `
      <span class="qr-legend-item qr-legend--call"><span class="qr-legend-dot"></span>Call</span>
      <span class="qr-legend-item qr-legend--raise"><span class="qr-legend-dot"></span>4-Bet</span>
      <span class="qr-legend-item qr-legend--fold"><span class="qr-legend-dot"></span>Fold</span>`;
  } else if (qrSpot === "pushfold") {
    qrLegend.innerHTML = `
      <span class="qr-legend-item qr-legend--open"><span class="qr-legend-dot"></span>Shove</span>
      <span class="qr-legend-item qr-legend--call"><span class="qr-legend-dot"></span>Call</span>
      <span class="qr-legend-item qr-legend--fold"><span class="qr-legend-dot"></span>Fold</span>`;
  }

  // Update source label.
  const sources = {
    open: "Référence : solver low-stakes MTT · v3",
    defence: "Référence : solver low-stakes MTT · v2",
    vs3bet: "Référence : solver low-stakes MTT · v2",
    pushfold: "Référence : Nash equilibrium push/fold · v2",
  };
  qrSourceEl.textContent = sources[qrSpot] || "";
}

/** Number of combos for a hand name. Pair: 6, suited: 4, offsuit: 12. */
function handCombos(name) {
  if (name.length === 2) return 6; // pair
  return name.endsWith("s") ? 4 : 12;
}

/** Render the grid for the current selection. */
function qrRenderGrid() {
  const format = qrFormat();
  const band = qrBandSelect.value;
  const cells = qrGrid.querySelectorAll(".qr-cell");
  let totalCombos = 0;

  if (qrSpot === "open") {
    const pos = qrPositionSelect.value;
    const range = getOpeningRange(format, band, pos);
    for (const cell of cells) {
      const hand = cell.dataset.hand;
      // Remove all state classes
      cell.classList.remove(
        "qr-cell--open",
        "qr-cell--in",
        "qr-cell--call",
        "qr-cell--raise",
        "qr-cell--mixed",
        "qr-cell--fold",
      );
      if (range && range.has(hand)) {
        cell.classList.add("qr-cell--open");
        totalCombos += handCombos(hand);
      } else {
        cell.classList.add("qr-cell--fold");
      }
    }
  } else if (qrSpot === "defence") {
    const defender = qrPositionSelect.value;
    const openerDisplay = qrVsSelect.value;
    const openerCanonical = displayToCanonical(openerDisplay);
    const ref = getDefenceRange(format, defender, openerCanonical);
    for (const cell of cells) {
      const hand = cell.dataset.hand;
      cell.classList.remove(
        "qr-cell--open",
        "qr-cell--in",
        "qr-cell--call",
        "qr-cell--raise",
        "qr-cell--mixed",
        "qr-cell--fold",
      );
      if (ref) {
        const isCall = ref.call.has(hand);
        const is3Bet = ref.threeBet.has(hand);
        if (is3Bet) {
          cell.classList.add("qr-cell--raise");
          totalCombos += handCombos(hand);
        } else if (isCall) {
          cell.classList.add("qr-cell--call");
          totalCombos += handCombos(hand);
        } else {
          cell.classList.add("qr-cell--fold");
        }
      } else {
        cell.classList.add("qr-cell--fold");
      }
    }
  } else if (qrSpot === "vs3bet") {
    const opener = qrPositionSelect.value;
    const bettorDisplay = qrVsSelect.value;
    const bettorCanonical = displayToCanonical(bettorDisplay);
    const ref = getVsThreeBetRange(format, opener, bettorCanonical);
    for (const cell of cells) {
      const hand = cell.dataset.hand;
      cell.classList.remove(
        "qr-cell--open",
        "qr-cell--in",
        "qr-cell--call",
        "qr-cell--raise",
        "qr-cell--mixed",
        "qr-cell--fold",
      );
      if (ref) {
        const isCall = ref.call.has(hand);
        const is4Bet = ref.fourBet.has(hand);
        if (is4Bet) {
          cell.classList.add("qr-cell--raise");
          totalCombos += handCombos(hand);
        } else if (isCall) {
          cell.classList.add("qr-cell--call");
          totalCombos += handCombos(hand);
        } else {
          cell.classList.add("qr-cell--fold");
        }
      } else {
        cell.classList.add("qr-cell--fold");
      }
    }
  } else if (qrSpot === "pushfold") {
    const stack = Number(qrStackSelect.value);
    const shover = qrPositionSelect.value;
    const caller = qrVsSelect.value;
    const shoveRange = getPushRange(format, stack, shover);
    const callRange = caller
      ? getCallVsShoveRange(format, stack, caller, shover)
      : null;
    for (const cell of cells) {
      const hand = cell.dataset.hand;
      cell.classList.remove(
        "qr-cell--open",
        "qr-cell--in",
        "qr-cell--call",
        "qr-cell--raise",
        "qr-cell--mixed",
        "qr-cell--fold",
      );
      const inShove = shoveRange && shoveRange.has(hand);
      const inCall = callRange && callRange.has(hand);
      if (inShove && inCall) {
        // Hand is both shoved and called — show as call (the more useful info)
        cell.classList.add("qr-cell--call");
        totalCombos += handCombos(hand);
      } else if (inShove) {
        cell.classList.add("qr-cell--open"); // green = shove
        totalCombos += handCombos(hand);
      } else {
        cell.classList.add("qr-cell--fold");
      }
    }
  }

  // Update combo count — show "Range indisponible" when no data.
  if (totalCombos === 0) {
    qrComboCount.textContent = "Range indisponible pour ce spot";
    qrGrid.classList.add("qr-grid--empty");
  } else {
    const pct = ((totalCombos / 1326) * 100).toFixed(1);
    qrComboCount.textContent = `${totalCombos} combos · ${pct}%`;
    qrGrid.classList.remove("qr-grid--empty");
  }
}

/** Full refresh: positions + vs + legend + grid. */
function qrRefresh() {
  const showBand = qrSpot === "open";
  qrBandGroup.classList.toggle("hidden", !showBand);

  const showStack = qrSpot === "pushfold";
  qrStackGroup.classList.toggle("hidden", !showStack);

  const showVs =
    qrSpot === "defence" || qrSpot === "vs3bet" || qrSpot === "pushfold";
  qrVsGroup.classList.toggle("hidden", !showVs);

  if (qrSpot === "defence") {
    qrPosLabel.textContent = "Héros";
    qrVsLabel.textContent = "Opener";
  } else if (qrSpot === "vs3bet") {
    qrPosLabel.textContent = "Opener";
    qrVsLabel.textContent = "3-Bettor";
  } else if (qrSpot === "pushfold") {
    qrPosLabel.textContent = "Shover";
    qrVsLabel.textContent = "Caller";
  } else {
    qrPosLabel.textContent = "Position";
  }

  qrPopulatePositions();
  qrUpdateLegend();
  qrRenderGrid();
}

// Event listeners
qrSpotTabs.addEventListener("click", (e) => {
  const btn = /** @type {HTMLElement} */ (e.target).closest(".qr-tab");
  if (!btn || !btn.dataset.spot) return;
  qrSpotTabs
    .querySelectorAll(".qr-tab")
    .forEach((t) => t.classList.remove("active"));
  btn.classList.add("active");
  qrSpot = btn.dataset.spot;
  qrRefresh();
});

qrBandSelect.addEventListener("change", () => qrRenderGrid());
qrStackSelect.addEventListener("change", () => {
  if (qrSpot === "pushfold") qrPopulateVs();
  qrRenderGrid();
});
qrPositionSelect.addEventListener("change", () => {
  if (qrSpot === "defence" || qrSpot === "vs3bet" || qrSpot === "pushfold")
    qrPopulateVs();
  qrRenderGrid();
});
qrVsSelect.addEventListener("change", () => qrRenderGrid());

// Build grid cells once
initQrGrid();
// Initial render
qrRefresh();

// ────────────────────────────────────────────
// Init
// ────────────────────────────────────────────
(async () => {
  await loadConfig();
  updateTaggedBadge();
  // Show onboarding if no HH directory is configured (first run).
  const hasHhDir = Object.values(hudConfig.hhDirectories).some(
    (d) => d && d.trim(),
  );
  if (!hasHhDir) {
    showOnboarding();
  }
  connect();
})();
