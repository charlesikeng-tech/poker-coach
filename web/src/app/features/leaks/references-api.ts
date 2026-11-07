import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { TableFormat } from '../../shared/ui/format-toggle/format-toggle';
import { GameType, PokerPosition } from '../statistics/statistics-api';
import { LeakStat } from './leaks-api';

// Mirrors backend/src/PokerCoach.Api/Leaks/ReferenceEndpoints.cs.

export type StakesLevel = 'low' | 'mid' | 'high';

export interface ReferenceRangeDetail {
  readonly stat: LeakStat;
  readonly position: PokerPosition | null;
  readonly min: number;
  readonly max: number;
  readonly defaultMin: number;
  readonly defaultMax: number;
  readonly isCustom: boolean;
}

export interface SaveReferenceRequest {
  readonly stat: LeakStat;
  readonly position: PokerPosition | null;
  readonly gameType: GameType;
  readonly min: number;
  readonly max: number;
  /** Null targets all formats; a specific value creates a format-specific override. */
  readonly format?: TableFormat | null;
}

@Injectable({ providedIn: 'root' })
export class ReferencesApi {
  private readonly http = inject(HttpClient);

  get(
    gameType: GameType,
    stakesLevel: StakesLevel,
    format?: TableFormat | null,
  ): Promise<ReferenceRangeDetail[]> {
    let params = new HttpParams().set('gameType', gameType).set('stakesLevel', stakesLevel);
    if (format) {
      params = params.set('format', format);
    }
    return firstValueFrom(this.http.get<ReferenceRangeDetail[]>('/api/references', { params }));
  }

  save(request: SaveReferenceRequest): Promise<void> {
    return firstValueFrom(this.http.put('/api/references', request)).then(() => undefined);
  }

  delete(
    stat: LeakStat,
    position: PokerPosition | null,
    gameType: GameType,
    format?: TableFormat | null,
  ): Promise<void> {
    let params = new HttpParams()
      .set('stat', stat)
      .set('gameType', gameType)
      .set('position', position ?? '');
    if (format) {
      params = params.set('format', format);
    }
    return firstValueFrom(this.http.delete('/api/references', { params })).then(() => undefined);
  }

  resetAll(gameType: GameType): Promise<number> {
    const params = new HttpParams().set('gameType', gameType);
    return firstValueFrom(this.http.post<number>('/api/references/reset', null, { params }));
  }
}
