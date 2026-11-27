import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { CircleAlert, Dumbbell, FileWarning, Upload, UserRound } from 'lucide';

import { AchievementService } from '../../core/achievements/achievement.service';
import { GameTypeService } from '../../core/game-type/game-type.service';
import { LanguageService } from '../../core/i18n/language.service';
import {
  formatDateTime,
  formatInteger,
  formatMoney,
  formatSignedMoney,
  formatSignedPercent,
} from '../../shared/format/format';
import { Button } from '../../shared/ui/button/button';
import { StatTile } from '../../shared/ui/effects/stat-tile';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { Icon } from '../../shared/ui/icon/icon';
import { LineChart, LinePoint } from '../../shared/ui/line-chart/line-chart';
import { PageHeader } from '../../shared/ui/page-header/page-header';
import { SkillRadar } from '../../shared/ui/skill-radar/skill-radar';
import { SessionService } from '../../core/auth/session.service';
import { RadarAxis } from '../../shared/ui/skill-radar/skill-radar';
import { computeRadarAxes } from '../../shared/ui/skill-radar/compute-radar';
import { ImportApi } from '../import/import-api';
import { StatisticsApi, StatisticsReport } from '../statistics/statistics-api';
import { TrainingApi } from '../training/training-api';
import { OnboardingWizard } from './onboarding-wizard';
import { VarianceApi, VarianceStats } from './variance-api';
import {
  CashPerformanceReport,
  PerformanceApi,
  PerformanceReport,
} from '../performance/performance-api';
import { TournamentPage, TournamentsApi } from '../tournaments/tournaments-api';

const DAY_MS = 24 * 60 * 60 * 1000;
const WINDOW_DAYS = 30;
const RECENT_COUNT = 5;

interface DashboardData {
  readonly current: PerformanceReport;
  readonly previous: PerformanceReport;
  /** All-time list, first page: the latest tournaments and the all-time counts. */
  readonly recent: TournamentPage;
  readonly cash: CashPerformanceReport;
  readonly unconfirmedAccounts: number;
}

type LoadState = 'loading' | 'ready' | 'error';

/**
 * Home after sign-in: the last 30 days at a glance, what changed since the 30 days before, and what
 * needs attention. Composed from the existing tournaments, performance and accounts endpoints.
 */
@Component({
  selector: 'app-dashboard-page',
  imports: [
    NgTemplateOutlet,
    TranslocoDirective,
    RouterLink,
    PageHeader,
    EmptyState,
    Button,
    Icon,
    StatTile,
    LineChart,
    Spotlight,
    SkillRadar,
    OnboardingWizard,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'page-enter' },
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.scss',
})
export class DashboardPage {
  private readonly achievementsService = inject(AchievementService);
  private readonly tournamentsApi = inject(TournamentsApi);
  private readonly performanceApi = inject(PerformanceApi);
  private readonly statisticsApi = inject(StatisticsApi);
  private readonly importApi = inject(ImportApi);
  private readonly trainingApi = inject(TrainingApi);
  private readonly varianceApi = inject(VarianceApi);
  private readonly session = inject(SessionService);
  private readonly gameType = inject(GameTypeService);
  private readonly language = inject(LanguageService);
  private readonly transloco = inject(TranslocoService);

  protected readonly state = signal<LoadState>('loading');
  protected readonly data = signal<DashboardData | null>(null);
  protected readonly dueReviews = signal(0);
  protected readonly variance = signal<VarianceStats | null>(null);
  protected readonly radarAxes = signal<RadarAxis[] | null>(null);
  protected readonly icons = { CircleAlert, Dumbbell, FileWarning, Upload, UserRound };
  protected readonly isCashMode = computed(() => this.gameType.current() === 'cashGame');
  protected readonly windowDays = WINDOW_DAYS;
  protected readonly firstName = computed(
    () => this.session.user()?.displayName.trim().split(/\s+/)[0] ?? '',
  );

  private readonly locale = computed(() => this.language.current());

  protected readonly formats = computed(() => {
    const locale = this.locale();
    return {
      money: (value: number | null) => formatMoney(value, 'EUR', locale),
      signedMoney: (value: number | null) => formatSignedMoney(value, 'EUR', locale),
      percent: (value: number | null) => formatSignedPercent(value, locale),
      share: (value: number | null) =>
        value === null
          ? '—'
          : new Intl.NumberFormat(locale, { style: 'percent', maximumFractionDigits: 1 }).format(
              value,
            ),
      integer: (value: number | null) =>
        formatInteger(value === null ? null : Math.round(value), locale),
      date: (value: string | null) => formatDateTime(value, locale),
      bb: (value: number | null) =>
        value === null
          ? '—'
          : `${new Intl.NumberFormat(locale, { maximumFractionDigits: 1, signDisplay: 'exceptZero' }).format(value)} BB`,
      bb100: (value: number | null) =>
        value === null
          ? '—'
          : `${new Intl.NumberFormat(locale, { maximumFractionDigits: 2, signDisplay: 'exceptZero' }).format(value)} BB/100`,
    };
  });

  /** Profit difference with the previous window; null when either side has no known result. */
  protected readonly profitDelta = computed(() => {
    const data = this.data();
    return data ? profitDelta(data.current, data.previous) : null;
  });

  /** Cumulative profit curve sampled for the sparkline. */
  protected readonly profitTrend = computed<(number | null)[]>(() => {
    const curve = this.data()?.current.curve;
    if (!curve || curve.length < 2) return [];
    return sampleCurve(curve.map((p) => p.cumulativeProfit));
  });

  /** Cash BB/100 cumulative curve sampled for the sparkline. */
  protected readonly cashBbTrend = computed<(number | null)[]>(() => {
    const curve = this.data()?.cash.curve;
    if (!curve || curve.length < 2) return [];
    return sampleCurve(curve.map((p) => p.cumulativeNetBigBlinds));
  });

  /** Cash money profit cumulative curve sampled for the sparkline. */
  protected readonly cashProfitTrend = computed<(number | null)[]>(() => {
    const curve = this.data()?.cash.curve;
    if (!curve || curve.length < 2) return [];
    return sampleCurve(curve.map((p) => p.cumulativeNetMoney));
  });

  protected readonly missingSummaries = computed(() => {
    const totals = this.data()?.recent.totals;
    return totals ? totals.tournaments - totals.tournamentsWithResult : 0;
  });

  protected readonly chartPoints = computed<LinePoint[]>(() => {
    const locale = this.locale();
    return (this.data()?.current.curve ?? []).map((p) => ({
      x: p.index,
      y: p.cumulativeProfit,
      label: p.name,
      details: [
        formatDateTime(p.startedAt, locale),
        `${this.transloco.translate('pages.dashboard.chart.total')} ${formatSignedMoney(p.cumulativeProfit, 'EUR', locale)}`,
      ],
    }));
  });

  protected readonly formatAxis = computed(() => {
    const locale = this.locale();
    return (value: number) =>
      new Intl.NumberFormat(locale, {
        style: 'currency',
        currency: 'EUR',
        maximumFractionDigits: 0,
      }).format(value);
  });

  protected readonly cashChartPoints = computed<LinePoint[]>(() => {
    const data = this.data();
    const locale = this.locale();
    const dayFmt = new Intl.DateTimeFormat(locale, {
      day: 'numeric',
      month: 'short',
      year: 'numeric',
      timeZone: 'UTC',
    });
    return (data?.cash.curve ?? []).map((p, i) => ({
      x: i,
      y: p.cumulativeNetBigBlinds,
      label: dayFmt.format(new Date(`${p.date}T00:00:00Z`)),
      details: [
        `${p.hands} ${this.transloco.translate('pages.dashboard.cash.hands')}`,
        `${this.bb(p.netBigBlinds)} BB`,
        `${this.transloco.translate('pages.dashboard.chart.total')} ${this.bb(p.cumulativeNetBigBlinds)} BB`,
      ],
    }));
  });

  protected readonly formatBbAxis = computed(() => {
    const locale = this.locale();
    return (value: number) =>
      `${new Intl.NumberFormat(locale, { maximumFractionDigits: 0, signDisplay: 'exceptZero' }).format(value)} BB`;
  });

  constructor() {
    void this.load();
  }

  protected retry(): void {
    void this.load();
  }

  protected sign(value: number | null): 'positive' | 'negative' | null {
    return value === null || value === 0 ? null : value > 0 ? 'positive' : 'negative';
  }

  protected bb(value: number | null): string {
    return value === null
      ? '—'
      : new Intl.NumberFormat(this.locale(), {
          maximumFractionDigits: 1,
          signDisplay: 'exceptZero',
        }).format(value);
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
    // Training due count: loaded separately so a failure doesn't block the dashboard.
    try {
      const [open, defence] = await Promise.all([
        this.trainingApi.progress('sixMax', 'open'),
        this.trainingApi.progress('sixMax', 'defence'),
      ]);
      this.dueReviews.set(open.dueReviews + defence.dueReviews);
    } catch {
      // Non-blocking: the badge simply won't show.
    }
    // Variance: loaded separately (needs ≥ 30 tournaments with known results).
    try {
      this.variance.set(await this.varianceApi.get());
    } catch {
      // Non-blocking: the widget simply won't show.
    }
    // Skill radar: loaded separately so a failure doesn't block the dashboard.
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
      // Non-blocking: the radar simply won't show.
    }

    // Evaluate achievements from the data we already have.
    const data = this.data();
    if (data) {
      this.achievementsService.evaluate({
        tournaments: data.recent.totalCount,
        hands: data.cash.totals.hands,
        profit: data.current.totals.profit,
        roi: data.current.totals.roi,
        itmRate: data.current.totals.itmRate,
        cashHands: data.cash.totals.hands,
        cashBbPer100: data.cash.totals.bigBlindsPer100,
        drillAttempts: 0,
        drillCorrect: 0,
        drillStreak: 0,
        debriefCount: 0,
        bookmarkCount: 0,
      });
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

export function profitDelta(
  current: PerformanceReport,
  previous: PerformanceReport,
): number | null {
  if (current.totals.tournamentsWithResult === 0 || previous.totals.tournamentsWithResult === 0) {
    return null;
  }
  return Math.round((current.totals.profit - previous.totals.profit) * 100) / 100;
}
