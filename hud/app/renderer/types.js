// @ts-check
// Shared JSDoc typedefs — import in any module with:
//   /** @typedef {import('./types.js').PlayerStats} PlayerStats */

/**
 * @typedef {{ position: string, hands: number, vpip: number|null, pfr: number|null, rfi: number|null, steal: number|null }} PositionalStats
 */

/**
 * @typedef {{ hands: number, vpip: number, pfr: number, rfiOpportunity: number, rfi: number, stealOpportunity: number, steal: number, threeBetOpportunity: number, threeBet: number, foldToThreeBetOpportunity: number, foldToThreeBet: number, sawFlop: number, cbetFlopOpportunity: number, cbetFlop: number, foldToCbetFlopOpportunity: number, foldToCbetFlop: number, wentToShowdown: number, wonAtShowdown: number, postflopAggressive: number, postflopDecisions: number, squeezeOpportunity: number, squeeze: number, cbetTurnOpportunity: number, cbetTurn: number, foldToCbetTurnOpportunity: number, foldToCbetTurn: number, checkRaiseFlopOpportunity: number, checkRaiseFlop: number, donkBetFlopOpportunity: number, donkBetFlop: number, probeBetTurnOpportunity: number, probeBetTurn: number, predominantMaxSeats: number }} PlayerStatCounts
 */

/**
 * @typedef {{ playerName: string, hands: number, vpip: number|null, pfr: number|null, rfi: number|null, steal: number|null, threeBet: number|null, foldToThreeBet: number|null, cbetFlop: number|null, foldToCbetFlop: number|null, wtsd: number|null, wsd: number|null, af: number|null, squeeze: number|null, cbetTurn: number|null, foldToCbetTurn: number|null, checkRaiseFlop: number|null, donkBetFlop: number|null, probeBetTurn: number|null, type: string|null, confidence: string|null, seatNumber: number|null, byPosition: PositionalStats[]|null, counts: PlayerStatCounts|null }} PlayerStats
 */

/**
 * @typedef {{ table: string, players: PlayerStats[] }} TableSnapshot
 */

/**
 * @typedef {{ key: string, label: string, field: keyof PlayerStats, color?: (v: number|null) => string, isRatio?: boolean }} StatDef
 */

/**
 * @typedef {{ profile: string, customStats: string[], notes: Record<string, string>, overlayFontSize: number, overlayOpacity: number, overlayStats: string[], hhDirectories: Record<string, string>, alertTypes: Record<string, boolean>, alertCooldown: number, alertSound: boolean, aiAutoNote: boolean, taggedHands: HandSummary[] }} HudConfig
 */

/**
 * @typedef {{ handId: string, table: string, smallBlind: number, bigBlind: number, buttonSeat: number, hero: string|null, heroCards: string[], board: string[], players: { name: string, seat: number, stack: number }[], actions: { street: string, player: string, type: string, amount: number, allIn: boolean }[], results: { player: string, amount: number }[] }} HandSummary
 */

/**
 * @typedef {{ label: string, value: string, detail?: string, ref?: string, sample?: string, confidence?: string }} CoachTip
 */

// These exports are only here to let JSDoc import work.
export {};
