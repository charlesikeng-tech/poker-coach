// @ts-check
/** @typedef {import('./types.js').HudConfig} HudConfig */

import { ALL_STATS } from "./stats.js";

// ────────────────────────────────────────────
// HUD profiles
// ────────────────────────────────────────────
/** @type {Record<string, { name: string, desc: string, stats: string[] }>} */
export const PROFILES = {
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
    stats: ALL_STATS.map((s) => s.key),
  },
};

export const PROFILE_ORDER = [
  "essentiel",
  "standard",
  "complet",
  "tournoi",
  "custom",
];

// ────────────────────────────────────────────
// Config — active profile + custom stat selection
// ────────────────────────────────────────────
const DEFAULT_OVERLAY_STATS = ["vpip", "pfr", "3bet", "af"];
const DEFAULT_ALERT_TYPES = {
  fish: true,
  tilt: true,
  "score-up": true,
  "score-down": true,
  steal: true,
  leak: true,
};

/** @type {HudConfig} */
export const hudConfig = {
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
  taggedHands: /** @type {import('./types.js').HandSummary[]} */ ([]),
};

export async function loadConfig() {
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

export async function saveConfig() {
  try {
    // @ts-ignore
    await window.nutsiq.saveConfig(hudConfig);
  } catch (e) {
    console.warn("[config] Save failed:", e);
  }
}

/** Returns the stat keys for the active profile. */
export function getActiveStats() {
  if (hudConfig.profile === "custom") return hudConfig.customStats;
  return PROFILES[hudConfig.profile]?.stats ?? PROFILES.standard.stats;
}

/** Returns the grid column count based on stat count. */
export function getGridColumns() {
  const count = getActiveStats().length;
  if (count <= 4) return 2;
  if (count <= 6) return 3;
  return 4;
}
