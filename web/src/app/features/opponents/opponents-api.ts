import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type PlayerType = 'unknown' | 'nit' | 'tag' | 'lag' | 'callingStation' | 'maniac' | 'shark';

export interface OpponentListItem {
  readonly id: string;
  readonly opponentName: string;
  readonly room: string;
  readonly screenName: string;
  readonly hands: number;
  readonly type: PlayerType;
  readonly vpipRate: number;
  readonly pfrRate: number;
  readonly threeBetRate: number;
  readonly note: string | null;
  readonly tags: readonly string[];
  readonly firstSeenAt: string;
  readonly lastSeenAt: string;
}

export interface OpponentListResult {
  readonly items: readonly OpponentListItem[];
  readonly totalCount: number;
}

export interface OpponentStats {
  readonly hands: number;
  readonly vpipRate: number;
  readonly pfrRate: number;
  readonly rfiRate: number | null;
  readonly stealRate: number | null;
  readonly threeBetRate: number;
  readonly foldToThreeBetRate: number | null;
  readonly cbetFlopRate: number | null;
  readonly foldToCbetFlopRate: number | null;
  readonly aggressionFrequency: number;
  readonly wtsdRate: number;
  readonly wsdRate: number | null;
  readonly squeezeRate: number | null;
  readonly cbetTurnRate: number | null;
  readonly foldToCbetTurnRate: number | null;
  readonly checkRaiseFlopRate: number | null;
  readonly donkBetFlopRate: number | null;
  readonly probeBetTurnRate: number | null;
}

export type ClassificationConfidence = 'none' | 'low' | 'medium' | 'high';
export type TableFormat = 'headsUp' | 'superShortHanded' | 'sixMax' | 'fullRing';

export interface OpponentDetail {
  readonly id: string;
  readonly opponentName: string;
  readonly room: string;
  readonly screenName: string;
  readonly stats: OpponentStats;
  readonly type: PlayerType;
  readonly confidence: ClassificationConfidence;
  readonly note: string | null;
  readonly tags: readonly string[];
  readonly firstSeenAt: string;
  readonly lastSeenAt: string;
  readonly distinctTournaments: number;
  readonly predominantFormat: TableFormat | null;
}

export interface ExploitTip {
  readonly key: string;
  readonly category: string;
}

export interface ExploitResponse {
  readonly playerType: PlayerType;
  readonly valueBetSizing: string;
  readonly bluffFrequency: string;
  readonly tips: readonly ExploitTip[];
}

export interface OpponentAdjustment {
  readonly spot: string;
  readonly action: string;
  readonly why: string;
}

export interface OpponentCoachingResponse {
  readonly summary: string;
  readonly adjustments: readonly OpponentAdjustment[];
  readonly keyTips: readonly string[];
  readonly stale: boolean;
  readonly model: string;
  readonly createdAt: string;
}

// --- HUD opponents ---

export interface HudOpponentListItem {
  readonly opponentName: string;
  readonly hands: number;
  readonly type: PlayerType;
  readonly vpipRate: number;
  readonly pfrRate: number;
  readonly threeBetRate: number;
  readonly syncedAt: string;
}

export interface HudOpponentListResult {
  readonly items: readonly HudOpponentListItem[];
  readonly totalCount: number;
}

export interface HudOpponentDetail {
  readonly opponentName: string;
  readonly stats: OpponentStats;
  readonly type: PlayerType;
  readonly confidence: ClassificationConfidence;
  readonly syncedAt: string;
}

export type OpponentSort = 'hands' | 'name' | 'lastSeen' | 'vpip';

export interface OpponentQuery {
  readonly search?: string;
  readonly sort?: OpponentSort;
  readonly desc?: boolean;
  readonly page: number;
  readonly pageSize: number;
}

@Injectable({ providedIn: 'root' })
export class OpponentsApi {
  private readonly http = inject(HttpClient);

  list(query: OpponentQuery): Promise<OpponentListResult> {
    let params = new HttpParams().set('page', query.page).set('pageSize', query.pageSize);
    if (query.search) {
      params = params.set('search', query.search);
    }
    if (query.sort) {
      params = params.set('sort', query.sort);
    }
    if (query.desc !== undefined) {
      params = params.set('desc', query.desc);
    }
    return firstValueFrom(this.http.get<OpponentListResult>('/api/opponents', { params }));
  }

  get(id: string): Promise<OpponentDetail> {
    return firstValueFrom(
      this.http.get<OpponentDetail>(`/api/opponents/${encodeURIComponent(id)}`),
    );
  }

  setNote(id: string, text: string | null): Promise<void> {
    return firstValueFrom(
      this.http.put<void>(`/api/opponents/${encodeURIComponent(id)}/note`, { text }),
    );
  }

  clearNote(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`/api/opponents/${encodeURIComponent(id)}/note`));
  }

  setTags(id: string, tags: readonly string[]): Promise<void> {
    return firstValueFrom(
      this.http.put<void>(`/api/opponents/${encodeURIComponent(id)}/tags`, { tags }),
    );
  }

  getExploit(id: string): Promise<ExploitResponse> {
    return firstValueFrom(
      this.http.get<ExploitResponse>(`/api/opponents/${encodeURIComponent(id)}/exploit`),
    );
  }

  getCoaching(id: string): Promise<OpponentCoachingResponse> {
    return firstValueFrom(
      this.http.get<OpponentCoachingResponse>(`/api/opponents/${encodeURIComponent(id)}/coaching`),
    );
  }

  generateCoaching(id: string): Promise<OpponentCoachingResponse> {
    return firstValueFrom(
      this.http.post<OpponentCoachingResponse>(
        `/api/opponents/${encodeURIComponent(id)}/coaching`,
        {},
      ),
    );
  }

  // --- HUD opponents ---

  hudList(query: {
    search?: string;
    page: number;
    pageSize: number;
  }): Promise<HudOpponentListResult> {
    let params = new HttpParams().set('page', query.page).set('pageSize', query.pageSize);
    if (query.search) {
      params = params.set('search', query.search);
    }
    return firstValueFrom(this.http.get<HudOpponentListResult>('/api/hud/opponents', { params }));
  }

  hudGet(name: string): Promise<HudOpponentDetail> {
    return firstValueFrom(
      this.http.get<HudOpponentDetail>(`/api/hud/opponents/${encodeURIComponent(name)}`),
    );
  }
}
