import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { TableFormat } from '../../shared/ui/format-toggle/format-toggle';
import { GameType, PokerPosition, TournamentSubFormat } from '../statistics/statistics-api';

// Mirrors backend/src/PokerCoach.Api/Leaks. Rates and ranges are ratios (0.22 = 22 %).

export type LeakStat =
  | 'vpip'
  | 'pfr'
  | 'vpipPfrGap'
  | 'rfi'
  | 'limp'
  | 'steal'
  | 'threeBet'
  | 'foldToThreeBet'
  | 'cbetFlop'
  | 'wentToShowdown'
  | 'wonAtShowdown'
  | 'foldToCbetFlop'
  | 'cbetTurn'
  | 'checkRaiseFlop'
  | 'wonWhenSawFlop'
  | 'postflopAggression'
  | 'foldToCbetTurn'
  | 'donkBetFlop'
  | 'probeBetTurn'
  | 'squeeze'
  | 'cbetRiver'
  | 'foldToCbetRiver'
  | 'cbetFlopSizing'
  | 'cbetTurnSizing'
  | 'cbetRiverSizing';

export interface Leak {
  readonly stat: LeakStat;
  readonly position: PokerPosition | null;
  readonly direction: 'tooLow' | 'tooHigh';
  /** confirmed: even the 95 % interval is outside the range; possible: to watch. */
  readonly confidence: 'confirmed' | 'possible';
  readonly rate: number;
  readonly made: number;
  readonly opportunities: number;
  readonly intervalLow: number;
  readonly intervalHigh: number;
  readonly range: { readonly min: number; readonly max: number };
  /** Rate change in percentage points (recent 30 days vs prior); null when insufficient data. */
  readonly trendPp?: number | null;
  /** True = improving (toward reference); false = worsening; null = stable or no data. */
  readonly improving?: boolean | null;
}

export type IcmPressure = 'none' | 'low' | 'medium' | 'high';

export interface IcmContext {
  readonly pressure: IcmPressure;
  readonly typicalBubbleFactor: number;
  readonly chipEvMultiplier: number;
  readonly description: string;
}

export interface LeakAnalysis {
  readonly leaks: readonly Leak[];
  readonly underSampled: readonly {
    readonly stat: LeakStat;
    readonly position: PokerPosition | null;
    readonly opportunities: number;
    readonly needed: number;
  }[];
  readonly hands: number;
  readonly tournaments: number;
  readonly completeTournaments: number;
  readonly pendingHands: number;
  readonly referenceVersion: number;
  /** Table format analysed; positions are named within it. */
  readonly format: TableFormat;
  readonly handsByFormat: Readonly<Record<TableFormat, number>>;
  /** Postflop leaks found but not in the account's offer (ADR-0016). */
  readonly lockedLeaks: number;
  /** ICM pressure context; null when not applicable (cash games, 6-max/FR MTTs). */
  readonly icmContext: IcmContext | null;
}

/** A hand the coach used as an example, labelled with our own data (ADR-0008). */
export interface ExampleHand {
  readonly ref: string;
  readonly handId: string;
  readonly startedAt: string;
  readonly level: number;
  readonly position: PokerPosition | null;
  readonly heroCards: string | null;
  readonly stackInBigBlinds: number;
  readonly note: string;
}

export interface ActionStep {
  readonly spot: string;
  readonly advice: string;
  readonly why: string;
}

/** AI-written text: always displayed as such, never as a measurement. */
export interface LeakExplanation {
  readonly summary: string;
  readonly whyItCosts: string;
  readonly actions: readonly ActionStep[];
  readonly hands: readonly ExampleHand[];
  readonly nextSessionFocus: string | null;
  readonly model: string;
  readonly createdAt: string;
}

@Injectable({ providedIn: 'root' })
export class LeaksApi {
  private readonly http = inject(HttpClient);

  get(
    from: string | undefined,
    format: TableFormat | null,
    gameType?: GameType,
    subFormat?: TournamentSubFormat,
  ): Promise<LeakAnalysis> {
    let params = from ? new HttpParams().set('from', from) : new HttpParams();
    if (format) {
      params = params.set('format', format);
    }
    if (gameType && gameType !== 'tournament') {
      params = params.set('gameType', gameType);
    }
    if (subFormat) {
      params = params.set('subFormat', subFormat);
    }
    return firstValueFrom(this.http.get<LeakAnalysis>('/api/leaks', { params }));
  }

  /** Returns the stored explanation when the leak has not changed; otherwise asks the coach. */
  explain(
    leak: Leak,
    format: TableFormat,
    from: string | undefined,
    language: string,
    gameType: GameType = 'tournament',
  ): Promise<LeakExplanation> {
    return firstValueFrom(
      this.http.post<LeakExplanation>('/api/leaks/explanations', {
        stat: leak.stat,
        position: leak.position,
        direction: leak.direction,
        format,
        from: from ?? null,
        language,
        gameType,
      }),
    );
  }
}
