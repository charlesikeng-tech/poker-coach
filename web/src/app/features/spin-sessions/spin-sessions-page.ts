import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ViewChild,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { ChevronLeft, ChevronRight, CircleAlert, Upload, X } from 'lucide';

import { LanguageService } from '../../core/i18n/language.service';
import { formatDateTime, formatInteger, formatSignedMoney } from '../../shared/format/format';
import { StatTile } from '../../shared/ui/effects/stat-tile';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { Button } from '../../shared/ui/button/button';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { Icon } from '../../shared/ui/icon/icon';
import { PageHeader } from '../../shared/ui/page-header/page-header';
import { TiltHeatmapComponent } from '../../shared/ui/tilt-heatmap/tilt-heatmap';
import { TiltAnalysis, TiltZone } from '../cash-sessions/cash-sessions-api';
import { HandReplayPage } from '../hands/hand-replay-page';
import { SpinDebriefPanel } from '../coaching/spin-debrief-panel';
import {
  BUY_IN_FILTERS,
  BuyInFilter,
  PERIOD_FILTERS,
  PeriodFilter,
  toQuery,
} from '../tournaments/filters';
import {
  SpinPerformanceStats,
  SpinSessionPage,
  SpinSessionSummary,
  SpinSessionsApi,
} from './spin-sessions-api';

const PAGE_SIZE = 25;

type LoadState = 'loading' | 'ready' | 'error';

type TableSizeFilter = 'all' | '2' | '3';
const TABLE_SIZE_FILTERS: readonly TableSizeFilter[] = ['all', '2', '3'];

@Component({
  selector: 'app-spin-sessions-page',
  imports: [
    TranslocoDirective,
    RouterLink,
    PageHeader,
    EmptyState,
    Button,
    Icon,
    SpinDebriefPanel,
    StatTile,
    HandReplayPage,
    TiltHeatmapComponent,
    Spotlight,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'page-enter', '(window:keydown)': 'onEscape($event)' },
  templateUrl: './spin-sessions-page.html',
  styleUrl: './spin-sessions-page.scss',
})
export class SpinSessionsPage {
  private readonly api = inject(SpinSessionsApi);
  private readonly language = inject(LanguageService);

  protected readonly periods = PERIOD_FILTERS;
  protected readonly period = signal<PeriodFilter>('all');
  protected readonly buyInFilters = BUY_IN_FILTERS;
  protected readonly buyIn = signal<BuyInFilter>('all');
  protected readonly tableSizeFilters = TABLE_SIZE_FILTERS;
  protected readonly tableSizeFilter = signal<TableSizeFilter>('all');
  protected readonly page = signal(1);
  protected readonly state = signal<LoadState>('loading');
  protected readonly data = signal<SpinSessionPage | null>(null);
  protected readonly icons = { ChevronLeft, ChevronRight, CircleAlert, Upload, X };
  protected readonly selectedSession = signal<SpinSessionSummary | null>(null);
  protected readonly stats = signal<SpinPerformanceStats | null>(null);
  protected readonly tilt = signal<TiltAnalysis | null>(null);

  // Hand replay drawer
  protected readonly drawerHandId = signal<string | null>(null);
  protected readonly drawerOpen = signal(false);

  @ViewChild(SpinDebriefPanel) private debriefPanel?: SpinDebriefPanel;

  protected readonly pageCount = computed(() => {
    const data = this.data();
    return data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;
  });

  private readonly locale = computed(() => this.language.current());
  private request = 0;

  constructor() {
    effect(() => {
      const args = [this.period(), this.buyIn(), this.tableSizeFilter(), this.page()] as const;
      untracked(() => void this.load(...args));
    });
    inject(DestroyRef).onDestroy(() => undefined);
  }

  protected setPeriod(value: string): void {
    this.period.set(value as PeriodFilter);
    this.page.set(1);
  }

  protected setBuyIn(value: string): void {
    this.buyIn.set(value as BuyInFilter);
    this.page.set(1);
  }

  protected setTableSize(value: string): void {
    this.tableSizeFilter.set(value as TableSizeFilter);
    this.page.set(1);
  }

  protected retry(): void {
    void this.load(this.period(), this.buyIn(), this.tableSizeFilter(), this.page());
  }

  protected signedMoney(value: number | null): string {
    return formatSignedMoney(value, 'EUR', this.locale());
  }

  protected formatMoney(value: number): string {
    return new Intl.NumberFormat(this.locale(), {
      style: 'currency',
      currency: 'EUR',
      maximumFractionDigits: 2,
    }).format(value);
  }

  protected date(value: string | null): string {
    return formatDateTime(value, this.locale());
  }

  protected sign(value: number | null): 'positive' | 'negative' | 'neutral' {
    return value === null || value === 0 ? 'neutral' : value > 0 ? 'positive' : 'negative';
  }

  protected formatRoi(value: number): string {
    return `${new Intl.NumberFormat(this.locale(), {
      maximumFractionDigits: 1,
      signDisplay: 'exceptZero',
    }).format(value)} %`;
  }

  protected formatPercent(value: number): string {
    return `${new Intl.NumberFormat(this.locale(), { maximumFractionDigits: 1 }).format(value)} %`;
  }

  protected duration(minutes: number): string {
    if (minutes < 1) return '< 1 min';
    const hours = Math.floor(minutes / 60);
    const rest = String(minutes % 60).padStart(2, '0');
    return hours > 0 ? `${hours} h ${rest}` : `${minutes} min`;
  }

  protected openDrawer(handId: string): void {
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

  protected readonly tiltZonePercents = computed(() => {
    const t = this.tilt();
    if (!t) return null;
    const total = t.snapshots.length;
    if (total === 0) return null;
    const zones: TiltZone[] = ['aGame', 'alert', 'tilting', 'redZone', 'steam'];
    return zones.map((zone) => ({
      zone,
      percent: Math.round(((t.summary.handsByZone[zone] ?? 0) / total) * 100),
    }));
  });

  protected tiltZoneClass(zone: TiltZone): string {
    return `tilt-zone--${zone.toLowerCase()}`;
  }

  protected selectSession(session: SpinSessionSummary): void {
    if (this.selectedSession()?.id === session.id) {
      this.selectedSession.set(null);
      this.tilt.set(null);
    } else {
      this.selectedSession.set(session);
      this.tilt.set(null);
      // Wait for the panel to render, then load.
      queueMicrotask(() => void this.debriefPanel?.load());
      void this.api
        .getTilt(session.id)
        .then((t) => this.tilt.set(t))
        .catch(() => null);
    }
  }

  protected readonly formats = computed(() => {
    const locale = this.locale();
    return {
      signedMoney: (v: number | null) => formatSignedMoney(v, 'EUR', locale),
      percent: (v: number | null) =>
        v === null
          ? '—'
          : `${new Intl.NumberFormat(locale, { maximumFractionDigits: 1, signDisplay: 'exceptZero' }).format(v)} %`,
      share: (v: number | null) =>
        v === null
          ? '—'
          : new Intl.NumberFormat(locale, { style: 'percent', maximumFractionDigits: 1 }).format(v),
      integer: (v: number | null) => (v === null ? '—' : formatInteger(v, locale)),
    };
  });

  protected integer(value: number): string {
    return formatInteger(value, this.locale());
  }

  protected money(value: number): string {
    return new Intl.NumberFormat(this.locale(), {
      style: 'currency',
      currency: 'EUR',
      maximumFractionDigits: 2,
    }).format(value);
  }

  protected tableSizeLabel(size: number): string {
    if (size === 2) return 'HU';
    if (size === 3) return '3-max';
    return `${size}-max`;
  }

  private async load(
    period: PeriodFilter,
    buyIn: BuyInFilter,
    tableSize: TableSizeFilter,
    page: number,
  ): Promise<void> {
    const request = ++this.request;
    this.state.set('loading');
    try {
      const query = toQuery(period, buyIn, 'all', page, PAGE_SIZE, new Date());
      const ts = tableSize !== 'all' ? Number(tableSize) : undefined;
      const [data, stats] = await Promise.all([
        this.api.list(query.from, page, PAGE_SIZE, query.maxBuyIn, query.minBuyIn, ts),
        this.api.getStats(query.from, query.maxBuyIn, query.minBuyIn, ts),
      ]);
      if (request === this.request) {
        this.data.set(data);
        this.stats.set(stats);
        this.state.set('ready');
      }
    } catch {
      if (request === this.request) {
        this.state.set('error');
      }
    }
  }
}
