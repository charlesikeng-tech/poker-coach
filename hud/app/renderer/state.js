// @ts-check
/** @typedef {import('./types.js').PlayerStats} PlayerStats */
/** @typedef {import('./types.js').HandSummary} HandSummary */

/**
 * Shared mutable application state.
 * Every module imports this singleton and reads/writes its properties.
 */

/** @type {Map<string, PlayerStats[]>} table name → players */
export const tables = new Map();

/** @type {Map<string, number>} table name → last update timestamp */
export const tableLastSeen = new Map();

/** @type {string|null} */
export let activeTable = null;
/** @param {string|null} v */
export function setActiveTable(v) {
  activeTable = v;
}

/** @type {string|null} */
export let heroName = null;
/** @param {string|null} v */
export function setHeroName(v) {
  heroName = v;
}

/** Number of players at the active table — drives format-aware classification. */
export let currentMaxPlayers = 6;
/** @param {number} v */
export function setCurrentMaxPlayers(v) {
  currentMaxPlayers = v;
}

// WebSocket
/** @type {WebSocket|null} */
export let ws = null;
/** @param {WebSocket|null} v */
export function setWs(v) {
  ws = v;
}
/** @type {number|null} */
export let reconnectTimer = null;
/** @param {number|null} v */
export function setReconnectTimer(v) {
  reconnectTimer = v;
}
export let wsReconnectAttempt = 0;
/** @param {number} v */
export function setWsReconnectAttempt(v) {
  wsReconnectAttempt = v;
}
export let wsWasConnected = false;
/** @param {boolean} v */
export function setWsWasConnected(v) {
  wsWasConnected = v;
}

// Alert detection state
/** @type {Map<string, Map<string, { type: string, vpip: number|null }>>} */
export const prevPlayerState = new Map();
/** @type {number|null} */
export let prevTableScoreValue = null;
/** @param {number|null} v */
export function setPrevTableScoreValue(v) {
  prevTableScoreValue = v;
}

/** @type {{ id: number, icon: string, title: string, desc: string, colorType: string, timer: ReturnType<typeof setTimeout>|null }[]} */
export const activeAlerts = [];
export let alertIdCounter = 0;
export function nextAlertId() {
  return ++alertIdCounter;
}

/** @type {Map<string, number>} alert key → last fire timestamp */
export const alertCooldowns = new Map();
export const MAX_ALERTS = 3;
export const ALERT_DURATION = 8000;

/** @type {{ icon: string, title: string, desc: string, colorType: string, time: number }[]} */
export const alertHistory = [];
export let unreadAlertCount = 0;
/** @param {number} v */
export function setUnreadAlertCount(v) {
  unreadAlertCount = v;
}

/** @type {Map<string, Record<string, number|null>>} playerName → previous stat values for trends */
export const prevStatValues = new Map();

// Session state
/** @type {{ id: string, startedAt: string, endedAt: string|null, hands: number, tables: string[], vpip: number|null, pfr: number|null, af: number|null }|null} */
export let currentSession = null;
/** @param {typeof currentSession} v */
export function setCurrentSession(v) {
  currentSession = v;
}
/** @type {ReturnType<typeof setInterval>|null} */
export let sessionDurationTimer = null;
/** @param {typeof sessionDurationTimer} v */
export function setSessionDurationTimer(v) {
  sessionDurationTimer = v;
}
/** @type {number|null} Timestamp of last handComplete received. */
export let lastHandAt = null;
/** @param {number|null} v */
export function setLastHandAt(v) {
  lastHandAt = v;
}

// Replayer state
/** @type {HandSummary|null} */
export let lastHand = null;
/** @param {HandSummary|null} v */
export function setLastHand(v) {
  lastHand = v;
}
export let replayerStreet = 0;
/** @param {number} v */
export function setReplayerStreet(v) {
  replayerStreet = v;
}
export let replayerVisible = true;
/** @param {boolean} v */
export function setReplayerVisible(v) {
  replayerVisible = v;
}

// Dashboard state
/** @type {{ t: number, vpip: number|null, pfr: number|null }[]} */
export const dashStatsSeries = [];
/** @type {{ t: number, score: number }[]} */
export const dashScoreSeries = [];
export const DASH_MAX_POINTS = 120;
/** @type {HandSummary[]} */
export const sessionHands = [];
export const DASH_MAX_HANDS = 100;

// Auth state
/** @type {{ userId: string, displayName?: string, email?: string, plan?: string, monthlyCredits?: number, creditsUsed?: number, purchasedCreditsBalance?: number } | null} */
export let authUser = null;
/** @param {typeof authUser} v */
export function setAuthUser(v) {
  authUser = v;
}

// Player detail
/** @type {PlayerStats|null} */
export let detailPlayer = null;
/** @param {PlayerStats|null} v */
export function setDetailPlayer(v) {
  detailPlayer = v;
}

// AI auto-note
export const AI_NOTE_MIN_HANDS = 30;
/** @type {Set<string>} players currently being generated */
export const aiNoteInFlight = new Set();
/** @type {Set<string>} players already auto-noted this session */
export const aiNoteGenerated = new Set();

// Audio
/** @type {AudioContext|null} */
export let audioCtx = null;
/** @param {AudioContext|null} v */
export function setAudioCtx(v) {
  audioCtx = v;
}
