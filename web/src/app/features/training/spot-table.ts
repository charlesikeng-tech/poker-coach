import { TableFormat } from '../../shared/ui/format-toggle/format-toggle';
import { TableSeat, TableView } from '../../shared/ui/poker-table/poker-table';
import { PokerPosition } from '../statistics/statistics-api';
import { DrillAnswer, DrillSpot } from './training-api';

/** Chips per big blind at the drill table: the table formats chips, the page shows big blinds. */
export const CHIPS_PER_BB = 100;

const SHORT: Record<PokerPosition, string> = {
  utg: 'UTG',
  utg1: 'UTG+1',
  utg2: 'UTG+2',
  lojack: 'LJ',
  hijack: 'HJ',
  cutoff: 'CO',
  button: 'BTN',
  smallBlind: 'SB',
  bigBlind: 'BB',
};

/** Seats before the button by distance (1 = cutoff), per format. */
const BY_DISTANCE: Record<TableFormat, PokerPosition[]> = {
  headsUp: ['button'],
  superShortHanded: ['button', 'cutoff'],
  sixMax: ['button', 'cutoff', 'hijack', 'utg'],
  fullRing: ['button', 'cutoff', 'hijack', 'lojack', 'utg2', 'utg1', 'utg'],
};

export function positionShort(position: PokerPosition): string {
  return SHORT[position];
}

/** Seat geometry of a drill table, the hero at seat 1 (drawn at the bottom). */
export interface TableLayout {
  readonly seatsCount: number;
  readonly heroSeat: number;
  readonly buttonSeat: number;
  /** The position sitting at a seat. */
  readonly positionOf: (seat: number) => PokerPosition;
  /** Preflop action order of a seat: 0 acts first (the seat after the big blind). */
  readonly actsAt: (seat: number) => number;
}

export function tableLayout(format: TableFormat, position: PokerPosition): TableLayout {
  const seatsCount =
    format === 'headsUp' ? 2 : format === 'superShortHanded' ? 3 : format === 'sixMax' ? 6 : 9;
  const order = BY_DISTANCE[format];
  const heroSeat = 1;
  // In HU, the button IS the SB — standard SB/BB offsets don't apply (−2 wraps to 0 with 2 seats).
  const buttonOffset =
    format === 'headsUp'
      ? position === 'bigBlind'
        ? 1
        : 0
      : position === 'smallBlind'
        ? -1
        : position === 'bigBlind'
          ? -2
          : order.indexOf(position);
  const buttonSeat = wrap(heroSeat + buttonOffset, seatsCount);

  // Seats after the button are the blinds; the others are named by distance to the button.
  const positionOf = (seat: number): PokerPosition => {
    const fromButton = (seat - buttonSeat + seatsCount) % seatsCount;
    // In HU, the button is the SB; the only other seat is the BB.
    if (format === 'headsUp') {
      return fromButton === 0 ? 'button' : 'bigBlind';
    }
    if (fromButton === 1) {
      return 'smallBlind';
    }
    if (fromButton === 2) {
      return 'bigBlind';
    }
    const distance = (seatsCount - fromButton) % seatsCount;
    return order[Math.min(distance, order.length - 1)];
  };
  // Preflop action order: first seat after the big blind, …, button, small blind, big blind.
  const actsAt = (seat: number): number => {
    const fromButton = (seat - buttonSeat + seatsCount) % seatsCount;
    // In HU, the button (SB) acts first preflop, then the BB.
    if (format === 'headsUp') {
      return fromButton === 0 ? 0 : 1;
    }
    return fromButton >= 3 ? fromButton - 3 : seatsCount - 3 + fromButton;
  };
  return { seatsCount, heroSeat, buttonSeat, positionOf, actsAt };
}

/**
 * The table for a drill spot, the hero at seat 1 (drawn at the bottom), the blinds posted.
 * Opening drills: everyone before the hero has folded; other stacks vary a little so the table looks
 * like a real one (they play no part in the answer).
 * Defence drills: the shover is all-in, everyone else folded, every stack equal (the equilibrium's
 * assumption, so the table shows what the answer is computed for).
 */
export function spotTable(
  spot: DrillSpot,
  labels: { you: string },
  answer: DrillAnswer | null,
  bubbleText: string,
  shoveText?: string,
): TableView {
  const { seatsCount, heroSeat, buttonSeat, positionOf, actsAt } = tableLayout(
    spot.format,
    spot.position,
  );
  const heroTurn = actsAt(heroSeat);
  // In HU, the backend names the SB as 'smallBlind' but positionOf returns 'button' for that seat.
  const shoverNormalized =
    spot.shover && spot.format === 'headsUp' && spot.shover === 'smallBlind'
      ? ('button' as PokerPosition)
      : spot.shover;
  const shoverSeat = shoverNormalized
    ? Array.from({ length: seatsCount }, (_, i) => i + 1).find(
        (seat) => positionOf(seat) === shoverNormalized,
      )
    : undefined;

  const seats: TableSeat[] = Array.from({ length: seatsCount }, (_, i) => {
    const seatNumber = i + 1;
    const position = positionOf(seatNumber);
    const isHero = seatNumber === heroSeat;
    const isShover = seatNumber === shoverSeat;
    const folded = shoverSeat ? !isHero && !isShover : !isHero && actsAt(seatNumber) < heroTurn;
    // In HU, the button IS the SB and posts the small blind.
    const blind =
      position === 'smallBlind' || (spot.format === 'headsUp' && position === 'button')
        ? 0.5
        : position === 'bigBlind'
          ? 1
          : 0;
    const shove = spot.band === 'push';
    const raised = isHero && answer === 'raise' ? (shove ? spot.stackInBigBlinds : 2.2) : 0;
    const called = isHero && answer === 'call' ? spot.stackInBigBlinds : 0;
    const stackBb =
      isHero || shoverSeat
        ? spot.stackInBigBlinds
        : Math.max(8, spot.stackInBigBlinds * (0.6 + ((seatNumber * 37) % 9) / 10));
    const bet = isShover ? stackBb : Math.max(blind, raised, called);
    return {
      seatNumber,
      label: isHero ? labels.you : positionShort(position),
      sublabel: isHero ? positionShort(position) : '',
      isHero,
      out: false,
      stack: Math.round((stackBb - bet) * CHIPS_PER_BB),
      bet: Math.round(bet * CHIPS_PER_BB),
      cards: isHero ? (answer === 'fold' ? [] : spot.cards) : folded ? [] : [null, null],
      folded: folded || (isHero && answer === 'fold'),
      allIn: isShover || (isHero && (answer === 'call' || (answer === 'raise' && shove))),
      acting: isHero && answer === null,
      won: 0,
    };
  });

  return {
    dealKey: `${spot.hand}-${spot.position}-${spot.shover ?? ''}-${spot.cards.join('')}-${spot.stackInBigBlinds}`,
    maxSeats: seatsCount,
    heroSeat,
    buttonSeat,
    seats,
    board: [],
    pot: 0,
    bubble: answer
      ? {
          key: answer,
          seatNumber: heroSeat,
          text: bubbleText,
          kind: answer === 'fold' ? 'fold' : answer === 'call' ? 'call' : shoveKind(spot),
        }
      : shoverSeat
        ? { key: 'shove', seatNumber: shoverSeat, text: shoveText ?? '', kind: 'allIn' }
        : null,
    payouts: [],
  };
}

function shoveKind(spot: DrillSpot): string {
  return spot.band === 'push' ? 'allIn' : 'raise';
}

function wrap(seat: number, count: number): number {
  return ((((seat - 1) % count) + count) % count) + 1;
}
