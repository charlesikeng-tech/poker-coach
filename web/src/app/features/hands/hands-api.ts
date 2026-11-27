import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { PokerPosition } from '../statistics/statistics-api';

// Mirrors backend/src/PokerCoach.Api/Hands. Amounts are chips.

export type Street = 'preflop' | 'flop' | 'turn' | 'river';

export type ActionKind =
  'postAnte' | 'postSmallBlind' | 'postBigBlind' | 'fold' | 'check' | 'call' | 'bet' | 'raise';

export type PlayerType = 'nit' | 'tag' | 'lag' | 'callingStation' | 'maniac' | 'shark' | 'unknown';

export interface ReplaySeat {
  readonly seatNumber: number;
  /** Null for a seated player who was not dealt in. */
  readonly position: PokerPosition | null;
  readonly isHero: boolean;
  readonly isDealt: boolean;
  readonly stack: number;
  /** "Ah", "Tc"…; null when unknown (not the hero and not shown). */
  readonly cards: readonly string[] | null;
  /** Chips collected from the pot(s), uncalled bets included. */
  readonly collected: number;
  /** The opponent's screen name; null for the hero. */
  readonly opponentName: string | null;
  /** Archetype classification; null when fewer than 20 hands or for the hero. */
  readonly opponentType: PlayerType | null;
  /** Number of hands observed; null for the hero. */
  readonly opponentHands: number | null;
  /** Opponent profile ID for linking to the detail page; null for the hero. */
  readonly opponentId: string | null;
}

export interface ReplayAction {
  readonly street: Street;
  readonly seatNumber: number;
  readonly kind: ActionKind;
  /** Chips added to the pot by this action (a raise's increment, not its total). */
  readonly amount: number;
  readonly isAllIn: boolean;
}

export interface HandReplay {
  readonly handId: string;
  readonly tournamentId: string | null;
  readonly tournamentName: string | null;
  readonly startedAt: string;
  readonly level: number;
  readonly smallBlind: number;
  readonly bigBlind: number;
  readonly ante: number | null;
  readonly maxSeats: number;
  readonly buttonSeat: number;
  readonly seats: readonly ReplaySeat[];
  readonly actions: readonly ReplayAction[];
  readonly board: readonly string[];
  /** Position in the tournament, from 1. */
  readonly index: number;
  readonly handCount: number;
  readonly previousHandId: string | null;
  readonly nextHandId: string | null;
  /** Hero's preflop all-in equity (0–1) when computed; null otherwise. */
  readonly allInEquity: number | null;
}

export type CommentaryVerdict = 'well_played' | 'mistake' | 'variance' | 'standard' | 'routine';

export interface HandCommentary {
  readonly verdict: CommentaryVerdict;
  readonly analysis: string;
  readonly suggestion: string | null;
  readonly model: string;
  readonly createdAt: string;
}

export interface BookmarkSummary {
  readonly handId: string;
  readonly note: string | null;
  readonly tags: string[] | null;
  readonly createdAt: string;
  readonly handStartedAt: string;
  readonly tournamentName: string | null;
  readonly heroCards: string | null;
  readonly smallBlind: number;
  readonly bigBlind: number;
  readonly maxSeats: number;
}

export interface BookmarkListResponse {
  readonly items: readonly BookmarkSummary[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

@Injectable({ providedIn: 'root' })
export class HandsApi {
  private readonly http = inject(HttpClient);

  get(id: string): Promise<HandReplay> {
    return firstValueFrom(this.http.get<HandReplay>(`/api/hands/${encodeURIComponent(id)}`));
  }

  getCommentary(id: string, language: string): Promise<HandCommentary> {
    return firstValueFrom(
      this.http.get<HandCommentary>(`/api/hands/${encodeURIComponent(id)}/commentary`, {
        params: new HttpParams().set('language', language),
      }),
    );
  }

  generateCommentary(id: string, language: string): Promise<HandCommentary> {
    return firstValueFrom(
      this.http.post<HandCommentary>(`/api/hands/${encodeURIComponent(id)}/commentary`, {
        language,
      }),
    );
  }

  getBookmarkStatus(id: string): Promise<{ bookmarked: boolean }> {
    return firstValueFrom(
      this.http.get<{ bookmarked: boolean }>(`/api/hands/${encodeURIComponent(id)}/bookmark`),
    );
  }

  addBookmark(id: string, note?: string, tags?: string[]): Promise<{ bookmarked: boolean }> {
    return firstValueFrom(
      this.http.put<{ bookmarked: boolean }>(`/api/hands/${encodeURIComponent(id)}/bookmark`, {
        note: note ?? null,
        tags: tags ?? null,
      }),
    );
  }

  removeBookmark(id: string): Promise<{ bookmarked: boolean }> {
    return firstValueFrom(
      this.http.delete<{ bookmarked: boolean }>(`/api/hands/${encodeURIComponent(id)}/bookmark`),
    );
  }

  listBookmarks(page = 1, pageSize = 20, tag?: string): Promise<BookmarkListResponse> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (tag) params = params.set('tag', tag);
    return firstValueFrom(this.http.get<BookmarkListResponse>('/api/bookmarks', { params }));
  }

  getExportUrl(tag?: string): string {
    let url = '/api/bookmarks/export';
    if (tag) url += `?tag=${encodeURIComponent(tag)}`;
    return url;
  }
}
