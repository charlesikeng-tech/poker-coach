import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

// Mirrors backend/src/PokerCoach.Api/Poker/BubbleFactorEndpoints.cs

export interface BubbleFactorRequest {
  readonly stacks: readonly number[];
  readonly payouts: readonly number[];
  readonly heroIndex: number;
}

export interface BubbleFactorResponse {
  readonly bubbleFactor: number;
  readonly icmEquityBefore: number;
  readonly icmEquityAfterWin: number;
  readonly icmEquityAfterLoss: number;
}

@Injectable({ providedIn: 'root' })
export class BubbleFactorApi {
  private readonly http = inject(HttpClient);

  calculate(request: BubbleFactorRequest): Promise<BubbleFactorResponse> {
    return firstValueFrom(
      this.http.post<BubbleFactorResponse>('/api/tools/bubble-factor', request),
    );
  }
}
