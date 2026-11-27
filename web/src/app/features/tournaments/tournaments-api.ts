import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { TiltAnalysis } from '../cash-sessions/cash-sessions-api';
import { PokerPosition, StatLine } from '../statistics/statistics-api';

// Mirrors backend/src/PokerCoach.Api/Tournaments. Amounts are null unless result.status is 'known'.

export type TournamentResultStatus = 'known' | 'missingSummary' | 'incomplete';

export interface TournamentResult {
  readonly status: TournamentResultStatus;
  readonly entries: number | null;
  readonly totalBuyIn: number | null;
  readonly prizeWinnings: number | null;
  readonly bountyWinnings: number | null;
  readonly profit: number | null;
}

export type CoverageStatus = 'noHands' | 'complete' | 'partial';

/** How much of the tournament the imported hands cover; null while it is being computed. */
export interface TournamentCoverage {
  readonly status: CoverageStatus;
  readonly handCount: number;
  readonly firstLevel: number | null;
  readonly lastLevel: number | null;
  readonly missingHands: number;
  readonly stackBreaks: number;
  readonly entriesSeen: number;
  /** null: cannot be told (late registration or no summary). */
  readonly startMissing: boolean | null;
  readonly endSeen: boolean;
}

export interface Tournament {
  readonly id: string;
  readonly name: string;
  readonly startedAt: string | null;
  readonly currency: string | null;
  readonly buyIn: number | null;
  readonly registeredPlayers: number | null;
  readonly finishPosition: number | null;
  readonly handCount: number;
  readonly result: TournamentResult;
  readonly room: string;
  readonly coverage: TournamentCoverage | null;
}

/** Money and rates cover tournaments with a known result only. Rates are ratios (0.12 = 12 %). */
export interface PerformanceFigures {
  readonly tournaments: number;
  readonly tournamentsWithResult: number;
  readonly entries: number;
  readonly paidEntries: number;
  readonly buyIns: number;
  readonly winnings: number;
  readonly profit: number;
  readonly roi: number | null;
  readonly roiLow: number | null;
  readonly roiHigh: number | null;
  readonly itmRate: number | null;
  /** Sum of prize winnings across known results. */
  readonly prizeWinnings: number;
  /** Sum of bounty winnings across known results. */
  readonly bountyWinnings: number;
  /** Sum of fees; null when the breakdown is unavailable for some results. */
  readonly fees: number | null;
  /** Sum of bounty buy-ins (0 when the player only plays non-KO). */
  readonly bountyBuyIns: number;
  /** Sum of prize-pool buy-ins; null when the breakdown is unavailable for some results. */
  readonly prizePoolBuyIns: number | null;
  /** Sum of rebuy and add-on costs. */
  readonly rebuysCost: number;
}

export interface TournamentPage {
  readonly items: readonly Tournament[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
  readonly totals: PerformanceFigures;
}

export interface TournamentQuery {
  readonly from?: string;
  readonly minBuyIn?: number;
  readonly maxBuyIn?: number;
  readonly page: number;
  readonly pageSize: number;
  /** Part of the tournament name, case-insensitive. */
  readonly search?: string;
  /** "sng" or "mtt" to restrict to one format family. */
  readonly mode?: string;
  /** "known" for results only, "missing" for tournaments without a result. */
  readonly status?: string;
}

/** Hero's chips at the start of a hand. */
export interface StackPoint {
  readonly index: number;
  readonly startedAt: string;
  readonly level: number;
  readonly stack: number;
  readonly stackInBigBlinds: number;
  /** 1-based entry number; null until the entry-attribution backfill has run. */
  readonly entryNumber: number | null;
}

/** Where the hand was decided for the hero, from measured facts. */
export type KeyMomentStage = 'preflop' | 'postflop' | 'showdown';

export interface KeyMoment {
  readonly index: number;
  readonly handId: string;
  readonly startedAt: string;
  readonly level: number;
  readonly position: PokerPosition | null;
  readonly heroCards: string | null;
  readonly stackInBigBlinds: number;
  readonly netChips: number;
  readonly netBigBlinds: number;
  /** Net chips over the starting stack: 1 = double-up, -1 = bust. */
  readonly stackShare: number;
  readonly stage: KeyMomentStage;
}

export interface TournamentDetail {
  readonly tournament: Tournament;
  readonly type: string | null;
  readonly speed: string | null;
  readonly mode: string | null;
  readonly handsDurationMinutes: number | null;
  readonly stack: readonly StackPoint[];
  readonly keyMoments: readonly KeyMoment[];
  /** This tournament only: descriptive, too few hands to judge a leak. */
  readonly stats: StatLine;
  readonly pendingHands: number;
  /** The first hand of the tournament, for direct replay; null when no hands exist. */
  readonly firstHandId: string | null;
}

// Scouting report types

export type PlayerType = 'unknown' | 'nit' | 'tag' | 'lag' | 'callingStation' | 'maniac' | 'shark';
export type ClassificationConfidence = 'none' | 'low' | 'medium' | 'high';

export interface ScoutedOpponent {
  readonly id: string | null;
  readonly name: string;
  readonly hands: number;
  readonly type: PlayerType;
  readonly confidence: ClassificationConfidence;
  readonly vpipRate: number;
  readonly pfrRate: number;
  readonly aggressionFrequency: number;
  readonly cbetFlopRate: number | null;
  readonly threeBetRate: number;
  readonly wtsdRate: number;
}

export interface TableComposition {
  readonly total: number;
  readonly nit: number;
  readonly tag: number;
  readonly lag: number;
  readonly callingStation: number;
  readonly maniac: number;
  readonly shark: number;
  readonly unknown: number;
}

export interface ScoutingReport {
  readonly opponents: readonly ScoutedOpponent[];
  readonly composition: TableComposition;
}

@Injectable({ providedIn: 'root' })
export class TournamentsApi {
  private readonly http = inject(HttpClient);

  list(query: TournamentQuery): Promise<TournamentPage> {
    let params = new HttpParams().set('page', query.page).set('pageSize', query.pageSize);
    if (query.from) {
      params = params.set('from', query.from);
    }
    if (query.minBuyIn !== undefined) {
      params = params.set('minBuyIn', query.minBuyIn);
    }
    if (query.maxBuyIn !== undefined) {
      params = params.set('maxBuyIn', query.maxBuyIn);
    }
    if (query.search) {
      params = params.set('search', query.search);
    }
    if (query.mode) {
      params = params.set('mode', query.mode);
    }
    if (query.status) {
      params = params.set('status', query.status);
    }
    return firstValueFrom(this.http.get<TournamentPage>('/api/tournaments', { params }));
  }

  get(id: string): Promise<TournamentDetail> {
    return firstValueFrom(
      this.http.get<TournamentDetail>(`/api/tournaments/${encodeURIComponent(id)}`),
    );
  }

  getTilt(id: string): Promise<TiltAnalysis> {
    return firstValueFrom(
      this.http.get<TiltAnalysis>(`/api/tournaments/${encodeURIComponent(id)}/tilt`),
    );
  }

  delete(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`/api/tournaments/${encodeURIComponent(id)}`));
  }

  getScouting(id: string): Promise<ScoutingReport> {
    return firstValueFrom(
      this.http.get<ScoutingReport>(`/api/tournaments/${encodeURIComponent(id)}/scouting`),
    );
  }
}
