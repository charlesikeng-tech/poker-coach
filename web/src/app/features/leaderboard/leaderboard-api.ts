import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface LeaderboardEntryResponse {
  readonly rank: number;
  readonly alias: string;
  readonly isYou: boolean;
  readonly drillAttempts: number;
  readonly drillCorrect: number;
  readonly accuracy: number;
}

export interface LeaderboardResponse {
  readonly entries: readonly LeaderboardEntryResponse[];
  readonly you: LeaderboardEntryResponse | null;
  readonly totalPlayers: number;
}

@Injectable({ providedIn: 'root' })
export class LeaderboardApi {
  private readonly http = inject(HttpClient);

  get(days?: number): Promise<LeaderboardResponse> {
    let params = new HttpParams();
    if (days !== undefined) {
      params = params.set('days', days);
    }
    return firstValueFrom(this.http.get<LeaderboardResponse>('/api/leaderboard', { params }));
  }
}
