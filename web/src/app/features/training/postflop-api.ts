import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { OnboardingService } from '../../core/onboarding/onboarding.service';
import { TableFormat } from '../../shared/ui/format-toggle/format-toggle';
import { PokerPosition } from '../statistics/statistics-api';

// Mirrors backend/src/PokerCoach.Api/Training/PostflopEndpoints.cs

export type PostflopStreet = 'turn' | 'river';
export type BarrelDecision = 'bet' | 'check';
export type CbetSizing = 'small' | 'medium' | 'large';
export type BoardTexture = 'dry' | 'semiWet' | 'wet' | 'paired' | 'trips';
export type TurnCardEffect = 'blank' | 'overcard' | 'drawCompletes' | 'pairsBoard' | 'bringsDraws';

/** Quiz on real barrel hands: where the spot comes from and what the hero did. */
export interface RealBarrelHand {
  readonly handId: string;
  readonly playedAt: string;
  readonly actual: 'check' | 'bet';
  /** Missed real barrel spots left to fix, this one included. */
  readonly remaining: number;
}

export interface PostflopSpot {
  readonly format: TableFormat;
  readonly street: PostflopStreet;
  readonly heroPosition: PokerPosition;
  readonly callerPosition: PokerPosition;
  readonly hand: string;
  readonly cards: readonly string[];
  readonly flop: readonly string[];
  readonly turn: string;
  readonly river: string | null;
  readonly flopTexture: string;
  readonly turnEffect: string;
  readonly riverEffect: string | null;
  readonly isInPosition: boolean;
  readonly recommendedSize: string;
  readonly referenceFrequency: number;
  readonly real?: RealBarrelHand | null;
}

export interface PostflopResult {
  readonly expected: BarrelDecision;
  readonly correct: boolean;
  readonly referenceFrequency: number;
  readonly recommendedSize: string;
}

export interface PostflopProgress {
  readonly attempts: number;
  readonly correct: number;
  readonly streak: number;
}

@Injectable({ providedIn: 'root' })
export class PostflopApi {
  private readonly http = inject(HttpClient);
  private readonly onboarding = inject(OnboardingService);

  spot(format: TableFormat, street: 'turn' | 'river' | 'any' = 'any'): Promise<PostflopSpot> {
    const params = new HttpParams().set('format', format).set('street', street);
    return firstValueFrom(this.http.get<PostflopSpot>('/api/training/postflop/spot', { params }));
  }

  realSpot(format: TableFormat = 'sixMax'): Promise<PostflopSpot> {
    const params = new HttpParams().set('format', format);
    return firstValueFrom(this.http.get<PostflopSpot>('/api/training/postflop/real', { params }));
  }

  async answer(spot: PostflopSpot, answer: BarrelDecision): Promise<PostflopResult> {
    const result = await firstValueFrom(
      this.http.post<PostflopResult>('/api/training/postflop/answers', {
        format: spot.format,
        street: spot.street,
        flopTexture: spot.flopTexture,
        turnEffect: spot.turnEffect,
        riverEffect: spot.riverEffect,
        isInPosition: spot.isInPosition,
        answer,
        sourceHandId: spot.real?.handId ?? null,
      }),
    );
    void this.onboarding.complete('tryDrill');
    return result;
  }

  progress(format: TableFormat): Promise<PostflopProgress> {
    return firstValueFrom(
      this.http.get<PostflopProgress>('/api/training/postflop/progress', {
        params: new HttpParams().set('format', format),
      }),
    );
  }
}
