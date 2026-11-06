import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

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

@Injectable({ providedIn: 'root' })
export class SpinSessionsApi {
  private readonly http = inject(HttpClient);

  list(from?: string, page = 1, pageSize = 50): Promise<SpinSessionPage> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (from) {
      params = params.set('from', from);
    }
    return firstValueFrom(this.http.get<SpinSessionPage>('/api/spin-sessions', { params }));
  }
}
