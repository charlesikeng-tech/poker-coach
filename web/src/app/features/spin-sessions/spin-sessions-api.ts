import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { TiltAnalysis } from '../cash-sessions/cash-sessions-api';

export interface SpinSessionSummary {
  readonly id: string;
  readonly startedAt: string;
  readonly endedAt: string;
  readonly durationMinutes: number;
  readonly spinCount: number;
  readonly totalHands: number;
  readonly avgBuyIn: number | null;
  readonly currency: string | null;
  readonly netMoney: number;
  readonly roi: number | null;
  readonly itm: number | null;
  readonly tableSize: number | null;
  readonly room: string;
}

export interface SpinSessionPage {
  readonly items: readonly SpinSessionSummary[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface MultiplierTier {
  readonly multiplier: number;
  readonly count: number;
  readonly totalCost: number;
  readonly totalWinnings: number;
  readonly profit: number;
  readonly roi: number | null;
}

export interface SpinPerformanceStats {
  readonly totalSpins: number;
  readonly totalSessions: number;
  readonly totalHands: number;
  readonly totalBuyIns: number;
  readonly totalWinnings: number;
  readonly profit: number;
  readonly roi: number | null;
  readonly roiLow: number | null;
  readonly roiHigh: number | null;
  readonly itm: number | null;
  readonly avgBuyIn: number | null;
  readonly currency: string | null;
  readonly multiplierTiers: readonly MultiplierTier[];
}

@Injectable({ providedIn: 'root' })
export class SpinSessionsApi {
  private readonly http = inject(HttpClient);

  list(
    from?: string,
    page = 1,
    pageSize = 50,
    maxBuyIn?: number,
    minBuyIn?: number,
    tableSize?: number,
  ): Promise<SpinSessionPage> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (from) params = params.set('from', from);
    if (maxBuyIn !== undefined) params = params.set('maxBuyIn', maxBuyIn);
    if (minBuyIn !== undefined) params = params.set('minBuyIn', minBuyIn);
    if (tableSize !== undefined) params = params.set('tableSize', tableSize);
    return firstValueFrom(this.http.get<SpinSessionPage>('/api/spin-sessions', { params }));
  }

  getTilt(id: string): Promise<TiltAnalysis> {
    return firstValueFrom(
      this.http.get<TiltAnalysis>(`/api/spin-sessions/${encodeURIComponent(id)}/tilt`),
    );
  }

  getStats(
    from?: string,
    maxBuyIn?: number,
    minBuyIn?: number,
    tableSize?: number,
  ): Promise<SpinPerformanceStats> {
    let params = new HttpParams();
    if (from) params = params.set('from', from);
    if (maxBuyIn !== undefined) params = params.set('maxBuyIn', maxBuyIn);
    if (minBuyIn !== undefined) params = params.set('minBuyIn', minBuyIn);
    if (tableSize !== undefined) params = params.set('tableSize', tableSize);
    return firstValueFrom(
      this.http.get<SpinPerformanceStats>('/api/spin-sessions/stats', { params }),
    );
  }
}
