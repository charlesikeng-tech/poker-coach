import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { TableFormat } from '../../shared/ui/format-toggle/format-toggle';
import { PokerPosition } from '../statistics/statistics-api';

// Mirrors backend/src/PokerCoach.Api/Training/CbetEndpoints.cs

export type BoardTexture = 'dry' | 'semiWet' | 'wet' | 'paired' | 'trips';
export type CbetDecision = 'bet' | 'check';
export type CbetSizing = 'small' | 'medium' | 'large';

export interface CbetSpot {
  readonly format: TableFormat;
  readonly heroPosition: PokerPosition;
  readonly callerPosition: PokerPosition;
  readonly hand: string;
  readonly cards: readonly string[];
  readonly flop: readonly string[];
  readonly texture: string;
  readonly isInPosition: boolean;
  readonly recommendedSize: string;
}

export interface CbetResult {
  readonly expected: CbetDecision;
  readonly correct: boolean;
  readonly referenceFrequency: number;
  readonly recommendedSize: string;
}

@Injectable({ providedIn: 'root' })
export class CbetApi {
  private readonly http = inject(HttpClient);

  spot(format: TableFormat = 'sixMax'): Promise<CbetSpot> {
    const params = new HttpParams().set('format', format);
    return firstValueFrom(this.http.get<CbetSpot>('/api/training/cbet/spot', { params }));
  }

  answer(spot: CbetSpot, answer: CbetDecision): Promise<CbetResult> {
    return firstValueFrom(
      this.http.post<CbetResult>('/api/training/cbet/answers', {
        format: spot.format,
        heroPosition: spot.heroPosition,
        callerPosition: spot.callerPosition,
        texture: spot.texture,
        isInPosition: spot.isInPosition,
        answer,
      }),
    );
  }
}
