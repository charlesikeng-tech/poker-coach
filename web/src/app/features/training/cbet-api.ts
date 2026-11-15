import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { OnboardingService } from '../../core/onboarding/onboarding.service';
import { TableFormat } from '../../shared/ui/format-toggle/format-toggle';
import { PokerPosition } from '../statistics/statistics-api';

// Mirrors backend/src/PokerCoach.Api/Training/CbetEndpoints.cs

export type BoardTexture = 'dry' | 'semiWet' | 'wet' | 'paired' | 'trips';
export type CbetDecision = 'bet' | 'check';
export type CbetSizing = 'small' | 'medium' | 'large';

/** Quiz on real c-bet hands: where the spot comes from and what the hero did. */
export interface RealCbetHand {
  readonly handId: string;
  readonly playedAt: string;
  readonly actual: 'check' | 'bet';
  /** Missed real c-bet spots left to fix, this one included. */
  readonly remaining: number;
}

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
  readonly real?: RealCbetHand | null;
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
  private readonly onboarding = inject(OnboardingService);

  spot(format: TableFormat = 'sixMax'): Promise<CbetSpot> {
    const params = new HttpParams().set('format', format);
    return firstValueFrom(this.http.get<CbetSpot>('/api/training/cbet/spot', { params }));
  }

  realSpot(format: TableFormat = 'sixMax'): Promise<CbetSpot> {
    const params = new HttpParams().set('format', format);
    return firstValueFrom(this.http.get<CbetSpot>('/api/training/cbet/real', { params }));
  }

  async answer(spot: CbetSpot, answer: CbetDecision): Promise<CbetResult> {
    const result = await firstValueFrom(
      this.http.post<CbetResult>('/api/training/cbet/answers', {
        format: spot.format,
        heroPosition: spot.heroPosition,
        callerPosition: spot.callerPosition,
        texture: spot.texture,
        isInPosition: spot.isInPosition,
        answer,
        sourceHandId: spot.real?.handId ?? null,
      }),
    );
    void this.onboarding.complete('tryDrill');
    return result;
  }
}
