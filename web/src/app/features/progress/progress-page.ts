import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { CircleAlert, Dumbbell, MessageCircle, RefreshCw, Upload } from 'lucide';

import { LanguageService } from '../../core/i18n/language.service';
import { formatInteger } from '../../shared/format/format';
import { Button } from '../../shared/ui/button/button';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { Icon } from '../../shared/ui/icon/icon';
import { PageHeader } from '../../shared/ui/page-header/page-header';
import { MonthlyReportPanel, ReportableMonth } from '../coaching/monthly-report-panel';
import { ReviewableWeek, WeekReviewPanel } from '../coaching/week-review-panel';
import { positionShort } from '../training/spot-table';
import { Priority, ProgressApi, ProgressReport, TournamentSubFormat } from './progress-api';
import { GameTypeService } from '../../core/game-type/game-type.service';

type LoadState = 'loading' | 'ready' | 'error';

/** Ring geometry for the weekly drill goal. */
const RING_RADIUS = 34;
const RING_LENGTH = 2 * Math.PI * RING_RADIUS;

/**
 * The weekly plan (roadmap step 4): two or three priorities from the leaks of the last 90 days, frozen
 * for the week, how this week's hands measure against them, what to train, and the weeks before.
 */
@Component({
  selector: 'app-progress-page',
  imports: [
    TranslocoDirective,
    RouterLink,
    PageHeader,
    EmptyState,
    Button,
    Icon,
    WeekReviewPanel,
    MonthlyReportPanel,
    Spotlight,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'page-enter' },
  templateUrl: './progress-page.html',
  styleUrl: './progress-page.scss',
})
export class ProgressPage {
  private readonly api = inject(ProgressApi);
  private readonly language = inject(LanguageService);

  protected readonly gameTypeService = inject(GameTypeService);
  protected readonly state = signal<LoadState>('loading');
  protected readonly report = signal<ProgressReport | null>(null);
  protected readonly rebuilding = signal(false);
  protected readonly subFormat = signal<TournamentSubFormat | undefined>(undefined);
  protected readonly icons = { CircleAlert, Dumbbell, MessageCircle, RefreshCw, Upload };
  protected readonly short = positionShort;
  protected readonly ringLength = RING_LENGTH;
  protected readonly ringRadius = RING_RADIUS;

  private readonly locale = computed(() => this.language.current());

  /** Days left in the week, today included (weeks end Sunday night UTC). */
  protected readonly daysLeft = computed(() => {
    const report = this.report();
    if (!report) {
      return 0;
    }
    const end = new Date(`${report.weekStart}T00:00:00Z`).getTime() + 7 * 86_400_000;
    return Math.max(1, Math.ceil((end - Date.now()) / 86_400_000));
  });

  protected readonly ringOffset = computed(() => {
    const report = this.report();
    const share = report ? Math.min(report.drillAttempts / report.drillGoal, 1) : 0;
    return RING_LENGTH * (1 - share);
  });

  constructor() {
    effect(() => {
      this.gameTypeService.current();
      this.subFormat();
      untracked(() => void this.load());
    });
  }

  protected selectSubFormat(value: TournamentSubFormat | undefined): void {
    this.subFormat.set(value);
  }

  /** This week, then last week when it had a plan: what the coach can review. */
  protected readonly reviewWeeks = computed<readonly ReviewableWeek[]>(() => {
    const report = this.report();
    if (!report?.current) {
      return [];
    }
    const weeks: ReviewableWeek[] = [{ weekStart: report.weekStart, hands: report.current.hands }];
    const last = report.history[0];
    if (last) {
      weeks.push({ weekStart: last.weekStart, hands: last.hands });
    }
    return weeks;
  });

  protected readonly reportableMonths = computed<readonly ReportableMonth[]>(() => {
    const report = this.report();
    if (!report) return [];
    const now = new Date();
    const months: ReportableMonth[] = [];
    for (let i = 1; i <= 2; i++) {
      const d = new Date(now.getFullYear(), now.getMonth() - i, 1);
      const month = d.toISOString().slice(0, 10);
      const label = new Intl.DateTimeFormat(this.locale(), {
        month: 'long',
        year: 'numeric',
      }).format(d);
      months.push({ month, label });
    }
    return months;
  });

  protected retry(): void {
    void this.load();
  }

  protected async rebuild(): Promise<void> {
    this.rebuilding.set(true);
    try {
      this.report.set(await this.api.rebuild(this.gameTypeService.current(), this.subFormat()));
    } catch {
      this.state.set('error');
    } finally {
      this.rebuilding.set(false);
    }
  }

  protected share(value: number | null): string {
    return value === null
      ? '—'
      : new Intl.NumberFormat(this.locale(), { style: 'percent', maximumFractionDigits: 1 }).format(
          value,
        );
  }

  protected integer(value: number): string {
    return formatInteger(value, this.locale());
  }

  protected weekLabel(iso: string): string {
    return new Intl.DateTimeFormat(this.locale(), { day: 'numeric', month: 'long' }).format(
      new Date(`${iso}T00:00:00Z`),
    );
  }

  /** Parameters for the leak texts already written for the Leaks page. */
  protected itemParams(p: Priority): Record<string, string> {
    return {
      rate: this.share(p.baselineRate),
      min: this.share(p.min),
      max: this.share(p.max),
      position: p.position ? this.short(p.position) : '',
    };
  }

  /** Positions on a gauge scale that always shows the range, the baseline and this week. */
  protected gauge(p: Priority): {
    min: number;
    max: number;
    baseline: number;
    week: number | null;
  } {
    const top = Math.max(p.max * 1.6, p.baselineRate * 1.15, (p.weekRate ?? 0) * 1.15, 0.1);
    const at = (v: number) => Math.min(100, (v / top) * 100);
    return {
      min: at(p.min),
      max: at(p.max),
      baseline: at(p.baselineRate),
      week: p.weekRate === null ? null : at(p.weekRate),
    };
  }

  protected drillQuery(p: Priority): Record<string, string> {
    const drill = p.drill!;
    return {
      mode: drill.defence ? 'defence' : 'open',
      ...(drill.positions.length > 0 ? { seats: drill.positions.join(',') } : {}),
      format: this.report()?.current?.format ?? 'sixMax',
    };
  }

  private async load(): Promise<void> {
    this.state.set('loading');
    try {
      this.report.set(await this.api.get(this.gameTypeService.current(), this.subFormat()));
      this.state.set('ready');
    } catch {
      this.state.set('error');
    }
  }
}
