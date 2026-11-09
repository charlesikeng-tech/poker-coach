// @ts-check

/**
 * Reference ranges for the Quick Ranges widget — transposed from the .NET backend
 * (ReferenceOpeningRanges.cs, ReferenceDefenceRanges.cs, ReferenceVsThreeBetRanges.cs).
 * Low-stakes only (the HUD targets low-stakes MTTs).
 */

// ────────────────────────────────────────────
// Hand matrix constants
// ────────────────────────────────────────────

const RANKS = ["A", "K", "Q", "J", "T", "9", "8", "7", "6", "5", "4", "3", "2"];

/** 13×13 hand names: row = first rank, col = second rank.  Above diagonal = suited, below = offsuit, diagonal = pair. */
const HAND_NAMES = (() => {
  /** @type {string[][]} */
  const grid = [];
  for (let r = 0; r < 13; r++) {
    grid[r] = [];
    for (let c = 0; c < 13; c++) {
      if (r === c) grid[r][c] = RANKS[r] + RANKS[c];
      else if (r < c) grid[r][c] = RANKS[r] + RANKS[c] + "s";
      else grid[r][c] = RANKS[c] + RANKS[r] + "o";
    }
  }
  return grid;
})();

/** Flat list of all 169 hand names. */
const ALL_HANDS = HAND_NAMES.flat();

// ────────────────────────────────────────────
// Notation parser — mirrors RangeNotation.Parse in C#
// ────────────────────────────────────────────

const RANK_ORDER = "AKQJT98765432";

/** @param {string} r @returns {number} */
function rankIndex(r) {
  const i = RANK_ORDER.indexOf(r.toUpperCase());
  if (i === -1) throw new Error(`Unknown rank: ${r}`);
  return i;
}

/**
 * Parse a poker range notation string (e.g. "22+, A2s+, KTo+, AJs-A9s, 87s")
 * into a Set of hand names (e.g. Set{"AA", "KK", …, "A2s", …}).
 * @param {string} notation
 * @returns {Set<string>}
 */
function parseRangeNotation(notation) {
  /** @type {Set<string>} */
  const result = new Set();
  if (!notation || !notation.trim()) return result;

  const tokens = notation
    .split(",")
    .map((t) => t.trim())
    .filter(Boolean);

  for (const token of tokens) {
    // Pair+ : "88+" → 88, 99, TT, JJ, QQ, KK, AA
    let m = token.match(/^([AKQJT2-9])\1\+$/);
    if (m) {
      const lo = rankIndex(m[1]);
      for (let i = lo; i >= 0; i--) result.add(RANKS[i] + RANKS[i]);
      continue;
    }
    // Pair range: "22-88"
    m = token.match(/^([AKQJT2-9])\1-([AKQJT2-9])\2$/);
    if (m) {
      const a = rankIndex(m[1]);
      const b = rankIndex(m[2]);
      const lo = Math.min(a, b);
      const hi = Math.max(a, b);
      for (let i = lo; i <= hi; i++) result.add(RANKS[i] + RANKS[i]);
      continue;
    }
    // Single pair: "TT"
    m = token.match(/^([AKQJT2-9])\1$/);
    if (m) {
      result.add(RANKS[rankIndex(m[1])] + RANKS[rankIndex(m[1])]);
      continue;
    }
    // Suited/offsuit with +: "A2s+", "KTo+"
    m = token.match(/^([AKQJT2-9])([AKQJT2-9])([so])\+$/);
    if (m) {
      const hi = rankIndex(m[1]);
      const lo = rankIndex(m[2]);
      const suffix = m[3];
      // from lo up to hi-1 (hi is the fixed high card)
      for (let i = hi + 1; i <= lo; i++) {
        const name =
          suffix === "s"
            ? RANKS[hi] + RANKS[i] + "s"
            : RANKS[hi] + RANKS[i] + "o";
        result.add(name);
      }
      continue;
    }
    // Suited/offsuit range: "A5s-A2s", "KJo-K9o"
    m = token.match(
      /^([AKQJT2-9])([AKQJT2-9])([so])-([AKQJT2-9])([AKQJT2-9])([so])$/,
    );
    if (m) {
      const suffix = m[3];
      const hi = rankIndex(m[1]); // fixed high card
      const a = rankIndex(m[2]);
      const b = rankIndex(m[5]);
      const lo = Math.max(a, b);
      const top = Math.min(a, b);
      for (let i = top; i <= lo; i++) {
        result.add(RANKS[hi] + RANKS[i] + suffix);
      }
      continue;
    }
    // Single hand: "AKs", "AKo", "87s"
    m = token.match(/^([AKQJT2-9])([AKQJT2-9])([so])$/);
    if (m) {
      const a = rankIndex(m[1]);
      const b = rankIndex(m[2]);
      const hi = Math.min(a, b);
      const lo = Math.max(a, b);
      result.add(RANKS[hi] + RANKS[lo] + m[3]);
      continue;
    }
  }
  return result;
}

// ────────────────────────────────────────────
// Table formats & positions
// ────────────────────────────────────────────

/** @param {number|null} maxPlayers @returns {string} */
function detectFormat(maxPlayers) {
  if (maxPlayers == null) return "sixMax";
  if (maxPlayers <= 2) return "headsUp";
  if (maxPlayers <= 4) return "superShortHanded";
  if (maxPlayers <= 6) return "sixMax";
  return "fullRing";
}

/** Opening positions by format (first to act first, BB never opens). */
const OPEN_POSITIONS = {
  headsUp: ["SB"],
  superShortHanded: ["BTN", "SB"],
  sixMax: ["UTG", "HJ", "CO", "BTN", "SB"],
  fullRing: ["UTG", "UTG+1", "UTG+2", "LJ", "HJ", "CO", "BTN", "SB"],
};

/** Labels for the dropdown. */
const POSITION_LABELS = {
  UTG: "UTG",
  "UTG+1": "UTG+1",
  "UTG+2": "UTG+2",
  LJ: "Lojack",
  HJ: "Hijack",
  CO: "Cutoff",
  BTN: "Button",
  SB: "Small Blind",
  BB: "Big Blind",
};

// ────────────────────────────────────────────
// Opening ranges — Low stakes, all bands (Deep/Mid/Short)
// ────────────────────────────────────────────

/**
 * Key: `${band}:${position}` where band is "deep"|"mid"|"short"
 * and position is the full-ring canonical name.
 * 6-max UTG maps to Lojack.
 */
const OPENING_RANGES = {
  // Deep (40+ BB)
  "deep:UTG": "66+, A3s+, K8s+, K6s, Q9s+, J9s+, T9s",
  "deep:UTG+1": "66+, A3s+, K8s+, K6s, Q9s+, J9s+, T9s, AQo+",
  "deep:UTG+2": "66+, A3s+, K8s+, K6s, Q9s+, J9s+, T9s, AJo+, KQo",
  "deep:LJ": "66+, A3s+, K8s+, K6s, Q9s+, J9s+, T9s, ATo+, KJo+",
  "deep:HJ":
    "44+, A2s+, K5s+, Q8s+, J8s+, T8s+, 98s, 87s, 76s, 54s, ATo+, KTo+, QJo",
  "deep:CO":
    "22+, A2s+, K3s+, Q5s+, J7s+, T7s+, 97s+, 86s+, 76s, 65s, 54s, A8o+, KTo+, QTo+, JTo",
  "deep:BTN":
    "22+, A2s+, K2s+, Q3s+, J4s+, T5s+, 96s+, 85s+, 75s+, 64s+, 53s+, A4o+, K8o+, Q9o+, J9o+, T8o+, 98o",
  "deep:SB":
    "22+, A2s+, K2s+, Q2s+, J5s+, T6s+, 96s+, 85s+, 75s+, 64s+, 53s+, A4o+, K8o+, Q9o+, J9o+, T8o+, 98o",
  // Mid (25-40 BB)
  "mid:UTG": "66+, A2s+, K7s+, Q9s+, J9s+, T9s, AKo",
  "mid:UTG+1": "66+, A2s+, K7s+, Q9s+, J9s+, T9s, AJo+",
  "mid:UTG+2": "66+, A2s+, K7s+, Q9s+, J9s+, T9s, ATo+, KQo",
  "mid:LJ": "66+, A2s+, K7s+, Q9s+, J9s+, T9s, ATo+, KJo+, QJo",
  "mid:HJ": "55+, A2s+, K5s+, Q8s+, J8s+, T8s+, 98s, A9o+, KTo+, QTo+, JTo",
  "mid:CO":
    "44+, A2s+, K4s+, Q6s+, J7s+, T7s+, 97s+, 87s, 76s, A8o+, K9o+, QTo+, JTo",
  "mid:BTN":
    "33+, A2s+, K2s+, Q4s+, J5s+, T6s+, 96s+, 86s+, 75s+, 65s, 54s, A4o+, K8o+, Q9o+, J9o+, T8o+, 98o",
  "mid:SB":
    "22+, A2s+, K2s+, Q2s+, J3s+, T5s+, 95s+, 85s+, 74s+, 64s+, 54s, A3o+, K7o+, Q8o+, J8o+, T8o+, 98o",
  // Short (15-25 BB)
  "short:UTG": "55+, A9s+, A5s, KTs+, QJs, AJo+, KQo",
  "short:UTG+1": "55+, A9s+, A5s, KTs+, QTs+, JTs, ATo+, KQo",
  "short:UTG+2": "44+, A8s+, A5s-A4s, K9s+, QTs+, JTs, ATo+, KJo+",
  "short:LJ": "33+, A7s+, A5s-A2s, K9s+, Q9s+, J9s+, T9s, A9o+, KJo+, QJo",
  "short:HJ": "22+, A2s+, K8s+, Q9s+, J9s+, T9s, 98s, A8o+, KTo+, QJo",
  "short:CO":
    "22+, A2s+, K6s+, Q8s+, J8s+, T8s+, 98s, 87s, A5o+, K9o+, QTo+, JTo",
  "short:BTN":
    "22+, A2s+, K2s+, Q5s+, J7s+, T7s+, 97s+, 86s+, 76s, 65s, A2o+, K8o+, Q9o+, J9o+, T9o",
  "short:SB":
    "22+, A2s+, K5s+, Q7s+, J8s+, T8s+, 98s, 87s, A2o+, K9o+, QTo+, JTo",
};

/** HU and Super Short-Handed opening ranges (stakes-independent). */
const SMALL_TABLE_OPENING = {
  "deep:HU:SB":
    "22+, A2s+, K2s+, Q2s+, J2s+, T3s+, 95s+, 84s+, 74s+, 63s+, 53s+, 43s, A2o+, K2o+, Q4o+, J6o+, T7o+, 97o+, 86o+, 76o",
  "mid:HU:SB":
    "22+, A2s+, K2s+, Q2s+, J3s+, T5s+, 95s+, 85s+, 74s+, 64s+, 53s+, 43s, A2o+, K3o+, Q6o+, J7o+, T8o+, 97o+, 87o",
  "short:HU:SB":
    "22+, A2s+, K2s+, Q3s+, J5s+, T6s+, 96s+, 85s+, 75s+, 64s+, 54s, A2o+, K5o+, Q8o+, J8o+, T8o+, 98o",
  "deep:SSH:BTN":
    "22+, A2s+, K2s+, Q3s+, J5s+, T6s+, 96s+, 86s+, 75s+, 65s, 54s, A2o+, K5o+, Q8o+, J8o+, T8o+, 98o",
  "mid:SSH:BTN":
    "22+, A2s+, K2s+, Q4s+, J6s+, T7s+, 96s+, 86s+, 76s, 65s, A2o+, K7o+, Q9o+, J9o+, T9o",
  "short:SSH:BTN":
    "22+, A2s+, K3s+, Q6s+, J7s+, T7s+, 97s+, 86s+, 76s, A3o+, K8o+, Q9o+, J9o+, T9o",
  "deep:SSH:SB":
    "22+, A2s+, K2s+, Q5s+, J7s+, T7s+, 97s+, 86s+, 76s, 65s, 54s, A3o+, K7o+, Q9o+, J9o+, T8o+, 98o",
  "mid:SSH:SB":
    "22+, A2s+, K4s+, Q7s+, J8s+, T8s+, 97s+, 87s, 76s, A5o+, K8o+, QTo+, JTo",
  "short:SSH:SB":
    "22+, A2s+, K6s+, Q8s+, J8s+, T8s+, 98s, 87s, A7o+, K9o+, QTo+, JTo",
};

// ────────────────────────────────────────────
// Defence ranges — facing an open (25 BB+, all formats)
// ────────────────────────────────────────────

/**
 * Key: `${defender}:${opener}` using grouped positions:
 * - early = UTG/UTG+1/UTG+2
 * - middle = LJ/HJ
 * - co = CO, btn = BTN, sb = SB, bb = BB
 * Value: { call, threeBet } notation strings.
 */
const DEFENCE_RANGES = {
  "bb:early": {
    call: "22-JJ, A2s-A3s, A6s-AQs, K9s+, Q9s+, J9s+, T8s+, 97s+, 86s+, 76s, 65s, 54s, ATo-AQo, KJo+, QJo",
    threeBet: "QQ+, AKs, AKo, A5s-A4s",
  },
  "bb:middle": {
    call: "22-TT, A2s-A3s, A6s-AJs, K7s+, Q8s+, J8s+, T7s+, 96s+, 86s+, 75s+, 64s+, 54s, A9o-AQo, KTo+, QTo+, JTo",
    threeBet: "JJ+, AQs+, AKo, A5s-A4s",
  },
  "bb:co": {
    call: "22-99, A2s, A6s-ATs, K2s-KJs, Q5s-QJs, J6s-JTs, T6s-T9s, 96s-98s, 85s-87s, 74s-76s, 64s-65s, 53s-54s, 43s, A2o-AJo, K8o-KQo, Q9o-QJo, J9o-JTo, T9o, 98o",
    threeBet: "TT+, AJs+, KQs, AQo+, A5s-A3s",
  },
  "bb:btn": {
    call: "22-88, A2s, A6s-A9s, K2s-KTs, Q2s-QJs, J4s-JTs, T5s-T9s, 95s-98s, 84s-87s, 74s-76s, 63s-65s, 53s-54s, 43s, A2o-ATo, K5o-KJo, Q7o-QJo, J8o-JTo, T8o-T9o, 97o-98o, 87o",
    threeBet: "99+, ATs+, KJs+, AJo+, KQo, A5s-A3s",
  },
  "bb:sb": {
    call: "22-77, A6s-A8s, K2s-K9s, Q2s-QTs, J3s-JTs, T5s-T9s, 95s-98s, 84s-87s, 73s-76s, 63s-65s, 52s-54s, 42s-43s, 32s, A2o-A9o, K5o-KTo, Q7o-QJo, J7o-JTo, T7o-T9o, 97o-98o, 86o-87o, 76o",
    threeBet: "88+, A9s+, KTs+, QJs, ATo+, KJo+, A5s-A2s",
  },

  "sb:early": { call: "99-JJ, AJs-AQs, KQs", threeBet: "QQ+, AKs, AKo, A5s" },
  "sb:middle": {
    call: "88-TT, ATs-AJs, KJs, QJs, JTs",
    threeBet: "JJ+, AQs+, AKo, KQs, A5s-A4s",
  },
  "sb:co": {
    call: "66-99, A8s-A9s, KTs, QTs, JTs, T9s, 98s",
    threeBet: "TT+, ATs+, KJs+, QJs, AJo+, KQo, A5s-A3s",
  },
  "sb:btn": {
    call: "22-77, A6s-A7s, K8s, Q9s, J9s, T9s, 98s, 87s",
    threeBet: "88+, A8s+, K9s+, QTs+, JTs, ATo+, KJo+, A5s-A2s",
  },

  "btn:early": {
    call: "22-JJ, ATs-AQs, KTs+, QTs+, JTs, T9s, 98s, 87s, AQo",
    threeBet: "QQ+, AKs, AKo, A5s",
  },
  "btn:middle": {
    call: "22-TT, A9s-AJs, KTs+, QTs+, J9s+, T9s, 98s, 87s, 76s, AJo-AQo, KQo",
    threeBet: "JJ+, AQs+, AKo, A5s-A4s",
  },
  "btn:co": {
    call: "22-99, A7s-ATs, KTs-KJs, QTs+, J9s+, T8s+, 98s, 87s, 76s, 65s, ATo-AJo, KJo+",
    threeBet: "TT+, AJs+, KQs, AQo+, A5s-A3s",
  },

  "co:early": {
    call: "77-JJ, AJs-AQs, KQs, QJs, JTs",
    threeBet: "QQ+, AKs, AKo",
  },
  "co:middle": {
    call: "55-TT, ATs-AJs, KJs+, QJs, JTs, T9s, AQo",
    threeBet: "JJ+, AQs+, AKo, A5s",
  },

  "middle:early": { call: "88-JJ, AJs-AQs, KQs", threeBet: "QQ+, AKs, AKo" },
  "middle:middle": {
    call: "77-JJ, AJs-AQs, KQs, QJs, JTs",
    threeBet: "QQ+, AKs, AKo, A5s",
  },
};

// ────────────────────────────────────────────
// Vs 3-Bet ranges — opener facing a 3-bet (25 BB+)
// ────────────────────────────────────────────

/**
 * Key: `${opener}:${threeBettor}` using grouped positions.
 * Value: { call, fourBet } notation strings.
 */
const VS_THREE_BET_RANGES = {
  "early:middle": { call: "QQ-JJ, AKo", fourBet: "AA, KK, AKs" },
  "early:co": { call: "QQ-JJ, AKo", fourBet: "AA, KK, AKs" },
  "early:btn": { call: "QQ-JJ, AKo, AQs", fourBet: "AA, KK, AKs" },
  "early:sb": { call: "QQ-JJ, AKo, AQs", fourBet: "AA, KK, AKs" },
  "early:bb": { call: "QQ-JJ, AKo, AQs", fourBet: "AA, KK, AKs" },

  "middle:co": { call: "JJ-TT, AQs, AQo", fourBet: "AA, KK, QQ, AKs, AKo" },
  "middle:btn": {
    call: "JJ-TT, AQs, AJs, KQs, AQo",
    fourBet: "AA, KK, QQ, AKs, AKo, A5s",
  },
  "middle:sb": { call: "JJ-TT, AQs, AQo", fourBet: "AA, KK, QQ, AKs, AKo" },
  "middle:bb": {
    call: "JJ-TT, AQs, AJs, KQs, AQo",
    fourBet: "AA, KK, QQ, AKs, AKo, A5s",
  },

  "co:btn": {
    call: "TT-99, AJs, ATs, KQs, KJs, QJs, JTs, AQo",
    fourBet: "AA, KK, QQ, JJ, AKs, AQs, AKo, A5s-A4s",
  },
  "co:sb": {
    call: "JJ-TT, AQs, AJs, KQs, AQo",
    fourBet: "AA, KK, QQ, AKs, AKo, A5s",
  },
  "co:bb": {
    call: "TT-99, AJs, ATs, KQs, KJs, QJs, JTs, AQo",
    fourBet: "AA, KK, QQ, JJ, AKs, AQs, AKo, A5s-A4s",
  },

  "btn:sb": {
    call: "TT-88, AJs-A9s, KQs-KTs, QJs-QTs, JTs, T9s, 98s, AJo-ATo, KQo",
    fourBet: "AA, KK, QQ, JJ, AKs, AQs, AKo, A5s-A2s",
  },
  "btn:bb": {
    call: "TT-88, AJs-A9s, KQs-KTs, QJs-QTs, JTs, T9s, 98s, 87s, AJo-ATo, KQo",
    fourBet: "AA, KK, QQ, JJ, AKs, AQs, AKo, A5s-A2s",
  },

  "sb:bb": {
    call: "TT-88, AJs-A9s, KQs-KTs, QJs, JTs, T9s, AJo-ATo, KQo",
    fourBet: "AA, KK, QQ, JJ, AKs, AQs, AKo, A5s-A3s",
  },
};

// ────────────────────────────────────────────
// Position mapping — maps any position to the grouped key used in defence/vs3bet
// ────────────────────────────────────────────

/** Map a canonical position to the grouped key used in defence / vs-3-bet data. */
function positionGroup(pos) {
  switch (pos) {
    case "UTG":
    case "UTG+1":
    case "UTG+2":
      return "early";
    case "LJ":
    case "HJ":
      return "middle";
    case "CO":
      return "co";
    case "BTN":
      return "btn";
    case "SB":
      return "sb";
    case "BB":
      return "bb";
    default:
      return null;
  }
}

/** Map a 6-max position to its full-ring equivalent (UTG 6-max = LJ FR). */
function fullRingEquivalent(pos, format) {
  if (format === "sixMax" && pos === "UTG") return "LJ";
  return pos;
}

// ────────────────────────────────────────────
// Lookup helpers
// ────────────────────────────────────────────

/**
 * Get opening range for a position and band.
 * @param {string} format - "headsUp"|"superShortHanded"|"sixMax"|"fullRing"
 * @param {string} band - "deep"|"mid"|"short"
 * @param {string} position - e.g. "UTG", "CO", "BTN", "SB"
 * @returns {Set<string>|null}
 */
function getOpeningRange(format, band, position) {
  // Small tables have their own ranges
  if (format === "headsUp") {
    const key = `${band}:HU:${position}`;
    return SMALL_TABLE_OPENING[key]
      ? parseRangeNotation(SMALL_TABLE_OPENING[key])
      : null;
  }
  if (format === "superShortHanded") {
    const key = `${band}:SSH:${position}`;
    return SMALL_TABLE_OPENING[key]
      ? parseRangeNotation(SMALL_TABLE_OPENING[key])
      : null;
  }
  // 6-max and full ring: map to FR equivalent
  const frPos = fullRingEquivalent(position, format);
  // 6-max UTG maps to LJ in the data
  const key = `${band}:${frPos}`;
  return OPENING_RANGES[key] ? parseRangeNotation(OPENING_RANGES[key]) : null;
}

/**
 * Get defence range for a defender facing an opener.
 * @param {string} format
 * @param {string} defender - position of the hero
 * @param {string} opener - position of the opener
 * @returns {{ call: Set<string>, threeBet: Set<string> }|null}
 */
function getDefenceRange(format, defender, opener) {
  const dFr = fullRingEquivalent(defender, format);
  const oFr = fullRingEquivalent(opener, format);
  const dGroup = defenderGroup(dFr);
  const oGroup = openerGroupForDefence(oFr);
  if (!dGroup || !oGroup) return null;
  const key = `${dGroup}:${oGroup}`;
  const data = DEFENCE_RANGES[key];
  if (!data) return null;
  return {
    call: parseRangeNotation(data.call),
    threeBet: parseRangeNotation(data.threeBet),
  };
}

/** Map position to defender group key. */
function defenderGroup(pos) {
  switch (pos) {
    case "BB":
      return "bb";
    case "SB":
      return "sb";
    case "BTN":
      return "btn";
    case "CO":
      return "co";
    case "HJ":
    case "LJ":
      return "middle";
    default:
      return null;
  }
}

/** Map position to opener group key (for defence). */
function openerGroupForDefence(pos) {
  switch (pos) {
    case "UTG":
    case "UTG+1":
    case "UTG+2":
      return "early";
    case "LJ":
    case "HJ":
      return "middle";
    case "CO":
      return "co";
    case "BTN":
      return "btn";
    case "SB":
      return "sb";
    default:
      return null;
  }
}

/**
 * Get vs-3-bet range for an opener facing a 3-bettor.
 * @param {string} format
 * @param {string} opener - position of the hero (opener)
 * @param {string} threeBettor - position of the 3-bettor
 * @returns {{ call: Set<string>, fourBet: Set<string> }|null}
 */
function getVsThreeBetRange(format, opener, threeBettor) {
  const oFr = fullRingEquivalent(opener, format);
  const tFr = fullRingEquivalent(threeBettor, format);
  const oGroup = positionGroup(oFr);
  const tGroup = threeBettorGroup(tFr);
  if (!oGroup || !tGroup) return null;
  const key = `${oGroup}:${tGroup}`;
  const data = VS_THREE_BET_RANGES[key];
  if (!data) return null;
  return {
    call: parseRangeNotation(data.call),
    fourBet: parseRangeNotation(data.fourBet),
  };
}

/** Map position to 3-bettor group key. */
function threeBettorGroup(pos) {
  switch (pos) {
    case "LJ":
    case "HJ":
      return "middle";
    case "CO":
      return "co";
    case "BTN":
      return "btn";
    case "SB":
      return "sb";
    case "BB":
      return "bb";
    default:
      return null;
  }
}

// ────────────────────────────────────────────
// Defence & Vs-3-bet — available positions per spot
// ────────────────────────────────────────────

/** Defender positions that have references (BB has the most, then SB, BTN, CO, middle). */
const DEFENDER_POSITIONS = {
  fullRing: ["BB", "SB", "BTN", "CO", "HJ"],
  sixMax: ["BB", "SB", "BTN", "CO", "HJ"],
  superShortHanded: ["BB", "SB"],
  headsUp: ["BB"],
};

/** Given a defender, which openers have references? */
function availableOpeners(format, defender) {
  const dFr = fullRingEquivalent(defender, format);
  const dGroup = defenderGroup(dFr);
  if (!dGroup) return [];
  const allOpeners = [];
  for (const key of Object.keys(DEFENCE_RANGES)) {
    const [d, o] = key.split(":");
    if (d === dGroup) allOpeners.push(o);
  }
  // Map groups back to display positions
  return [...new Set(allOpeners)].map(groupToDisplayPosition).filter(Boolean);
}

/** Opener positions that have vs-3-bet references. */
function availableVs3BetOpeners(format) {
  const positions = OPEN_POSITIONS[format] || [];
  // All opening positions can face a 3-bet (if they have data)
  return positions.filter((p) => {
    const frP = fullRingEquivalent(p, format);
    return positionGroup(frP) != null;
  });
}

/** Given an opener, which 3-bettors have references? */
function available3Bettors(format, opener) {
  const oFr = fullRingEquivalent(opener, format);
  const oGroup = positionGroup(oFr);
  if (!oGroup) return [];
  const results = [];
  for (const key of Object.keys(VS_THREE_BET_RANGES)) {
    const [o, t] = key.split(":");
    if (o === oGroup) results.push(t);
  }
  return [...new Set(results)].map(groupToDisplayPosition).filter(Boolean);
}

/** Map a group key back to a display position label. */
function groupToDisplayPosition(group) {
  switch (group) {
    case "early":
      return "EP";
    case "middle":
      return "MP";
    case "co":
      return "CO";
    case "btn":
      return "BTN";
    case "sb":
      return "SB";
    case "bb":
      return "BB";
    default:
      return null;
  }
}

/** Map a display position back to a canonical position for lookups. */
function displayToCanonical(display) {
  switch (display) {
    case "EP":
      return "UTG";
    case "MP":
      return "HJ";
    case "CO":
      return "CO";
    case "BTN":
      return "BTN";
    case "SB":
      return "SB";
    case "BB":
      return "BB";
    default:
      return display; // already canonical
  }
}
// ────────────────────────────────────────────
// Push/Fold Nash equilibrium — 3–15 BB, all formats
// Generated from PushFoldNash.Solve() (250 iterations fictitious play)
// ────────────────────────────────────────────

/**
 * Shove ranges: key = "format:stack:position".
 * Value: comma-separated hand names (parsed by parseRangeNotation).
 */
const PUSH_RANGES = {
  "headsUp:3:SB":
    "22, 33, 44, 53s, 54s, 55, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:4:SB":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:5:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:6:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:7:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 94s, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:8:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 94s, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:9:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:10:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:11:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J3s, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:12:SB":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J3s, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:13:SB":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:14:SB":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:15:SB":
    "22, 33, 44, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:3:BTN":
    "22, 33, 44, 55, 65s, 66, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:3:SB":
    "22, 33, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:4:BTN":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:4:SB":
    "22, 33, 44, 53s, 54s, 55, 64s, 65o, 65s, 66, 74s, 75o, 75s, 76o, 76s, 77, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:5:BTN":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:5:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:6:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:6:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:7:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:7:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:8:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:8:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 94s, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:9:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:9:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 94s, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:10:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:10:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:11:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:11:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:12:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:12:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J3s, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:13:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:13:SB":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J3s, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:14:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K6s, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "superShortHanded:14:SB":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:15:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K6s, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "superShortHanded:15:SB":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:UTG":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:HJ":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:CO":
    "22, 33, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:BTN":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:SB":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:UTG":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:HJ":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:CO":
    "22, 33, 44, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:BTN":
    "22, 33, 44, 55, 66, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:5:UTG":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:5:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:5:CO":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:5:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:5:SB":
    "22, 33, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75o, 75s, 76o, 76s, 77, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:6:UTG":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:6:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:6:CO":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "sixMax:6:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:6:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:7:UTG":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "sixMax:7:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:7:CO":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "sixMax:7:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8s, T9o, T9s, TT",
  "sixMax:7:SB":
    "22, 33, 43s, 44, 52s, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:8:UTG":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "sixMax:8:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:8:CO":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "sixMax:8:BTN":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q4s, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:8:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:9:UTG":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5o, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "sixMax:9:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "sixMax:9:CO":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "sixMax:9:BTN":
    "22, 33, 44, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:9:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:10:UTG":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "sixMax:10:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "sixMax:10:CO":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K6s, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:10:BTN":
    "22, 33, 44, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:10:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 93s, 94s, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:11:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "sixMax:11:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "sixMax:11:CO":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:11:BTN":
    "22, 33, 44, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:11:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 94s, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:12:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "sixMax:12:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "sixMax:12:CO":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:12:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:12:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:13:UTG":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "sixMax:13:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "sixMax:13:CO":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:13:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:13:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:14:UTG":
    "33, 44, 55, 66, 77, 88, 99, A5s, A7s, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "sixMax:14:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A3s, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "sixMax:14:CO":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:14:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:14:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J3s, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:15:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJs, QQ, QTs, T9s, TT",
  "sixMax:15:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A3s, A4s, A5s, A6s, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "sixMax:15:CO":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5o, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:15:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:15:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J3s, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:UTG":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:UTG+1":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:UTG+2":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:LJ":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:HJ":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:CO":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BTN":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:SB":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:UTG":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:UTG+1":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:UTG+2":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:LJ":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:HJ":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:CO":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BTN":
    "22, 33, 44, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:SB":
    "22, 33, 43s, 44, 53s, 54o, 54s, 55, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:UTG":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:UTG+1":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:UTG+2":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:LJ":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:HJ":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:CO":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:6:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:LJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:6:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:6:CO":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:6:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:6:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:7:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, T9s, TT",
  "fullRing:7:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:7:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:7:LJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:7:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:7:CO":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:7:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:7:SB":
    "22, 33, 43s, 44, 52s, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 83s, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:8:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:8:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, T9s, TT",
  "fullRing:8:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJs, QQ, QTs, T9s, TT",
  "fullRing:8:LJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "fullRing:8:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:8:CO":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "fullRing:8:BTN":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J6s, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8s, T9o, T9s, TT",
  "fullRing:8:SB":
    "22, 33, 43s, 44, 52s, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:9:UTG":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:9:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:9:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJs, QQ, QTs, T9s, TT",
  "fullRing:9:LJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:9:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:9:CO":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "fullRing:9:BTN":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8s, T9o, T9s, TT",
  "fullRing:9:SB":
    "22, 33, 43s, 44, 52s, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:10:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:10:UTG+1":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:10:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJs, QQ, QTs, T9s, TT",
  "fullRing:10:LJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "fullRing:10:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:10:CO":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "fullRing:10:BTN":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q4s, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8s, T9o, T9s, TT",
  "fullRing:10:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:11:UTG":
    "44, 55, 66, 77, 88, 99, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:11:UTG+1":
    "33, 44, 55, 66, 77, 88, 99, A5s, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:11:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, T9s, TT",
  "fullRing:11:LJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "fullRing:11:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "fullRing:11:CO":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "fullRing:11:BTN":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8s, T9o, T9s, TT",
  "fullRing:11:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:12:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:12:UTG+1":
    "44, 55, 66, 77, 88, 99, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:12:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJs, QQ, QTs, T9s, TT",
  "fullRing:12:LJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "fullRing:12:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "fullRing:12:CO":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K6s, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "fullRing:12:BTN":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:12:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:13:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:13:UTG+1":
    "44, 55, 66, 77, 88, 99, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:13:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A5s, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJs, QQ, QTs, T9s, TT",
  "fullRing:13:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:13:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5o, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "fullRing:13:CO":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K6s, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:13:BTN":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:13:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 94s, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:14:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KJs, KK, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:14:UTG+1":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:14:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, T9s, TT",
  "fullRing:14:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:14:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "fullRing:14:CO":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:14:BTN":
    "22, 33, 44, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:14:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:15:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KJs, KK, KQs, KTs, QJs, QQ, TT",
  "fullRing:15:UTG+1":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:15:UTG+2":
    "44, 55, 66, 77, 88, 99, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:15:LJ":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:15:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "fullRing:15:CO":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:15:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:15:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
};

/**
 * Call ranges vs a shove: key = "format:stack:caller:vs:shover".
 * Value: comma-separated hand names.
 */
const PUSH_CALL_RANGES = {
  "headsUp:3:BB:vs:SB":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:4:BB:vs:SB":
    "22, 33, 43s, 44, 52s, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:5:BB:vs:SB":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:6:BB:vs:SB":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:7:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "headsUp:8:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "headsUp:9:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9o, T9s, TT",
  "headsUp:10:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "headsUp:11:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "headsUp:12:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "headsUp:13:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "headsUp:14:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "headsUp:15:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "superShortHanded:3:SB:vs:BTN":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:3:BB:vs:BTN":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:3:BB:vs:SB":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:4:SB:vs:BTN":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:4:BB:vs:BTN":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:4:BB:vs:SB":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:5:SB:vs:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:5:BB:vs:BTN":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:5:BB:vs:SB":
    "22, 33, 44, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:6:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "superShortHanded:6:BB:vs:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:6:BB:vs:SB":
    "22, 33, 44, 55, 66, 75s, 76s, 77, 85s, 86s, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:7:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "superShortHanded:7:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "superShortHanded:7:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:8:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "superShortHanded:8:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "superShortHanded:8:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8o, T8s, T9o, T9s, TT",
  "superShortHanded:9:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "superShortHanded:9:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "superShortHanded:9:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "superShortHanded:10:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "superShortHanded:10:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "superShortHanded:10:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9o, T9s, TT",
  "superShortHanded:11:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "superShortHanded:11:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "superShortHanded:11:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "superShortHanded:12:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "superShortHanded:12:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "superShortHanded:12:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "superShortHanded:13:SB:vs:BTN":
    "33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "superShortHanded:13:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "superShortHanded:13:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "superShortHanded:14:SB:vs:BTN":
    "33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "superShortHanded:14:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "superShortHanded:14:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "superShortHanded:15:SB:vs:BTN":
    "33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "superShortHanded:15:BB:vs:BTN":
    "33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "superShortHanded:15:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "sixMax:3:HJ:vs:UTG":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:CO:vs:UTG":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:BTN:vs:UTG":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:SB:vs:UTG":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:BB:vs:UTG":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:CO:vs:HJ":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:BTN:vs:HJ":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:SB:vs:HJ":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:BB:vs:HJ":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:BTN:vs:CO":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:SB:vs:CO":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:BB:vs:CO":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:SB:vs:BTN":
    "22, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:BB:vs:BTN":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:3:BB:vs:SB":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:HJ:vs:UTG":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:CO:vs:UTG":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:BTN:vs:UTG":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:SB:vs:UTG":
    "22, 33, 43s, 44, 52s, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:BB:vs:UTG":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:CO:vs:HJ":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:BTN:vs:HJ":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:SB:vs:HJ":
    "22, 33, 43s, 44, 52s, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:BB:vs:HJ":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:BTN:vs:CO":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:SB:vs:CO":
    "22, 33, 43s, 44, 52s, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:BB:vs:CO":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:SB:vs:BTN":
    "22, 33, 43s, 44, 52s, 53s, 54o, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:BB:vs:BTN":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:4:BB:vs:SB":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:5:HJ:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:5:CO:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:5:BTN:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:5:SB:vs:UTG":
    "22, 33, 44, 54s, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q4s, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:5:BB:vs:UTG":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:5:CO:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:5:BTN:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:5:SB:vs:HJ":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:5:BB:vs:HJ":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:5:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:5:SB:vs:CO":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8s, T9o, T9s, TT",
  "sixMax:5:BB:vs:CO":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 94s, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:5:SB:vs:BTN":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:5:BB:vs:BTN":
    "22, 33, 43s, 44, 52s, 53s, 54s, 55, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:5:BB:vs:SB":
    "22, 33, 43s, 44, 53s, 54s, 55, 63s, 64s, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:6:HJ:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:6:CO:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:6:BTN:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:6:SB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:6:BB:vs:UTG":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:6:CO:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "sixMax:6:BTN:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "sixMax:6:SB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:6:BB:vs:HJ":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q4s, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:6:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:6:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:6:BB:vs:CO":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J6s, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8s, T9o, T9s, TT",
  "sixMax:6:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:6:BB:vs:BTN":
    "22, 33, 44, 54s, 55, 64s, 65s, 66, 75s, 76s, 77, 85s, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:6:BB:vs:SB":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:7:HJ:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:7:CO:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:7:BTN:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:7:SB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:7:BB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:7:CO:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:7:BTN:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:7:SB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "sixMax:7:BB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:7:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "sixMax:7:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:7:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:7:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:7:BB:vs:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:7:BB:vs:SB":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:8:HJ:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "sixMax:8:CO:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "sixMax:8:BTN:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "sixMax:8:SB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "sixMax:8:BB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "sixMax:8:CO:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "sixMax:8:BTN:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "sixMax:8:SB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:8:BB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:8:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:8:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "sixMax:8:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:8:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:8:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:8:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:9:HJ:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:9:CO:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:9:BTN:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:9:SB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:9:BB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "sixMax:9:CO:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:9:BTN:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:9:SB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "sixMax:9:BB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "sixMax:9:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "sixMax:9:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:9:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:9:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "sixMax:9:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:9:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "sixMax:10:HJ:vs:UTG":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:10:CO:vs:UTG":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:10:BTN:vs:UTG":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:10:SB:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:10:BB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:10:CO:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "sixMax:10:BTN:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "sixMax:10:SB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:10:BB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "sixMax:10:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:10:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:10:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "sixMax:10:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "sixMax:10:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:10:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:11:HJ:vs:UTG":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:11:CO:vs:UTG":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:11:BTN:vs:UTG":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:11:SB:vs:UTG":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:11:BB:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:11:CO:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:11:BTN:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:11:SB:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:11:BB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "sixMax:11:BTN:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:11:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "sixMax:11:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:11:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "sixMax:11:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "sixMax:11:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "sixMax:12:HJ:vs:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:12:CO:vs:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:12:BTN:vs:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:12:SB:vs:UTG":
    "44, 55, 66, 77, 88, 99, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:12:BB:vs:UTG":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:12:CO:vs:HJ":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:12:BTN:vs:HJ":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:12:SB:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A5s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "sixMax:12:BB:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:12:BTN:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:12:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:12:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "sixMax:12:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:12:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "sixMax:12:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9o, T9s, TT",
  "sixMax:13:HJ:vs:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:13:CO:vs:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:13:BTN:vs:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:13:SB:vs:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:13:BB:vs:UTG":
    "44, 55, 66, 77, 88, 99, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:13:CO:vs:HJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:13:BTN:vs:HJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:13:SB:vs:HJ":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:13:BB:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "sixMax:13:BTN:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "sixMax:13:SB:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:13:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "sixMax:13:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:13:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:13:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "sixMax:14:HJ:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:14:CO:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:14:BTN:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:14:SB:vs:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:14:BB:vs:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:14:CO:vs:HJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:14:BTN:vs:HJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:14:SB:vs:HJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:14:BB:vs:HJ":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:14:BTN:vs:CO":
    "44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:14:SB:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:14:BB:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:14:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "sixMax:14:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "sixMax:14:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "sixMax:15:HJ:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "sixMax:15:CO:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "sixMax:15:BTN:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "sixMax:15:SB:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:15:BB:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:15:CO:vs:HJ":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:15:BTN:vs:HJ":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "sixMax:15:SB:vs:HJ":
    "44, 55, 66, 77, 88, 99, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:15:BB:vs:HJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:15:BTN:vs:CO":
    "44, 55, 66, 77, 88, 99, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "sixMax:15:SB:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "sixMax:15:BB:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "sixMax:15:SB:vs:BTN":
    "33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "sixMax:15:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "sixMax:15:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:3:UTG+1:vs:UTG":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:UTG+2:vs:UTG":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:LJ:vs:UTG":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:HJ:vs:UTG":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:CO:vs:UTG":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BTN:vs:UTG":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:SB:vs:UTG":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BB:vs:UTG":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:UTG+2:vs:UTG+1":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:LJ:vs:UTG+1":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:HJ:vs:UTG+1":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:CO:vs:UTG+1":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BTN:vs:UTG+1":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:SB:vs:UTG+1":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BB:vs:UTG+1":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:LJ:vs:UTG+2":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:HJ:vs:UTG+2":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:CO:vs:UTG+2":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BTN:vs:UTG+2":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:SB:vs:UTG+2":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BB:vs:UTG+2":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:HJ:vs:LJ":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:CO:vs:LJ":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BTN:vs:LJ":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:SB:vs:LJ":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BB:vs:LJ":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:CO:vs:HJ":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BTN:vs:HJ":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:SB:vs:HJ":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BB:vs:HJ":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BTN:vs:CO":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:SB:vs:CO":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BB:vs:CO":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:SB:vs:BTN":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BB:vs:BTN":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:3:BB:vs:SB":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:UTG+1:vs:UTG":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:UTG+2:vs:UTG":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:LJ:vs:UTG":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:HJ:vs:UTG":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:CO:vs:UTG":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BTN:vs:UTG":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:SB:vs:UTG":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BB:vs:UTG":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:UTG+2:vs:UTG+1":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:LJ:vs:UTG+1":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:HJ:vs:UTG+1":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:CO:vs:UTG+1":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BTN:vs:UTG+1":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:SB:vs:UTG+1":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BB:vs:UTG+1":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:LJ:vs:UTG+2":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:HJ:vs:UTG+2":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:CO:vs:UTG+2":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BTN:vs:UTG+2":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:SB:vs:UTG+2":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BB:vs:UTG+2":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:HJ:vs:LJ":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:CO:vs:LJ":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BTN:vs:LJ":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:SB:vs:LJ":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BB:vs:LJ":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:CO:vs:HJ":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BTN:vs:HJ":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:SB:vs:HJ":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BB:vs:HJ":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BTN:vs:CO":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:SB:vs:CO":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BB:vs:CO":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:SB:vs:BTN":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53o, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 72s, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BB:vs:BTN":
    "22, 32o, 32s, 33, 42o, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:4:BB:vs:SB":
    "22, 32s, 33, 42s, 43o, 43s, 44, 52o, 52s, 53o, 53s, 54o, 54s, 55, 62o, 62s, 63o, 63s, 64o, 64s, 65o, 65s, 66, 72o, 72s, 73o, 73s, 74o, 74s, 75o, 75s, 76o, 76s, 77, 82o, 82s, 83o, 83s, 84o, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92o, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:UTG+1:vs:UTG":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:UTG+2:vs:UTG":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:LJ:vs:UTG":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:HJ:vs:UTG":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:CO:vs:UTG":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:BTN:vs:UTG":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:SB:vs:UTG":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:BB:vs:UTG":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:UTG+2:vs:UTG+1":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:LJ:vs:UTG+1":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:HJ:vs:UTG+1":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:CO:vs:UTG+1":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:BTN:vs:UTG+1":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:SB:vs:UTG+1":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:BB:vs:UTG+1":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:LJ:vs:UTG+2":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:HJ:vs:UTG+2":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:CO:vs:UTG+2":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:BTN:vs:UTG+2":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:SB:vs:UTG+2":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:BB:vs:UTG+2":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:HJ:vs:LJ":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:CO:vs:LJ":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:BTN:vs:LJ":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:SB:vs:LJ":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:BB:vs:LJ":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:CO:vs:HJ":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:BTN:vs:HJ":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:5:SB:vs:HJ":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:BB:vs:HJ":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:BTN:vs:CO":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:SB:vs:CO":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:BB:vs:CO":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:SB:vs:BTN":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:BB:vs:BTN":
    "22, 32s, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64o, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:5:BB:vs:SB":
    "22, 33, 42s, 43s, 44, 52s, 53s, 54o, 54s, 55, 62s, 63s, 64s, 65o, 65s, 66, 73s, 74s, 75o, 75s, 76o, 76s, 77, 82s, 83s, 84s, 85o, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93o, 93s, 94o, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2o, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:6:UTG+1:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:UTG+2:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:LJ:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:HJ:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:CO:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:BTN:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:SB:vs:UTG":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:6:BB:vs:UTG":
    "22, 33, 44, 54s, 55, 64s, 65s, 66, 75s, 76s, 77, 85s, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J5s, J6s, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8s, T9o, T9s, TT",
  "fullRing:6:UTG+2:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:LJ:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:HJ:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:CO:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:BTN:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:SB:vs:UTG+1":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:6:BB:vs:UTG+1":
    "22, 33, 44, 54s, 55, 64s, 65s, 66, 75s, 76s, 77, 85s, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J5s, J6s, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8s, T9o, T9s, TT",
  "fullRing:6:LJ:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:HJ:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:CO:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:BTN:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:SB:vs:UTG+2":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:6:BB:vs:UTG+2":
    "22, 33, 44, 54s, 55, 64s, 65s, 66, 75s, 76s, 77, 85s, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J5s, J6s, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:6:HJ:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:CO:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:BTN:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:SB:vs:LJ":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "fullRing:6:BB:vs:LJ":
    "22, 33, 44, 54s, 55, 64s, 65s, 66, 75s, 76s, 77, 85s, 86s, 87s, 88, 95s, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:6:CO:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:BTN:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:6:SB:vs:HJ":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:6:BB:vs:HJ":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:6:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:6:SB:vs:CO":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:6:BB:vs:CO":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:6:SB:vs:BTN":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 96s, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:6:BB:vs:BTN":
    "22, 33, 43s, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T3s, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:6:BB:vs:SB":
    "22, 33, 44, 53s, 54s, 55, 64s, 65s, 66, 74s, 75s, 76o, 76s, 77, 84s, 85s, 86o, 86s, 87o, 87s, 88, 92s, 93s, 94s, 95o, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3o, T3s, T4o, T4s, T5o, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:7:UTG+1:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:UTG+2:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:LJ:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:HJ:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:CO:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:BTN:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:SB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:7:BB:vs:UTG":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "fullRing:7:UTG+2:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:LJ:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:HJ:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:CO:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:BTN:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:SB:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:7:BB:vs:UTG+1":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "fullRing:7:LJ:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:HJ:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:CO:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:BTN:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:7:SB:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:7:BB:vs:UTG+2":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "fullRing:7:HJ:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:7:CO:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:7:BTN:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:7:SB:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:7:BB:vs:LJ":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9s, TT",
  "fullRing:7:CO:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "fullRing:7:BTN:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "fullRing:7:SB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:7:BB:vs:HJ":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:7:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:7:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:7:BB:vs:CO":
    "22, 33, 44, 55, 65s, 66, 76s, 77, 86s, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:7:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:7:BB:vs:BTN":
    "22, 33, 44, 54s, 55, 65s, 66, 75s, 76s, 77, 86s, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:7:BB:vs:SB":
    "22, 33, 44, 55, 65s, 66, 75s, 76s, 77, 85s, 86s, 87o, 87s, 88, 95s, 96o, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2o, J2s, J3o, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T2s, T3s, T4s, T5s, T6o, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:8:UTG+1:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:8:UTG+2:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:8:LJ:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:8:HJ:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:8:CO:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:8:BTN:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:8:SB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:8:BB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:8:UTG+2:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:8:LJ:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:8:HJ:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:8:CO:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:8:BTN:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:8:SB:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:8:BB:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:8:LJ:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:8:HJ:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:8:CO:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:8:BTN:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:8:SB:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:8:BB:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T8s, T9s, TT",
  "fullRing:8:HJ:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:8:CO:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:8:BTN:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:8:SB:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:8:BB:vs:LJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:8:CO:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:8:BTN:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:8:SB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "fullRing:8:BB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:8:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "fullRing:8:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:8:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:8:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:8:BB:vs:BTN":
    "22, 33, 44, 55, 66, 76s, 77, 87s, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:8:BB:vs:SB":
    "22, 33, 44, 55, 66, 76s, 77, 86s, 87s, 88, 95s, 96s, 97o, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4o, J4s, J5o, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T4s, T5s, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:9:UTG+1:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:9:UTG+2:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:9:LJ:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:9:HJ:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:9:CO:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:9:BTN:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:9:SB:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:9:BB:vs:UTG":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:9:UTG+2:vs:UTG+1":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:9:LJ:vs:UTG+1":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:9:HJ:vs:UTG+1":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:9:CO:vs:UTG+1":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:9:BTN:vs:UTG+1":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:9:SB:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:9:BB:vs:UTG+1":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:9:LJ:vs:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:9:HJ:vs:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:9:CO:vs:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:9:BTN:vs:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:9:SB:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:9:BB:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:9:HJ:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:9:CO:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:9:BTN:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:9:SB:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:9:BB:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, T9s, TT",
  "fullRing:9:CO:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:9:BTN:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:9:SB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:9:BB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:9:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:9:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "fullRing:9:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:9:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:9:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 87s, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:9:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 87s, 88, 96s, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J2s, J3s, J4s, J5s, J6o, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2o, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7o, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:10:UTG+1:vs:UTG":
    "44, 55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:10:UTG+2:vs:UTG":
    "44, 55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:10:LJ:vs:UTG":
    "44, 55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:10:HJ:vs:UTG":
    "44, 55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:10:CO:vs:UTG":
    "44, 55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:10:BTN:vs:UTG":
    "44, 55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:10:SB:vs:UTG":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:10:BB:vs:UTG":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:10:UTG+2:vs:UTG+1":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:10:LJ:vs:UTG+1":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:10:HJ:vs:UTG+1":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:10:CO:vs:UTG+1":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:10:BTN:vs:UTG+1":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:10:SB:vs:UTG+1":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:10:BB:vs:UTG+1":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:10:LJ:vs:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:10:HJ:vs:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:10:CO:vs:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:10:BTN:vs:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQs, QQ, TT",
  "fullRing:10:SB:vs:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:10:BB:vs:UTG+2":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:10:HJ:vs:LJ":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:10:CO:vs:LJ":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:10:BTN:vs:LJ":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:10:SB:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:10:BB:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:10:CO:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:10:BTN:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:10:SB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:10:BB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "fullRing:10:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:10:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:10:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:10:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:10:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J8s, J9s, JJ, JTo, JTs, K2s, K3s, K4s, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q7s, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
  "fullRing:10:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 87s, 88, 97s, 98o, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J4s, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3o, Q3s, Q4o, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T6s, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:11:UTG+1:vs:UTG":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:UTG+2:vs:UTG":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:LJ:vs:UTG":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:HJ:vs:UTG":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:CO:vs:UTG":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:BTN:vs:UTG":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:SB:vs:UTG":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:BB:vs:UTG":
    "44, 55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:UTG+2:vs:UTG+1":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:LJ:vs:UTG+1":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:HJ:vs:UTG+1":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:CO:vs:UTG+1":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:BTN:vs:UTG+1":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:SB:vs:UTG+1":
    "44, 55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:BB:vs:UTG+1":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:11:LJ:vs:UTG+2":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:HJ:vs:UTG+2":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:CO:vs:UTG+2":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:BTN:vs:UTG+2":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:11:SB:vs:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:11:BB:vs:UTG+2":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:11:HJ:vs:LJ":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:11:CO:vs:LJ":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:11:BTN:vs:LJ":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:11:SB:vs:LJ":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:11:BB:vs:LJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:11:CO:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:11:BTN:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:11:SB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:11:BB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:11:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:11:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:11:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "fullRing:11:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "fullRing:11:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K3s, K4s, K5s, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:11:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 97s, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J5s, J6s, J7o, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5o, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8o, T8s, T9o, T9s, TT",
  "fullRing:12:UTG+1:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:12:UTG+2:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:12:LJ:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:12:HJ:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:12:CO:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:12:BTN:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:12:SB:vs:UTG":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:12:BB:vs:UTG":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:12:UTG+2:vs:UTG+1":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, QQ, TT",
  "fullRing:12:LJ:vs:UTG+1":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, QQ, TT",
  "fullRing:12:HJ:vs:UTG+1":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, QQ, TT",
  "fullRing:12:CO:vs:UTG+1":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, QQ, TT",
  "fullRing:12:BTN:vs:UTG+1":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, QQ, TT",
  "fullRing:12:SB:vs:UTG+1":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:12:BB:vs:UTG+1":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:12:LJ:vs:UTG+2":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:12:HJ:vs:UTG+2":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:12:CO:vs:UTG+2":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:12:BTN:vs:UTG+2":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:12:SB:vs:UTG+2":
    "44, 55, 66, 77, 88, 99, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:12:BB:vs:UTG+2":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:12:HJ:vs:LJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:12:CO:vs:LJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:12:BTN:vs:LJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:12:SB:vs:LJ":
    "33, 44, 55, 66, 77, 88, 99, A5s, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:12:BB:vs:LJ":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:12:CO:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:12:BTN:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:12:SB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:12:BB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:12:BTN:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:12:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:12:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:12:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "fullRing:12:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J9s, JJ, JTo, JTs, K4s, K5s, K6s, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q8s, Q9s, QJo, QJs, QQ, QTo, QTs, T9s, TT",
  "fullRing:12:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J6s, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q2s, Q3s, Q4s, Q5s, Q6o, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T7s, T8s, T9o, T9s, TT",
  "fullRing:13:UTG+1:vs:UTG":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:13:UTG+2:vs:UTG":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:13:LJ:vs:UTG":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:13:HJ:vs:UTG":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:13:CO:vs:UTG":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:13:BTN:vs:UTG":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:13:SB:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:13:BB:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:13:UTG+2:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:13:LJ:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:13:HJ:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:13:CO:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:13:BTN:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:13:SB:vs:UTG+1":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:13:BB:vs:UTG+1":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:13:LJ:vs:UTG+2":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:13:HJ:vs:UTG+2":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:13:CO:vs:UTG+2":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:13:BTN:vs:UTG+2":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:13:SB:vs:UTG+2":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:13:BB:vs:UTG+2":
    "44, 55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:13:HJ:vs:LJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:13:CO:vs:LJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:13:BTN:vs:LJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:13:SB:vs:LJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:13:BB:vs:LJ":
    "33, 44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:13:CO:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:13:BTN:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:13:SB:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:13:BB:vs:HJ":
    "22, 33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:13:BTN:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:13:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, QTs, TT",
  "fullRing:13:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:13:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTs, TT",
  "fullRing:13:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K6s, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "fullRing:13:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8o, J8s, J9o, J9s, JJ, JTo, JTs, K2o, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q3s, Q4s, Q5s, Q6s, Q7o, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9o, T9s, TT",
  "fullRing:14:UTG+1:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:14:UTG+2:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:14:LJ:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:14:HJ:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:14:CO:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:14:BTN:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:14:SB:vs:UTG":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:14:BB:vs:UTG":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:14:UTG+2:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:14:LJ:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:14:HJ:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:14:CO:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:14:BTN:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:14:SB:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:14:BB:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:14:LJ:vs:UTG+2":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:14:HJ:vs:UTG+2":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:14:CO:vs:UTG+2":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:14:BTN:vs:UTG+2":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:14:SB:vs:UTG+2":
    "55, 66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:14:BB:vs:UTG+2":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:14:HJ:vs:LJ":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:14:CO:vs:LJ":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:14:BTN:vs:LJ":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:14:SB:vs:LJ":
    "44, 55, 66, 77, 88, 99, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:14:BB:vs:LJ":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:14:CO:vs:HJ":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:14:BTN:vs:HJ":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:14:SB:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:14:BB:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:14:BTN:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:14:SB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:14:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJs, QQ, QTs, TT",
  "fullRing:14:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:14:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K7s, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q9s, QJo, QJs, QQ, QTo, QTs, TT",
  "fullRing:14:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 98s, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q4s, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9o, T9s, TT",
  "fullRing:15:UTG+1:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:UTG+2:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:LJ:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:HJ:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:CO:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:BTN:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:SB:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:BB:vs:UTG":
    "77, 88, 99, AA, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:UTG+2:vs:UTG+1":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:LJ:vs:UTG+1":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:HJ:vs:UTG+1":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:CO:vs:UTG+1":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:BTN:vs:UTG+1":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:SB:vs:UTG+1":
    "77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, JJ, KK, QQ, TT",
  "fullRing:15:BB:vs:UTG+1":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:15:LJ:vs:UTG+2":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:15:HJ:vs:UTG+2":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:15:CO:vs:UTG+2":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:15:BTN:vs:UTG+2":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:15:SB:vs:UTG+2":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATs, JJ, KK, QQ, TT",
  "fullRing:15:BB:vs:UTG+2":
    "66, 77, 88, 99, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:15:HJ:vs:LJ":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:15:CO:vs:LJ":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:15:BTN:vs:LJ":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:15:SB:vs:LJ":
    "55, 66, 77, 88, 99, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQs, QQ, TT",
  "fullRing:15:BB:vs:LJ":
    "44, 55, 66, 77, 88, 99, A8s, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KK, KQo, KQs, QQ, TT",
  "fullRing:15:CO:vs:HJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:15:BTN:vs:HJ":
    "44, 55, 66, 77, 88, 99, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:15:SB:vs:HJ":
    "44, 55, 66, 77, 88, 99, A7s, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, QQ, TT",
  "fullRing:15:BB:vs:HJ":
    "33, 44, 55, 66, 77, 88, 99, A5s, A6s, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QQ, TT",
  "fullRing:15:BTN:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:15:SB:vs:CO":
    "33, 44, 55, 66, 77, 88, 99, A3s, A4s, A5s, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:15:BB:vs:CO":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4s, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, KJo, KJs, KK, KQo, KQs, KTs, QJs, QQ, TT",
  "fullRing:15:SB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2s, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:15:BB:vs:BTN":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, JJ, JTs, K8s, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, QJo, QJs, QQ, QTs, TT",
  "fullRing:15:BB:vs:SB":
    "22, 33, 44, 55, 66, 77, 88, 99, A2o, A2s, A3o, A3s, A4o, A4s, A5o, A5s, A6o, A6s, A7o, A7s, A8o, A8s, A9o, A9s, AA, AJo, AJs, AKo, AKs, AQo, AQs, ATo, ATs, J7s, J8s, J9o, J9s, JJ, JTo, JTs, K2s, K3o, K3s, K4o, K4s, K5o, K5s, K6o, K6s, K7o, K7s, K8o, K8s, K9o, K9s, KJo, KJs, KK, KQo, KQs, KTo, KTs, Q5s, Q6s, Q7s, Q8o, Q8s, Q9o, Q9s, QJo, QJs, QQ, QTo, QTs, T8s, T9s, TT",
};

/** Seats in push/fold action order per format (matches PushFoldNash.Seats in C#). */
const PUSH_SEATS = {
  headsUp: ["SB", "BB"],
  superShortHanded: ["BTN", "SB", "BB"],
  sixMax: ["UTG", "HJ", "CO", "BTN", "SB", "BB"],
  fullRing: ["UTG", "UTG+1", "UTG+2", "LJ", "HJ", "CO", "BTN", "SB", "BB"],
};

/** Shove positions (all except BB — BB cannot shove when folded to). */
function pushShovePositions(format) {
  const seats = PUSH_SEATS[format];
  return seats ? seats.slice(0, -1) : [];
}

/**
 * Get the shove range for a position at a given stack.
 * @param {string} format
 * @param {number} stack - 3–15 BB
 * @param {string} position
 * @returns {Set<string>|null}
 */
function getPushRange(format, stack, position) {
  const key = `${format}:${stack}:${position}`;
  return PUSH_RANGES[key] ? parseRangeNotation(PUSH_RANGES[key]) : null;
}

/**
 * Get the call range for a caller facing a shove from a specific position.
 * @param {string} format
 * @param {number} stack - 3–15 BB
 * @param {string} caller
 * @param {string} shover
 * @returns {Set<string>|null}
 */
function getCallVsShoveRange(format, stack, caller, shover) {
  const key = `${format}:${stack}:${caller}:vs:${shover}`;
  return PUSH_CALL_RANGES[key]
    ? parseRangeNotation(PUSH_CALL_RANGES[key])
    : null;
}

/** Given a shover, which callers have data? */
function availableCallers(format, stack, shover) {
  const seats = PUSH_SEATS[format] || [];
  const shoverIdx = seats.indexOf(shover);
  if (shoverIdx === -1) return [];
  // Callers are every seat after the shover
  return seats.slice(shoverIdx + 1).filter((caller) => {
    const key = `${format}:${stack}:${caller}:vs:${shover}`;
    return PUSH_CALL_RANGES[key] != null;
  });
}

// ────────────────────────────────────────────
// Module exports
// ────────────────────────────────────────────
export {
  HAND_NAMES,
  OPEN_POSITIONS,
  POSITION_LABELS,
  DEFENDER_POSITIONS,
  detectFormat,
  getOpeningRange,
  getDefenceRange,
  getVsThreeBetRange,
  displayToCanonical,
  availableOpeners,
  availableVs3BetOpeners,
  available3Bettors,
  getPushRange,
  getCallVsShoveRange,
  pushShovePositions,
  availableCallers,
};
