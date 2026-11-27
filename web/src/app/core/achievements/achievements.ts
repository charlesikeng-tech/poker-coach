/**
 * Achievement definitions: conditions checked client-side from data the dashboard already fetches.
 * Stored in localStorage per user. Migrate to backend when needed.
 */

export interface AchievementDef {
  readonly key: string;
  readonly icon: string;
  readonly tier: 'bronze' | 'silver' | 'gold';
}

/** All achievements in display order. */
export const ACHIEVEMENTS: readonly AchievementDef[] = [
  // Getting started
  { key: 'firstImport', icon: '📥', tier: 'bronze' },
  { key: 'fiftyHands', icon: '🃏', tier: 'bronze' },
  { key: 'firstProfit', icon: '💰', tier: 'bronze' },
  // Volume
  { key: 'hundredHands', icon: '📊', tier: 'silver' },
  { key: 'fiveHundredHands', icon: '🗂️', tier: 'gold' },
  { key: 'thirtyTournaments', icon: '🏟️', tier: 'silver' },
  // Performance
  { key: 'positiveRoi', icon: '📈', tier: 'silver' },
  { key: 'itmAbove20', icon: '🎯', tier: 'silver' },
  { key: 'cashWinner', icon: '💵', tier: 'silver' },
  // Training
  { key: 'firstDrill', icon: '🎓', tier: 'bronze' },
  { key: 'drillStreak5', icon: '🔥', tier: 'silver' },
  { key: 'drillAccuracy80', icon: '🏹', tier: 'gold' },
  // Coaching
  { key: 'firstDebrief', icon: '🧠', tier: 'bronze' },
  { key: 'fiveDebriefs', icon: '📝', tier: 'silver' },
  // Community
  { key: 'firstBookmark', icon: '🔖', tier: 'bronze' },
  { key: 'fiveBookmarks', icon: '📚', tier: 'silver' },
];

export interface AchievementSnapshot {
  readonly tournaments: number;
  readonly hands: number;
  readonly profit: number;
  readonly roi: number | null;
  readonly itmRate: number | null;
  readonly cashHands: number;
  readonly cashBbPer100: number | null;
  readonly drillAttempts: number;
  readonly drillCorrect: number;
  readonly drillStreak: number;
  readonly debriefCount: number;
  readonly bookmarkCount: number;
}

/** Evaluate which achievements are unlocked given a snapshot of current data. */
export function evaluateAchievements(data: AchievementSnapshot): Set<string> {
  const unlocked = new Set<string>();

  if (data.tournaments > 0 || data.hands > 0) unlocked.add('firstImport');
  if (data.hands >= 50) unlocked.add('fiftyHands');
  if (data.hands >= 100) unlocked.add('hundredHands');
  if (data.hands >= 500) unlocked.add('fiveHundredHands');
  if (data.tournaments >= 30) unlocked.add('thirtyTournaments');
  if (data.profit > 0) unlocked.add('firstProfit');
  if (data.roi !== null && data.roi > 0) unlocked.add('positiveRoi');
  if (data.itmRate !== null && data.itmRate >= 0.2) unlocked.add('itmAbove20');
  if (data.cashHands > 0 && data.cashBbPer100 !== null && data.cashBbPer100 > 0)
    unlocked.add('cashWinner');
  if (data.drillAttempts > 0) unlocked.add('firstDrill');
  if (data.drillStreak >= 5) unlocked.add('drillStreak5');
  if (data.drillAttempts >= 20 && data.drillCorrect / data.drillAttempts >= 0.8)
    unlocked.add('drillAccuracy80');
  if (data.debriefCount > 0) unlocked.add('firstDebrief');
  if (data.debriefCount >= 5) unlocked.add('fiveDebriefs');
  if (data.bookmarkCount > 0) unlocked.add('firstBookmark');
  if (data.bookmarkCount >= 5) unlocked.add('fiveBookmarks');

  return unlocked;
}
