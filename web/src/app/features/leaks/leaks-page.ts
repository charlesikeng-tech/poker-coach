import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { CircleAlert, CircleCheck, LoaderCircle, Lock, Shield, Sparkles, Upload, X } from 'lucide';

import { LanguageService } from '../../core/i18n/language.service';
import { formatInteger } from '../../shared/format/format';
import { Button } from '../../shared/ui/button/button';
import { FormatToggle, TableFormat } from '../../shared/ui/format-toggle/format-toggle';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { Icon } from '../../shared/ui/icon/icon';
import { PageHeader } from '../../shared/ui/page-header/page-header';
import { PERIOD_FILTERS, PeriodFilter, toQuery } from '../tournaments/filters';
import { GameType, TournamentSubFormat } from '../statistics/statistics-api';
import { GameTypeService } from '../../core/game-type/game-type.service';
import { HandReplayPage } from '../hands/hand-replay-page';
import { LeakCoachCache } from './leak-coach-cache';
import { ExampleHand, Leak, LeakAnalysis, LeakExplanation, LeakStat, LeaksApi } from './leaks-api';
import { LeakTrend } from './leak-trend';
import { RangeGauge } from './range-gauge';

type LoadState = 'loading' | 'ready' | 'error';

type CoachState =
  | { readonly status: 'loading' }
  | { readonly status: 'ready'; readonly explanation: LeakExplanation }
  | { readonly status: 'error'; readonly code: string };

const PENDING_REFRESH_MS = 5000;

@Component({
  selector: 'app-leaks-page',
  imports: [
    TranslocoDirective,
    FormatToggle,
    RouterLink,
    PageHeader,
    EmptyState,
    Button,
    Icon,
    Spotlight,
    RangeGauge,
    LeakTrend,
    HandReplayPage,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'page-enter', '(document:keydown)': 'onEscape($event)' },
  templateUrl: './leaks-page.html',
  styleUrl: './leaks-page.scss',
})
export class LeaksPage {
  private readonly api = inject(LeaksApi);
  private readonly language = inject(LanguageService);
  private readonly coachCache = inject(LeakCoachCache);

  protected readonly periods = PERIOD_FILTERS;
  protected readonly period = signal<PeriodFilter>('all');
  protected readonly gameTypeService = inject(GameTypeService);
  protected readonly subFormat = signal<TournamentSubFormat | null>(null);
  /** The player's choice; null lets the server pick the format he plays most. */
  private readonly formatChoice = signal<TableFormat | null>(null);
  protected readonly state = signal<LoadState>('loading');
  protected readonly analysis = signal<LeakAnalysis | null>(null);
  protected readonly icons = {
    CircleAlert,
    CircleCheck,
    LoaderCircle,
    Lock,
    Shield,
    Sparkles,
    Upload,
    X,
  };

  // Hand replay drawer — plain div overlay instead of <dialog> (top layer breaks CSS transitions).
  protected readonly drawerHandId = signal<string | null>(null);
  protected readonly drawerOpen = signal(false);
  /** Coach panels by leak key; cleared when the period changes because the leaks may differ. */
  protected readonly coach = signal<Readonly<Record<string, CoachState>>>({});
  protected readonly from = signal<string | undefined>(undefined);

  private readonly locale = computed(() => this.language.current());
  private request = 0;
  private refreshTimer: ReturnType<typeof setTimeout> | undefined;
  private currentFp = '';

  protected readonly confirmed = computed(
    () => this.analysis()?.leaks.filter((l) => l.confidence === 'confirmed') ?? [],
  );
  protected readonly possible = computed(
    () => this.analysis()?.leaks.filter((l) => l.confidence === 'possible') ?? [],
  );

  protected readonly formats = computed(() => {
    const locale = this.locale();
    return {
      share: (value: number) =>
        new Intl.NumberFormat(locale, { style: 'percent', maximumFractionDigits: 1 }).format(value),
      /** Pot fraction: 0.35 → "35% pot". */
      potFraction: (value: number) =>
        new Intl.NumberFormat(locale, { style: 'percent', maximumFractionDigits: 0 }).format(
          value,
        ) + ' pot',
      integer: (value: number) => formatInteger(value, locale),
    };
  });

  constructor() {
    effect(() => {
      // Only the signals read here trigger a reload: load() reads state it also writes, untracked.
      const args = [
        this.period(),
        this.formatChoice(),
        this.gameTypeService.current(),
        this.subFormat(),
      ] as const;
      untracked(() => {
        this.coach.set({});
        void this.load(...args);
      });
    });
    inject(DestroyRef).onDestroy(() => clearTimeout(this.refreshTimer));
  }

  protected setPeriod(value: string): void {
    this.coach.set({});
    this.period.set(value as PeriodFilter);
  }

  protected setFormat(value: TableFormat): void {
    this.coach.set({});
    this.formatChoice.set(value);
  }

  /** Opens the hand replayer in the side drawer. Ctrl/Cmd+click falls through to a new tab. */
  protected openHand(handId: string, event: MouseEvent): void {
    if (event.ctrlKey || event.metaKey || event.shiftKey) {
      return; // Let the browser open in a new tab
    }
    event.preventDefault();
    this.drawerHandId.set(handId);
    this.drawerOpen.set(true);
    document.documentElement.style.overflow = 'hidden';
  }

  protected closeDrawer(): void {
    if (!this.drawerOpen()) return;
    this.drawerOpen.set(false);
    document.documentElement.style.overflow = '';
  }

  protected onDrawerTransitionEnd(event: TransitionEvent): void {
    if (event.propertyName !== 'transform') return;
    if (!this.drawerOpen()) {
      this.drawerHandId.set(null);
    }
  }

  protected onEscape(event: KeyboardEvent): void {
    if (event.key === 'Escape' && this.drawerOpen()) {
      this.closeDrawer();
    }
  }

  protected key(leak: Leak): string {
    return `${leak.stat}:${leak.position ?? ''}:${leak.direction}`;
  }

  protected async explain(leak: Leak): Promise<void> {
    const key = this.key(leak);
    if (this.coach()[key]?.status === 'loading') {
      return;
    }
    this.setCoach(key, { status: 'loading' });
    try {
      const from = toQuery(this.period(), 'all', 'all', 1, 1, new Date()).from;
      const format = this.analysis()?.format ?? 'sixMax';
      const explanation = await this.api.explain(
        leak,
        format,
        from,
        this.language.current(),
        this.gameTypeService.current(),
      );
      this.setCoach(key, { status: 'ready', explanation });
    } catch (error) {
      this.setCoach(key, { status: 'error', code: coachErrorCode(error) });
    }
  }

  /** Our own label for an example hand: the model only wrote the note. */
  protected handLabel(hand: ExampleHand, t: (key: string, params?: object) => string): string {
    const locale = this.locale();
    const date = new Intl.DateTimeFormat(locale, { dateStyle: 'medium' }).format(
      new Date(hand.startedAt),
    );
    const stack = new Intl.NumberFormat(locale, { maximumFractionDigits: 0 }).format(
      hand.stackInBigBlinds,
    );
    return t('coach.hand', {
      date,
      level: hand.level,
      position: hand.position ? t('positions.' + hand.position) : '—',
      cards: hand.heroCards ?? '—',
      stack,
    });
  }

  private setCoach(key: string, state: CoachState): void {
    this.coach.update((current) => ({ ...current, [key]: state }));
    if (state.status === 'ready') {
      this.coachCache.save(this.currentFp, key, state.explanation);
    }
  }

  protected setSubFormat(value: string): void {
    this.subFormat.set((value || null) as TournamentSubFormat | null);
  }

  protected retry(): void {
    void this.load(
      this.period(),
      this.formatChoice(),
      this.gameTypeService.current(),
      this.subFormat(),
    );
  }

  protected formatTrend(pp: number): string {
    const sign = pp > 0 ? '+' : '';
    return `${sign}${pp.toFixed(1)}pp`;
  }

  /** Translation params shared by a leak's title and texts. */
  protected params(leak: Leak, t: (key: string) => string): Record<string, string> {
    const f = this.formats();
    const fmt = this.analysis()?.format ?? 'sixMax';
    const isSizing = isSizingLeak(leak.stat);
    const formatValue = isSizing ? f.potFraction : f.share;
    return {
      position: leak.position ? t('positions.' + leak.position) : '',
      rate: formatValue(leak.rate),
      min: formatValue(leak.range.min),
      max: formatValue(leak.range.max),
      made: f.integer(leak.made),
      opportunities: f.integer(leak.opportunities),
      stealPositions: t('stealPositions.' + fmt),
      tightenContext: t('tightenContext.' + fmt),
      widenContext: t('widenContext.' + fmt),
      limpReason: t('limpReason.' + fmt),
      limpAdvice: t('limpAdvice.' + fmt),
      squeezePosition: t('squeezePosition.' + fmt),
    };
  }

  private async load(
    period: PeriodFilter,
    format: TableFormat | null,
    gameType: GameType = 'tournament',
    subFormat: TournamentSubFormat | null = null,
  ): Promise<void> {
    clearTimeout(this.refreshTimer);
    const request = ++this.request;
    if (this.analysis() === null) {
      this.state.set('loading');
    }
    try {
      const isCash = gameType === 'cashGame';
      const from = toQuery(period, 'all', 'all', 1, 1, new Date()).from;
      this.from.set(from);
      const analysis = await this.api.get(
        from,
        format,
        gameType,
        !isCash && subFormat ? subFormat : undefined,
      );
      if (request !== this.request) {
        return;
      }
      this.analysis.set(analysis);
      this.state.set('ready');

      // Restore coach panels that survived navigation (e.g. back from hand replay).
      this.currentFp = `${period}|${format ?? ''}|${gameType}|${subFormat ?? ''}`;
      const cached = this.coachCache.restore(this.currentFp);
      if (cached) {
        const restored: Record<string, CoachState> = {};
        for (const [k, explanation] of cached) {
          restored[k] = { status: 'ready', explanation };
        }
        this.coach.set(restored);
      }

      if (analysis.pendingHands > 0) {
        this.refreshTimer = setTimeout(
          () => void this.load(period, analysis.format, gameType, subFormat),
          PENDING_REFRESH_MS,
        );
      }
    } catch {
      if (request === this.request) {
        this.state.set('error');
      }
    }
  }
}

const SIZING_STATS = new Set<LeakStat>(['cbetFlopSizing', 'cbetTurnSizing', 'cbetRiverSizing']);

function isSizingLeak(stat: LeakStat): boolean {
  return SIZING_STATS.has(stat);
}

const COACH_ERRORS = new Set([
  'LEAK_NOT_FOUND',
  'COACHING_DAILY_LIMIT',
  'PLAN_REQUIRED',
  'PLAN_LIMIT_REACHED',
  'COACHING_BUDGET_EXHAUSTED',
  'COACHING_UNAVAILABLE',
  'COACHING_FAILED',
]);

function coachErrorCode(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    const code = (error.error as { code?: unknown } | null)?.code;
    if (typeof code === 'string' && COACH_ERRORS.has(code)) {
      return code;
    }
    return error.status === 0 ? 'network' : 'unknown';
  }
  return 'unknown';
}
