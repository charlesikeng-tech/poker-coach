import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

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
}

@Injectable({ providedIn: 'root' })
export class ReferencesApi {
  private readonly http = inject(HttpClient);

  get(gameType: GameType, stakesLevel: StakesLevel): Promise<ReferenceRangeDetail[]> {
    const params = new HttpParams().set('gameType', gameType).set('stakesLevel', stakesLevel);
    return firstValueFrom(this.http.get<ReferenceRangeDetail[]>('/api/references', { params }));
  }

  save(request: SaveReferenceRequest): Promise<void> {
    return firstValueFrom(this.http.put('/api/references', request)).then(() => undefined);
  }

  delete(stat: LeakStat, position: PokerPosition | null, gameType: GameType): Promise<void> {
    const params = new HttpParams()
      .set('stat', stat)
      .set('gameType', gameType)
      .set('position', position ?? '');
    return firstValueFrom(this.http.delete('/api/references', { params })).then(() => undefined);
  }

  resetAll(gameType: GameType): Promise<number> {
    const params = new HttpParams().set('gameType', gameType);
    return firstValueFrom(this.http.post<number>('/api/references/reset', null, { params }));
  }
}
