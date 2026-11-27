import { StatLine, StatRate, StatReference } from '../../../features/statistics/statistics-api';
import { RadarAxis } from './skill-radar';

/**
 * Radar dimensions: each maps to 1–3 stats whose scores are averaged.
 * The key is the stat name in references; the weight can balance their contribution.
 */
interface Dimension {
  readonly labelKey: string;
  readonly stats: readonly { readonly stat: string; readonly weight?: number }[];
}

const DIMENSIONS: readonly Dimension[] = [
  { labelKey: 'preflop', stats: [{ stat: 'vpip' }, { stat: 'pfr' }] },
  { labelKey: 'aggression', stats: [{ stat: 'postflopAggression' }, { stat: 'cbetFlop' }] },
  { labelKey: 'position', stats: [{ stat: 'steal' }, { stat: 'rfi' }] },
  { labelKey: 'continuation', stats: [{ stat: 'cbetFlop' }, { stat: 'cbetTurn' }] },
  { labelKey: 'showdown', stats: [{ stat: 'wentToShowdown' }, { stat: 'wonAtShowdown' }] },
  { labelKey: 'defense', stats: [{ stat: 'foldToThreeBet' }, { stat: 'foldToCbetFlop' }] },
];

/**
 * Score a single stat (0–100) based on its distance from the reference range.
 * - Within range → 80–100 (centered = 100)
 * - Within one range-width outside → 40–80
 * - Further → 0–40
 */
function scoreStat(rate: number | null, ref: StatReference | undefined): number {
  if (rate === null || !ref) return 50; // No data → neutral
  const { min, max } = ref;
  const rangeWidth = max - min;
  if (rangeWidth <= 0) return rate >= min && rate <= max ? 100 : 50;

  // Within range: 80–100
  if (rate >= min && rate <= max) {
    const center = (min + max) / 2;
    const distFromCenter = Math.abs(rate - center) / (rangeWidth / 2);
    return 100 - 20 * distFromCenter;
  }

  // Distance from nearest bound, normalized by range width
  const dist = rate < min ? min - rate : rate - max;
  const normalizedDist = dist / rangeWidth;

  if (normalizedDist <= 1) {
    // Within one range-width: 40–80
    return 80 - 40 * normalizedDist;
  }

  // Further away: 0–40
  return Math.max(0, 40 - 20 * (normalizedDist - 1));
}

function getRate(line: StatLine, stat: string): number | null {
  const field = line[stat as keyof StatLine];
  if (field === null || field === undefined) return null;
  if (typeof field === 'number') return field;
  return (field as StatRate).rate ?? null;
}

/** Compute 6-axis radar from a stat line and reference ranges. */
export function computeRadarAxes(
  line: StatLine,
  references: readonly StatReference[],
  labels: Record<string, string>,
): RadarAxis[] {
  // Build a lookup: stat name → reference (overall, position=null)
  const refMap = new Map<string, StatReference>();
  for (const ref of references) {
    if (ref.position === null) {
      refMap.set(ref.stat, ref);
    }
  }

  return DIMENSIONS.map((dim) => {
    let totalScore = 0;
    let totalWeight = 0;
    for (const { stat, weight } of dim.stats) {
      const w = weight ?? 1;
      const rate = getRate(line, stat);
      const ref = refMap.get(stat);
      totalScore += scoreStat(rate, ref) * w;
      totalWeight += w;
    }
    return {
      label: labels[dim.labelKey] ?? dim.labelKey,
      score: totalWeight > 0 ? totalScore / totalWeight : 50,
    };
  });
}
