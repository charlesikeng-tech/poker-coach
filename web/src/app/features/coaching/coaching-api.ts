import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { OnboardingService } from '../../core/onboarding/onboarding.service';
import { LeakStat } from '../leaks/leaks-api';
import { PriorityStatus } from '../progress/progress-api';
import { GameType, PokerPosition } from '../statistics/statistics-api';

// Mirrors backend/src/PokerCoach.Api/Coaching (ADR-0012). Figures are NutsIQ's; texts are AI-written.

export type MomentVerdict = 'wellPlayed' | 'mistake' | 'variance' | 'standard';

export interface DebriefMoment {
  readonly ref: string;
  readonly handId: string;
  readonly level: number;
  readonly position: PokerPosition | null;
  readonly heroCards: string | null;
  readonly stackInBigBlinds: number;
  readonly netBigBlinds: number;
  readonly stackShare: number;
  readonly stage: 'preflop' | 'postflop' | 'showdown';
  readonly allInEquity: number | null;
  /** The coach's read; null when the coach did not comment this moment. */
  readonly verdict: MomentVerdict | null;
  readonly note: string | null;
}

export interface Debrief {
  readonly headline: string;
  readonly story: string;
  readonly moments: readonly DebriefMoment[];
  readonly strengths: readonly string[];
  readonly workOn: readonly string[];
  /** The tournament's facts changed since it was written. */
  readonly stale: boolean;
  readonly model: string;
  readonly createdAt: string;
}

export interface ReviewedPriority {
  readonly ref: string;
  readonly stat: LeakStat;
  readonly position: PokerPosition | null;
  readonly direction: 'tooLow' | 'tooHigh';
  readonly status: PriorityStatus;
  readonly rate: number | null;
  readonly opportunities: number;
  readonly baselineRate: number;
  readonly min: number;
  readonly max: number;
  readonly note: string | null;
}

export interface WeekReview {
  readonly weekStart: string;
  /** False: a mid-week check. */
  readonly weekOver: boolean;
  readonly headline: string;
  readonly summary: string;
  readonly priorities: readonly ReviewedPriority[];
  readonly nextSteps: readonly string[];
  readonly stale: boolean;
  readonly model: string;
  readonly createdAt: string;
}

export interface CashDebriefMoment {
  readonly ref: string;
  readonly handId: string;
  readonly bigBlind: number;
  readonly position: PokerPosition | null;
  readonly heroCards: string | null;
  readonly stackInBigBlinds: number;
  readonly netBigBlinds: number;
  readonly verdict: MomentVerdict | null;
  readonly note: string | null;
}

export interface CashDebrief {
  readonly day: string;
  readonly headline: string;
  readonly story: string;
  readonly moments: readonly CashDebriefMoment[];
  readonly strengths: readonly string[];
  readonly workOn: readonly string[];
  readonly stale: boolean;
  readonly model: string;
  readonly createdAt: string;
}

export interface SpinDebriefMoment {
  readonly ref: string;
  readonly handId: string;
  readonly tournamentId: string;
  readonly position: PokerPosition | null;
  readonly heroCards: string | null;
  readonly stackInBigBlinds: number;
  readonly netBigBlinds: number;
  readonly verdict: MomentVerdict | null;
  readonly note: string | null;
}

export interface SpinDebrief {
  readonly headline: string;
  readonly story: string;
  readonly moments: readonly SpinDebriefMoment[];
  readonly strengths: readonly string[];
  readonly workOn: readonly string[];
  readonly stale: boolean;
  readonly model: string;
  readonly createdAt: string;
}

export interface MonthlyReport {
  readonly month: string;
  readonly headline: string;
  readonly summary: string;
  readonly progress: readonly string[];
  readonly weakPoints: readonly string[];
  readonly nextMonth: readonly string[];
  readonly hands: number;
  readonly tournaments: number;
  readonly profit: number;
  readonly roi: number | null;
  readonly cashHands: number;
  readonly cashBbPer100: number | null;
  readonly leakCount: number;
  readonly drillAttempts: number;
  readonly drillCorrect: number;
  readonly stale: boolean;
  readonly model: string;
  readonly createdAt: string;
}

export interface TournamentSelection {
  readonly headline: string;
  readonly summary: string;
  readonly strengths: readonly string[];
  readonly avoid: readonly string[];
  readonly recommendations: readonly string[];
  readonly stale: boolean;
  readonly model: string;
  readonly createdAt: string;
}

export interface StrategyPlanBand {
  readonly band: string;
  readonly approach: 'gto' | 'exploitative' | 'mixed';
  readonly rationale: string;
  readonly adjustments: readonly string[];
  readonly priorityLeak: string | null;
}

export interface StrategyPlan {
  readonly headline: string;
  readonly overview: string;
  readonly bands: readonly StrategyPlanBand[];
  readonly progression: string;
  readonly keyFocus: readonly string[];
  readonly stale: boolean;
  readonly model: string;
  readonly createdAt: string;
}

export interface PhaseAdvice {
  readonly phase: 'early' | 'middle' | 'late';
  readonly stackContext: string;
  readonly headline: string;
  readonly instructions: readonly string[];
  readonly leaksCited: readonly string[];
  readonly rangeAdvice: string | null;
}

export interface PhaseStrategy {
  readonly title: string;
  readonly phases: readonly PhaseAdvice[];
  readonly summary: string;
  readonly stale: boolean;
  readonly model: string;
  readonly createdAt: string;
}

export type PlayerArchetype = 'nit' | 'tag' | 'lag' | 'calling_station' | 'maniac' | 'shark';

export interface PlayerProfile {
  readonly archetype: PlayerArchetype;
  readonly title: string;
  readonly description: string;
  readonly strengths: readonly string[];
  readonly weaknesses: readonly string[];
  readonly advice: string;
  readonly stale: boolean;
  readonly model: string;
  readonly createdAt: string;
}

/** Error codes the coach panels explain; anything else is shown as a generic failure. */
const COACH_ERRORS = new Set([
  'HANDS_PENDING',
  'NOT_ENOUGH_HANDS',
  'TOURNAMENT_NOT_FOUND',
  'WEEK_NOT_FOUND',
  'CASH_SESSION_NOT_FOUND',
  'MONTHLY_REPORT_NOT_FOUND',
  'MONTH_NOT_FOUND',
  'COACHING_DAILY_LIMIT',
  'PLAN_REQUIRED',
  'PLAN_LIMIT_REACHED',
  'COACHING_BUDGET_EXHAUSTED',
  'COACHING_UNAVAILABLE',
  'COACHING_FAILED',
]);

/** The machine-readable code of a coach error, or 'network' / 'unknown'. */
export function coachErrorCode(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    const code = (error.error as { code?: unknown } | null)?.code;
    if (typeof code === 'string' && COACH_ERRORS.has(code)) {
      return code;
    }
    return error.status === 0 ? 'network' : 'unknown';
  }
  return 'unknown';
}

/** True when the server answered that nothing is written yet (a normal state, not an error). */
export function notWrittenYet(error: unknown): boolean {
  if (!(error instanceof HttpErrorResponse) || error.status !== 404) {
    return false;
  }
  const code = (error.error as { code?: unknown } | null)?.code;
  return (
    code === 'DEBRIEF_NOT_FOUND' ||
    code === 'REVIEW_NOT_FOUND' ||
    code === 'CASH_DEBRIEF_NOT_FOUND' ||
    code === 'MONTHLY_REPORT_NOT_FOUND' ||
    code === 'TOURNAMENT_SELECTION_NOT_FOUND' ||
    code === 'STRATEGY_PLAN_NOT_FOUND' ||
    code === 'PHASE_STRATEGY_NOT_FOUND' ||
    code === 'PLAYER_PROFILE_NOT_FOUND' ||
    code === 'SPIN_DEBRIEF_NOT_FOUND'
  );
}

export interface CoachingQaResponse {
  readonly answer: string;
  readonly model: string;
  readonly createdAt: string;
}

@Injectable({ providedIn: 'root' })
export class CoachingApi {
  private readonly http = inject(HttpClient);
  private readonly onboarding = inject(OnboardingService);

  /** The stored debrief (free); 404 DEBRIEF_NOT_FOUND when none is written yet. */
  debrief(tournamentId: string, language: string): Promise<Debrief> {
    return firstValueFrom(
      this.http.get<Debrief>(`/api/tournaments/${tournamentId}/debrief`, {
        params: new HttpParams().set('language', language),
      }),
    );
  }

  /** Writes the debrief (a paid model call), unless the stored one is up to date. */
  async writeDebrief(tournamentId: string, language: string): Promise<Debrief> {
    const result = await firstValueFrom(
      this.http.post<Debrief>(`/api/tournaments/${tournamentId}/debrief`, { language }),
    );
    void this.onboarding.complete('getCoaching');
    return result;
  }

  cashDebrief(day: string, language: string): Promise<CashDebrief> {
    return firstValueFrom(
      this.http.get<CashDebrief>('/api/cash/debrief', {
        params: new HttpParams().set('day', day).set('language', language),
      }),
    );
  }

  async writeCashDebrief(day: string, language: string): Promise<CashDebrief> {
    const result = await firstValueFrom(
      this.http.post<CashDebrief>('/api/cash/debrief', { day, language }),
    );
    void this.onboarding.complete('getCoaching');
    return result;
  }

  spinDebrief(sessionId: string, language: string): Promise<SpinDebrief> {
    return firstValueFrom(
      this.http.get<SpinDebrief>(`/api/spin-sessions/${sessionId}/debrief`, {
        params: new HttpParams().set('language', language),
      }),
    );
  }

  async writeSpinDebrief(sessionId: string, language: string): Promise<SpinDebrief> {
    const result = await firstValueFrom(
      this.http.post<SpinDebrief>(`/api/spin-sessions/${sessionId}/debrief`, { language }),
    );
    void this.onboarding.complete('getCoaching');
    return result;
  }

  review(week: string, language: string, gameType: GameType = 'tournament'): Promise<WeekReview> {
    let params = new HttpParams().set('week', week).set('language', language);
    if (gameType !== 'tournament') {
      params = params.set('gameType', gameType);
    }
    return firstValueFrom(this.http.get<WeekReview>('/api/progress/review', { params }));
  }

  writeReview(
    week: string,
    language: string,
    gameType: GameType = 'tournament',
  ): Promise<WeekReview> {
    return firstValueFrom(
      this.http.post<WeekReview>('/api/progress/review', {
        week,
        language,
        ...(gameType !== 'tournament' ? { gameType } : {}),
      }),
    );
  }

  monthlyReport(month: string, language: string): Promise<MonthlyReport> {
    return firstValueFrom(
      this.http.get<MonthlyReport>('/api/progress/monthly-report', {
        params: new HttpParams().set('month', month).set('language', language),
      }),
    );
  }

  writeMonthlyReport(month: string, language: string): Promise<MonthlyReport> {
    return firstValueFrom(
      this.http.post<MonthlyReport>('/api/progress/monthly-report', { month, language }),
    );
  }

  tournamentSelection(language: string): Promise<TournamentSelection> {
    return firstValueFrom(
      this.http.get<TournamentSelection>('/api/coaching/tournament-selection', {
        params: new HttpParams().set('language', language),
      }),
    );
  }

  writeTournamentSelection(language: string): Promise<TournamentSelection> {
    return firstValueFrom(
      this.http.post<TournamentSelection>('/api/coaching/tournament-selection', { language }),
    );
  }

  phaseStrategy(language: string): Promise<PhaseStrategy> {
    return firstValueFrom(
      this.http.get<PhaseStrategy>('/api/coaching/phase-strategy', {
        params: new HttpParams().set('language', language),
      }),
    );
  }

  writePhaseStrategy(language: string): Promise<PhaseStrategy> {
    return firstValueFrom(
      this.http.post<PhaseStrategy>('/api/coaching/phase-strategy', { language }),
    );
  }

  strategyPlan(language: string, gameType: GameType = 'tournament'): Promise<StrategyPlan> {
    let params = new HttpParams().set('language', language);
    if (gameType !== 'tournament') {
      params = params.set('gameType', gameType);
    }
    return firstValueFrom(this.http.get<StrategyPlan>('/api/coaching/strategy-plan', { params }));
  }

  writeStrategyPlan(language: string, gameType: GameType = 'tournament'): Promise<StrategyPlan> {
    return firstValueFrom(
      this.http.post<StrategyPlan>('/api/coaching/strategy-plan', {
        language,
        ...(gameType !== 'tournament' ? { gameType } : {}),
      }),
    );
  }

  playerProfile(language: string, gameType: GameType = 'tournament'): Promise<PlayerProfile> {
    let params = new HttpParams().set('language', language);
    if (gameType !== 'tournament') {
      params = params.set('gameType', gameType);
    }
    return firstValueFrom(this.http.get<PlayerProfile>('/api/statistics/profile', { params }));
  }

  writePlayerProfile(language: string, gameType: GameType = 'tournament'): Promise<PlayerProfile> {
    return firstValueFrom(
      this.http.post<PlayerProfile>('/api/statistics/profile', {
        language,
        ...(gameType !== 'tournament' ? { gameType } : {}),
      }),
    );
  }

  /** Stateless Q&A: ask a follow-up question about an existing coaching report. Costs 2 credits. */
  askQuestion(
    reportContext: string,
    reportKind: string,
    question: string,
    language: string,
    format?: string,
  ): Promise<CoachingQaResponse> {
    return firstValueFrom(
      this.http.post<CoachingQaResponse>('/api/coaching/qa', {
        reportContext,
        reportKind,
        question,
        language,
        ...(format ? { format } : {}),
      }),
    );
  }

  /**
   * Streaming Q&A: yields SSE events as the coach answers. Costs 2 credits.
   * Events: {type: "thinking", text}, {type: "thinking_done", durationMs},
   *         {type: "delta", text}, {type: "done", answer, model, usage}, {type: "error", message}.
   */
  async *askQuestionStream(
    reportContext: string,
    reportKind: string,
    question: string,
    language: string,
    format?: string,
  ): AsyncGenerator<CoachingStreamEvent> {
    const xsrf = document.cookie
      .split('; ')
      .find((c) => c.startsWith('XSRF-TOKEN='))
      ?.split('=')[1];
    const headers: Record<string, string> = { 'Content-Type': 'application/json' };
    if (xsrf) {
      headers['X-XSRF-TOKEN'] = decodeURIComponent(xsrf);
    }

    const response = await fetch('/api/coaching/qa/stream', {
      method: 'POST',
      headers,
      credentials: 'same-origin',
      body: JSON.stringify({
        reportContext,
        reportKind,
        question,
        language,
        ...(format ? { format } : {}),
      }),
    });

    if (!response.ok || !response.body) {
      throw new Error(`Stream failed: ${response.status}`);
    }

    const reader = response.body.getReader();
    const decoder = new TextDecoder();
    let buffer = '';

    try {
      for (;;) {
        const { done, value } = await reader.read();
        if (done) break;

        buffer += decoder.decode(value, { stream: true });

        const lines = buffer.split('\n\n');
        buffer = lines.pop() ?? '';

        for (const line of lines) {
          const trimmed = line.trim();
          if (!trimmed.startsWith('data: ')) continue;
          try {
            yield JSON.parse(trimmed.slice(6)) as CoachingStreamEvent;
          } catch {
            // Skip malformed SSE lines.
          }
        }
      }
    } finally {
      reader.releaseLock();
    }
  }
}

export interface CoachingStreamEvent {
  readonly type: 'thinking' | 'thinking_done' | 'delta' | 'done' | 'error';
  readonly text?: string;
  readonly durationMs?: number;
  readonly answer?: string;
  readonly model?: string;
  readonly usage?: { readonly inputTokens: number; readonly outputTokens: number };
  readonly message?: string;
}
