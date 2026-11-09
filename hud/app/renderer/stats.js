// @ts-check

/** @typedef {import('./types.js').PlayerStats} PlayerStats */
/** @typedef {import('./types.js').PlayerStatCounts} PlayerStatCounts */
/** @typedef {import('./types.js').StatDef} StatDef */

// ────────────────────────────────────────────
// Color helpers
// ────────────────────────────────────────────
/** @param {number|null} v @returns {string} */
export function vpipColor(v) {
  if (v == null) return "";
  if (v > 40) return "hot";
  if (v > 30) return "warm";
  if (v < 15) return "cold";
  return "";
}

/** @param {number|null} v @returns {string} */
export function pfrColor(v) {
  if (v == null) return "";
  if (v > 25) return "warm";
  if (v < 10) return "cool";
  return "";
}

/** @param {number|null} v @returns {string} */
export function threeBetColor(v) {
  if (v == null) return "";
  if (v > 12) return "warm";
  if (v < 4) return "cool";
  return "";
}

/** @param {number|null} v @returns {string} */
export function stealColor(v) {
  if (v == null) return "";
  if (v > 40) return "warm";
  if (v < 20) return "cool";
  return "";
}

/** @param {number|null} v @returns {string} */
export function afColor(v) {
  if (v == null) return "";
  if (v > 3) return "warm";
  if (v < 1) return "cool";
  return "";
}

// ────────────────────────────────────────────
// Stats catalog — single source of truth
// ────────────────────────────────────────────
/** @type {StatDef[]} */
export const ALL_STATS = [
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
export const STAT_SAMPLES = {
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
export function getSampleText(key, counts) {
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
// Player classification (format-aware)
// ────────────────────────────────────────────
export const MIN_HANDS_FOR_TYPE = 15;

/** @typedef {{ whale: number[], fish: number[], nit: number[], rock: number[], tag: number[], lag: number[], maniac: number[] }} ClassifyThresholds */
/** @type {ClassifyThresholds} */
const THRESHOLDS_6MAX = {
  whale: [50, 15],
  fish: [40, 12],
  nit: [15, 12],
  rock: [22, 18],
  tag: [15, 25, 8],
  lag: [25, 50, 10],
  maniac: [40, 25],
};
/** @type {ClassifyThresholds} */
const THRESHOLDS_FR = {
  whale: [40, 12],
  fish: [30, 10],
  nit: [10, 8],
  rock: [16, 13],
  tag: [10, 20, 6],
  lag: [20, 40, 8],
  maniac: [35, 20],
};
/** @type {ClassifyThresholds} */
const THRESHOLDS_SPIN = {
  whale: [65, 20],
  fish: [55, 18],
  nit: [25, 20],
  rock: [30, 25],
  tag: [25, 38, 8],
  lag: [35, 60, 18],
  maniac: [55, 40],
};

/** @param {PlayerStats} p @param {number} [maxPlayers] @returns {string} */
export function classifyPlayer(p, maxPlayers) {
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

/** @param {string} type */
export function typeLabel(type) {
  const labels = {
    unknown: "?",
    nit: "🧊 Nit",
    tag: "🎯 TAG",
    lag: "🔥 LAG",
    callingStation: "🐟 Fish",
    maniac: "💀 Maniac",
    shark: "🦈 Shark",
    fish: "🐟 Fish",
    whale: "🐳 Whale",
    rock: "🪨 Rock",
  };
  return labels[type] || type;
}

/** @param {string} confidence @returns {string} */
export function confidenceLabel(confidence) {
  const labels = { none: "⚠ Peu fiable", low: "⚠ ~", medium: "~" };
  return labels[confidence] || "";
}
