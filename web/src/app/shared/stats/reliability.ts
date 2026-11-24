/**
 * Sample-size reliability classification.
 *
 * Thresholds match the backend (`LeakDetector.MinOpportunities = 30`)
 * and the Wilson CI gate in `stat-popover` / `leak-trend`.
 */

export type Reliability = 'none' | 'low' | 'medium' | 'high';

/** Below this the Wilson CI is too wide to draw conclusions. */
export const MIN_RELIABLE = 30;

/** Classify how much a stat rate can be trusted given its sample size. */
export function reliability(opportunities: number): Reliability {
  if (opportunities === 0) return 'none';
  if (opportunities < 10) return 'low';
  if (opportunities < MIN_RELIABLE) return 'medium';
  return 'high';
}
