import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

// Mirrors backend/src/PokerCoach.Api/Tournaments/VarianceEndpoints.cs

export interface VarianceStats {
  readonly sample: number;
  readonly meanRoiPercent: number;
  readonly stdDevPerTournament: number;
  readonly breakevenTournaments: number;
  readonly profitProbability500: number;
}

@Injectable({ providedIn: 'root' })
export class VarianceApi {
  private readonly http = inject(HttpClient);

  get(): Promise<VarianceStats> {
    return firstValueFrom(this.http.get<VarianceStats>('/api/tournaments/variance'));
  }
}
