import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { CircleAlert, Dumbbell, FileWarning, Upload, UserRound } from 'lucide';

import { AchievementService } from '../../core/achievements/achievement.service';
import { AchievementSnapshot } from '../../core/achievements/achievements';
import { BillingService } from '../../core/billing/billing.service';
import { SessionService } from '../../core/auth/session.service';
import { GameTypeService } from '../../core/game-type/game-type.service';
import { LanguageService } from '../../core/i18n/language.service';
import {
  formatDateTime,
  formatInteger,
  formatSignedMoney,
  formatSignedPercent,
} from '../../shared/format/format';
import { Button } from '../../shared/ui/button/button';
import { StatTile } from '../../shared/ui/effects/stat-tile';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { Icon } from '../../shared/ui/icon/icon';
import { SkillRadar, RadarAxis } from '../../shared/ui/skill-radar/skill-radar';
import { computeRadarAxes } from '../../shared/ui/skill-radar/compute-radar';
import { ImportApi } from '../import/import-api';
import { StatisticsApi } from '../statistics/statistics-api';
import { TrainingApi } from '../training/training-api';
import {
  CashPerformanceReport,
  PerformanceApi,
  PerformanceReport,
} from '../performance/performance-api';
import { TournamentPage, TournamentsApi } from '../tournaments/tournaments-api';
import { CashSessionSummary, CashSessionsApi } from '../cash-sessions/cash-sessions-api';
import { SpinSessionSummary, SpinSessionsApi } from '../spin-sessions/spin-sessions-api';
import { BookmarkSummary, HandsApi } from '../hands/hands-api';
import { LeaderboardApi, LeaderboardResponse } from '../leaderboard/leaderboard-api';
import { OnboardingWizard } from './onboarding-wizard';
import { VarianceApi } from './variance-api';
import { PlayerCard } from './player-card';
import { AchievementsWidget } from './achievements-widget';

const DAY_MS = 24 * 60 * 60 * 1000;
const WINDOW_DAYS = 30;
const RECENT_COUNT = 5;

interface DashboardData {
  readonly current: PerformanceReport;
  readonly previous: PerformanceReport;
  readonly recent: TournamentPage;
  readonly cash: CashPerformanceReport;
  readonly unconfirmedAccounts: number;
}

type LoadState = 'loading' | 'ready' | 'error';
type RecentTab = 'tournaments' | 'cash' | 'spins' | 'bookmarks';

@Component({
  selector: 'app-dashboard-page',
  imports: [
    TranslocoDirective,
    RouterLink,
    EmptyState,
    Button,
    Icon,
    StatTile,
    Spotlight,
    SkillRadar,
    OnboardingWizard,
    PlayerCard,
    AchievementsWidget,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'page-enter' },
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.scss',
})
export class DashboardPage {
  private readonly http = inject(HttpClient);
  private readonly tournamentsApi = inject(TournamentsApi);
  private readonly performanceApi = inject(PerformanceApi);
  private readonly statisticsApi = inject(StatisticsApi);
  private readonly importApi = inject(ImportApi);
  private readonly trainingApi = inject(TrainingApi);
  private readonly varianceApi = inject(VarianceApi);
  private readonly cashSessionsApi = inject(CashSessionsApi);
  private readonly spinSessionsApi = inject(SpinSessionsApi);
  private readonly handsApi = inject(HandsApi);
  private readonly leaderboardApi = inject(LeaderboardApi);
  protected readonly billing = inject(BillingService);
  protected readonly achievementsService = inject(AchievementService);
  private readonly session = inject(SessionService);
  private readonly gameType = inject(GameTypeService);
  private readonly language = inject(LanguageService);
  private readonly transloco = inject(TranslocoService);

  protected readonly state = signal<LoadState>('loading');
  protected readonly data = signal<DashboardData | null>(null);
  protected readonly dueReviews = signal(0);
  protected readonly radarAxes = signal<RadarAxis[] | null>(null);
  protected readonly leaderboard = signal<LeaderboardResponse | null>(null);
  protected readonly activeTab = signal<RecentTab>('tournaments');
  protected readonly cashSessions = signal<readonly CashSessionSummary[]>([]);
  protected readonly spinSessions = signal<readonly SpinSessionSummary[]>([]);
  protected readonly bookmarks = signal<readonly BookmarkSummary[]>([]);
  private readonly cashLoaded = signal(false);
  private readonly spinsLoaded = signal(false);
  private readonly bookmarksLoaded = signal(false);

  protected readonly icons = { CircleAlert, Dumbbell, FileWarning, Upload, UserRound };
  protected readonly windowDays = WINDOW_DAYS;

  protected readonly firstName = computed(
    () => this.session.user()?.displayName.trim().split(/\s+/)[0] ?? '',
  );
  protected readonly displayName = computed(() => this.session.user()?.displayName ?? '');
  protected readonly userPlan = computed(() => this.billing.plan());

  private readonly locale = computed(() => this.language.current());

  // ── Quick access cards ────────────────────────────────────────
  protected readonly quickAccessCards = [
    { key: 'debrief', path: '/tournaments', icon: '🧠' },
    { key: 'drills', path: '/training', icon: '🎯' },
    { key: 'scouting', path: '/opponents', icon: '🕵️' },
    { key: 'leaderboard', path: '/leaderboard', icon: '🏆' },
  ];

  // ── Tab definitions ───────────────────────────────────────────
  protected readonly tabs: readonly { key: RecentTab; icon: string }[] = [
    { key: 'tournaments', icon: '🏆' },
    { key: 'cash', icon: '💰' },
    { key: 'spins', icon: '🎰' },
    { key: 'bookmarks', icon: '🔖' },
  ];

  // ── Hero decorative cards ─────────────────────────────────────
  protected readonly heroCards = [
    { rank: 'A', suit: '♠', color: 'black' },
    { rank: 'K', suit: '♥', color: 'red' },
    { rank: 'Q', suit: '♦', color: 'red' },
    { rank: 'J', suit: '♣', color: 'black' },
  ];

  // ── Formatters ────────────────────────────────────────────────
  protected readonly formats = computed(() => {
    const locale = this.locale();
    return {
      signedMoney: (value: number | null) => formatSignedMoney(value, 'EUR', locale),
      percent: (value: number | null) => formatSignedPercent(value, locale),
      share: (value: number | null) =>
        value === null
          ? '—'
          : new Intl.NumberFormat(locale, {
              style: 'percent',
              maximumFractionDigits: 1,
            }).format(value),
      integer: (value: number | null) =>
        formatInteger(value === null ? null : Math.round(value), locale),
      date: (value: string | null) => formatDateTime(value, locale),
    };
  });

  // ── Computed deltas ───────────────────────────────────────────

  /** Profit change as a percentage relative to the previous window. */
  protected readonly profitDeltaPercent = computed(() => {
    const data = this.data();
    if (!data) return null;
    const prev = data.previous.totals.profit;
    if (data.previous.totals.tournamentsWithResult === 0 || prev === 0) return null;
    return Math.round(((data.current.totals.profit - prev) / Math.abs(prev)) * 100);
  });

  /** Tournament count change (absolute). */
  protected readonly tournamentsDelta = computed(() => {
    const data = this.data();
    if (!data || data.previous.totals.tournaments === 0) return null;
    return data.current.totals.tournaments - data.previous.totals.tournaments;
  });

  /** ITM rate change in percentage points. */
  protected readonly itmDelta = computed(() => {
    const data = this.data();
    if (!data) return null;
    const curr = data.current.totals.itmRate;
    const prev = data.previous.totals.itmRate;
    if (curr === null || prev === null) return null;
    return Math.round((curr - prev) * 1000) / 10;
  });

  /** Training score from leaderboard (drill correct answers). */
  protected readonly trainingScore = computed(() => this.leaderboard()?.you?.drillCorrect ?? 0);

  /** Training rank as top percentile. */
  protected readonly trainingRankPct = computed(() => {
    const lb = this.leaderboard();
    if (!lb?.you || lb.totalPlayers === 0) return null;
    return Math.max(1, Math.round((lb.you.rank / lb.totalPlayers) * 100));
  });

  /** Cumulative profit curve sampled for the sparkline. */
  protected readonly profitTrend = computed<(number | null)[]>(() => {
    const curve = this.data()?.current.curve;
    if (!curve || curve.length < 2) return [];
    return sampleCurve(curve.map((p) => p.cumulativeProfit));
  });

  /** Cumulative tournament count for sparkline. */
  protected readonly tournamentTrend = computed<(number | null)[]>(() => {
    const curve = this.data()?.current.curve;
    if (!curve || curve.length < 2) return [];
    return sampleCurve(curve.map((_, i) => i + 1));
  });

  protected readonly missingSummaries = computed(() => {
    const totals = this.data()?.recent.totals;
    return totals ? totals.tournaments - totals.tournamentsWithResult : 0;
  });

  /** Count for profile card: tournaments in tournament mode, hands in cash mode. */
  protected readonly profileHandsCount = computed(() => {
    const data = this.data();
    if (!data) return 0;
    return this.gameType.current() === 'cashGame'
      ? data.cash.totals.hands
      : data.current.totals.tournaments;
  });

  protected readonly profileCountLabel = computed(() =>
    this.gameType.current() === 'cashGame' ? 'handsPlayed' : 'tournaments',
  );

  constructor() {
    void this.load();
  }

  protected retry(): void {
    void this.load();
  }

  protected sign(value: number | null): 'positive' | 'negative' | null {
    return value === null || value === 0 ? null : value > 0 ? 'positive' : 'negative';
  }

  protected switchTab(tab: RecentTab): void {
    this.activeTab.set(tab);
    if (tab === 'cash' && !this.cashLoaded()) void this.loadCashSessions();
    else if (tab === 'spins' && !this.spinsLoaded()) void this.loadSpinSessions();
    else if (tab === 'bookmarks' && !this.bookmarksLoaded()) void this.loadBookmarks();
  }

  private async loadCashSessions(): Promise<void> {
    try {
      const page = await this.cashSessionsApi.list(undefined, 1, RECENT_COUNT);
      this.cashSessions.set(page.items);
    } catch {
      /* Non-blocking */
    }
    this.cashLoaded.set(true);
  }

  private async loadSpinSessions(): Promise<void> {
    try {
      const page = await this.spinSessionsApi.list(undefined, 1, RECENT_COUNT);
      this.spinSessions.set(page.items);
    } catch {
      /* Non-blocking */
    }
    this.spinsLoaded.set(true);
  }

  private async loadBookmarks(): Promise<void> {
    try {
      const page = await this.handsApi.listBookmarks(1, RECENT_COUNT);
      this.bookmarks.set(page.items);
    } catch {
      /* Non-blocking */
    }
    this.bookmarksLoaded.set(true);
  }

  private async load(): Promise<void> {
    this.state.set('loading');
    const now = Date.now();
    const windowStart = new Date(now - WINDOW_DAYS * DAY_MS).toISOString();
    const previousStart = new Date(now - 2 * WINDOW_DAYS * DAY_MS).toISOString();
    try {
      const [current, previous, recent, cash, accounts] = await Promise.all([
        this.performanceApi.get(windowStart),
        this.performanceApi.get(previousStart, windowStart),
        this.tournamentsApi.list({ page: 1, pageSize: RECENT_COUNT }),
        this.performanceApi.getCash(windowStart),
        this.importApi.listAccounts(),
      ]);
      this.data.set({
        current,
        previous,
        recent,
        cash,
        unconfirmedAccounts: accounts.filter((a) => !a.confirmedAt).length,
      });
      this.state.set('ready');
    } catch {
      this.state.set('error');
    }

    // Non-blocking loads — a failure in any of these does not break the dashboard.

    try {
      const [open, defence] = await Promise.all([
        this.trainingApi.progress('sixMax', 'open'),
        this.trainingApi.progress('sixMax', 'defence'),
      ]);
      this.dueReviews.set(open.dueReviews + defence.dueReviews);
    } catch {
      /* Non-blocking */
    }

    try {
      const gameType = this.gameType.current();
      const stats = await this.statisticsApi.get({ gameType });
      if (stats.overall.hands >= 50) {
        const labels: Record<string, string> = {
          preflop: this.transloco.translate('pages.dashboard.radar.preflop'),
          aggression: this.transloco.translate('pages.dashboard.radar.aggression'),
          position: this.transloco.translate('pages.dashboard.radar.position'),
          continuation: this.transloco.translate('pages.dashboard.radar.continuation'),
          showdown: this.transloco.translate('pages.dashboard.radar.showdown'),
          defense: this.transloco.translate('pages.dashboard.radar.defense'),
        };
        this.radarAxes.set(computeRadarAxes(stats.overall, stats.references, labels));
      }
    } catch {
      /* Non-blocking */
    }

    try {
      const snapshot = await firstValueFrom(
        this.http.get<AchievementSnapshot>('/api/achievements/snapshot'),
      );
      this.achievementsService.evaluate(snapshot);
    } catch {
      /* Non-blocking */
    }

    try {
      this.leaderboard.set(await this.leaderboardApi.get(WINDOW_DAYS));
    } catch {
      /* Non-blocking */
    }
  }
}

/** Sample a numeric series down to ≤ 12 points for a sparkline. */
function sampleCurve(values: readonly number[], maxPoints = 12): number[] {
  if (values.length <= maxPoints) return [...values];
  const step = Math.max(1, Math.floor(values.length / maxPoints));
  const points: number[] = [];
  for (let i = 0; i < values.length; i += step) {
    points.push(values[i]);
  }
  if (points[points.length - 1] !== values[values.length - 1]) {
    points.push(values[values.length - 1]);
  }
  return points;
}

/** Kept for backward compatibility with tests. */
export function profitDelta(
  current: PerformanceReport,
  previous: PerformanceReport,
): number | null {
  if (current.totals.tournamentsWithResult === 0 || previous.totals.tournamentsWithResult === 0) {
    return null;
  }
  return Math.round((current.totals.profit - previous.totals.profit) * 100) / 100;
}
