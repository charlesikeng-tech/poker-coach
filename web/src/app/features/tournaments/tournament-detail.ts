import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { ArrowLeft, CircleAlert, LoaderCircle, Play, Radar, X } from 'lucide';

import { LanguageService } from '../../core/i18n/language.service';
import { roomLogo, roomName } from '../../core/poker/rooms';
import {
  formatDateTime,
  formatInteger,
  formatMoney,
  formatSignedMoney,
} from '../../shared/format/format';
import { Button } from '../../shared/ui/button/button';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { Confetti } from '../../shared/ui/effects/confetti';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { Icon } from '../../shared/ui/icon/icon';
import { ChartMarker, LineChart, LinePoint } from '../../shared/ui/line-chart/line-chart';
import {
  ScoutComposition,
  ScoutOpponent,
  ScoutingReportComponent,
} from '../../shared/ui/scouting-report/scouting-report';
import {
  HighlightMoment,
  SessionHighlights,
} from '../../shared/ui/session-highlights/session-highlights';
import { TiltHeatmapComponent } from '../../shared/ui/tilt-heatmap/tilt-heatmap';
import { TiltAnalysis, TiltZone } from '../cash-sessions/cash-sessions-api';
import { DebriefPanel } from '../coaching/debrief-panel';
import { HandReplayPage } from '../hands/hand-replay-page';
import { StatRate } from '../statistics/statistics-api';
import { KeyMoment, ScoutingReport, TournamentDetail, TournamentsApi } from './tournaments-api';

type LoadState = 'loading' | 'ready' | 'notFound' | 'error';
type StackUnit = 'bigBlinds' | 'chips';

const PENDING_REFRESH_MS = 3000;

/** Session stats shown for one tournament: the common ones, descriptive only. */
const SESSION_STATS = ['vpip', 'pfr', 'threeBet', 'steal', 'cbetFlop', 'wentToShowdown'] as const;

@Component({
  selector: 'app-tournament-detail',
  imports: [
    TranslocoDirective,
    RouterLink,
    Button,
    Confetti,
    EmptyState,
    Icon,
    LineChart,
    Spotlight,
    DebriefPanel,
    ScoutingReportComponent,
    SessionHighlights,
    HandReplayPage,
    TiltHeatmapComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'page-enter', '(window:keydown)': 'onEscape($event)' },
  templateUrl: './tournament-detail.html',
  styleUrl: './tournament-detail.scss',
})
export class TournamentDetailPage {
  private readonly api = inject(TournamentsApi);
  private readonly router = inject(Router);
  private readonly language = inject(LanguageService);
  private readonly transloco = inject(TranslocoService);

  /** Route parameter (component input binding). */
  readonly id = input.required<string>();

  protected readonly state = signal<LoadState>('loading');
  protected readonly detail = signal<TournamentDetail | null>(null);
  protected readonly tilt = signal<TiltAnalysis | null>(null);
  protected readonly unit = signal<StackUnit>('bigBlinds');
  protected readonly icons = { ArrowLeft, CircleAlert, LoaderCircle, Play, Radar, X };
  protected readonly sessionStats = SESSION_STATS;

  // Hand replay drawer
  protected readonly drawerHandId = signal<string | null>(null);
  protected readonly drawerOpen = signal(false);

  // Scouting report
  protected readonly scoutingReport = signal<ScoutingReport | null>(null);

  private readonly locale = computed(() => this.language.current());
  private readonly currency = computed(() => this.detail()?.tournament.currency ?? 'EUR');
  private request = 0;
  private refreshTimer: ReturnType<typeof setTimeout> | undefined;

  protected readonly winnings = computed(() => {
    const result = this.detail()?.tournament.result;
    return !result || result.prizeWinnings === null || result.bountyWinnings === null
      ? null
      : result.prizeWinnings + result.bountyWinnings;
  });

  protected readonly celebrate = computed(() => {
    const result = this.detail()?.tournament.result;
    return result?.status === 'known' && (result.profit ?? 0) > 0;
  });

  /** Key moments numbered in play order: the same number on the chart and in the list. */
  protected readonly moments = computed(() =>
    (this.detail()?.keyMoments ?? []).map((moment, i) => ({ moment, number: i + 1 })),
  );

  /** Same data, pre-formatted for the visual highlights strip. */
  protected readonly highlights = computed<HighlightMoment[]>(() =>
    this.moments().map(({ moment: k, number }) => ({
      number,
      handId: k.handId,
      heroCards: k.heroCards ? this.parseCards(k.heroCards) : [],
      label: this.transloco.translate('pages.tournaments.detail.handTitle', {
        index: k.index,
        level: k.level,
      }),
      netBb: this.signedBigBlinds(k.netBigBlinds),
      positive: k.netChips > 0,
      kindLabel: this.transloco.translate(
        'pages.tournaments.detail.moments.kinds.' + this.swingKind(k),
      ),
      stageLabel: this.transloco.translate('pages.tournaments.detail.moments.stages.' + k.stage),
      shareLabel: this.share(k),
    })),
  );

  /** Number of entries visible in the hand attribution data. */
  protected readonly entries = computed(() => {
    const stack = this.detail()?.stack ?? [];
    const seen = new Set(stack.map((p) => p.entryNumber).filter((n) => n !== null));
    return seen.size;
  });

  /** Chart point indices where a re-entry starts (entry number changes). */
  protected readonly entryBreaks = computed(() => {
    const stack = this.detail()?.stack ?? [];
    const breaks: number[] = [];
    for (let i = 1; i < stack.length; i++) {
      if (
        stack[i].entryNumber !== null &&
        stack[i - 1].entryNumber !== null &&
        stack[i].entryNumber !== stack[i - 1].entryNumber
      ) {
        breaks.push(i);
      }
    }
    return breaks;
  });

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

  protected readonly scoutOpponents = computed<ScoutOpponent[]>(() => {
    const report = this.scoutingReport();
    if (!report) return [];
    const t = (key: string) => this.transloco.translate(`pages.tournaments.detail.scouting.${key}`);
    return report.opponents.map((o) => ({
      id: o.id,
      name: o.name,
      hands: o.hands,
      type: o.type,
      confidence: o.confidence,
      vpipRate: o.vpipRate,
      pfrRate: o.pfrRate,
      af: o.aggressionFrequency,
      cbetFlopRate: o.cbetFlopRate,
      threeBetRate: o.threeBetRate,
      wtsdRate: o.wtsdRate,
      typeLabel: t('types.' + o.type),
      confidenceLabel: t('confidence.' + o.confidence),
    }));
  });

  protected readonly scoutComposition = computed<ScoutComposition>(() => {
    const report = this.scoutingReport();
    if (!report) return { total: 0, segments: [] };
    const c = report.composition;
    const t = (key: string) =>
      this.transloco.translate(`pages.tournaments.detail.scouting.types.${key}`);
    return {
      total: c.total,
      segments: [
        { type: 'shark' as const, count: c.shark, label: t('shark') },
        { type: 'tag' as const, count: c.tag, label: t('tag') },
        { type: 'lag' as const, count: c.lag, label: t('lag') },
        { type: 'nit' as const, count: c.nit, label: t('nit') },
        { type: 'callingStation' as const, count: c.callingStation, label: t('callingStation') },
        { type: 'maniac' as const, count: c.maniac, label: t('maniac') },
        { type: 'unknown' as const, count: c.unknown, label: t('unknown') },
      ],
    };
  });

  protected readonly chart = computed(() => {
    const detail = this.detail();
    if (!detail) {
      return { points: [] as LinePoint[], markers: [] as ChartMarker[] };
    }
    const unit = this.unit();
    const locale = this.locale();
    const integer = new Intl.NumberFormat(locale);
    const bb = new Intl.NumberFormat(locale, { maximumFractionDigits: 1 });
    const points: LinePoint[] = detail.stack.map((p) => ({
      x: p.index,
      y: unit === 'chips' ? p.stack : p.stackInBigBlinds,
      label: this.handTitle(p.index, p.level),
      details: [`${integer.format(p.stack)} · ${bb.format(p.stackInBigBlinds)} BB`],
    }));
    const positionOf = new Map(detail.stack.map((p, i) => [p.index, i]));
    const markers: ChartMarker[] = this.moments()
      .filter(({ moment }) => positionOf.has(moment.index))
      .map(({ moment, number }) => ({
        pointIndex: positionOf.get(moment.index)!,
        label: String(number),
        tone: moment.netChips >= 0 ? 'positive' : 'negative',
      }));
    // Add re-entry markers on the chart.
    for (const breakIdx of this.entryBreaks()) {
      const entryNum = detail.stack[breakIdx]?.entryNumber;
      if (entryNum !== null && entryNum !== undefined) {
        markers.push({
          pointIndex: breakIdx,
          label: `E${entryNum}`,
          tone: 'neutral',
        });
      }
    }
    return { points, markers };
  });

  protected readonly formats = computed(() => {
    const locale = this.locale();
    const unit = this.unit();
    const integer = new Intl.NumberFormat(locale, { maximumFractionDigits: 0 });
    const bb = new Intl.NumberFormat(locale, { maximumFractionDigits: 1 });
    return {
      stack: (value: number) =>
        unit === 'chips' ? integer.format(value) : `${bb.format(value)} BB`,
    };
  });

  constructor() {
    effect(() => {
      // Only the signals read here trigger a reload: load() reads state it also writes, untracked.
      const id = this.id();
      untracked(() => void this.load(id));
    });
    inject(DestroyRef).onDestroy(() => clearTimeout(this.refreshTimer));
  }

  protected retry(): void {
    void this.load(this.id());
  }

  protected money(value: number | null): string {
    return formatMoney(value, this.currency(), this.locale());
  }

  protected signedMoney(value: number | null): string {
    return formatSignedMoney(value, this.currency(), this.locale());
  }

  protected integer(value: number | null): string {
    return formatInteger(value, this.locale());
  }

  protected date(value: string | null): string {
    return formatDateTime(value, this.locale());
  }

  protected duration(minutes: number | null): string {
    if (minutes === null) {
      return '—';
    }
    const hours = Math.floor(minutes / 60);
    const rest = String(minutes % 60).padStart(2, '0');
    return hours > 0 ? `${hours} h ${rest}` : `${minutes} min`;
  }

  protected rate(stat: StatRate): string {
    return stat.rate === null
      ? '—'
      : new Intl.NumberFormat(this.locale(), {
          style: 'percent',
          maximumFractionDigits: 1,
        }).format(stat.rate);
  }

  protected signedBigBlinds(value: number): string {
    return `${new Intl.NumberFormat(this.locale(), {
      maximumFractionDigits: 1,
      signDisplay: 'exceptZero',
    }).format(value)} BB`;
  }

  protected share(moment: KeyMoment): string {
    return new Intl.NumberFormat(this.locale(), {
      style: 'percent',
      maximumFractionDigits: 0,
      signDisplay: 'exceptZero',
    }).format(moment.stackShare);
  }

  protected bigBlinds(value: number): string {
    return `${new Intl.NumberFormat(this.locale(), { maximumFractionDigits: 0 }).format(value)} BB`;
  }

  /** Double-up, bust or a plain swing: said from the numbers, not guessed. */
  protected swingKind(moment: KeyMoment): 'doubleUp' | 'bust' | 'gain' | 'loss' {
    if (moment.stackShare <= -1) {
      return 'bust';
    }
    if (moment.stackShare >= 1) {
      return 'doubleUp';
    }
    return moment.netChips > 0 ? 'gain' : 'loss';
  }

  protected readonly roomLogo = roomLogo;
  protected readonly roomName = roomName;

  /** Open the replay drawer; Ctrl/Cmd+click falls through to browser navigation. */
  protected openHand(handId: string, event: MouseEvent): void {
    if (event.ctrlKey || event.metaKey || event.shiftKey) return;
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

  protected sign(value: number | null): 'positive' | 'negative' | 'neutral' {
    return value === null || value === 0 ? 'neutral' : value > 0 ? 'positive' : 'negative';
  }

  protected tiltZoneClass(zone: TiltZone): string {
    return `tilt-zone--${zone.toLowerCase()}`;
  }

  protected parseCards(heroCards: string): string[] {
    const cards: string[] = [];
    for (let i = 0; i + 1 < heroCards.length; i += 2) {
      cards.push(heroCards.slice(i, i + 2));
    }
    return cards;
  }

  private handTitle(index: number, level: number): string {
    return this.transloco.translate('pages.tournaments.detail.handTitle', { index, level });
  }

  protected navigateToOpponent(opponentId: string): void {
    void this.router.navigate(['/opponents', opponentId]);
  }

  private async load(id: string): Promise<void> {
    clearTimeout(this.refreshTimer);
    const request = ++this.request;
    if (this.detail()?.tournament.id !== id) {
      this.detail.set(null);
      this.tilt.set(null);
      this.state.set('loading');
    }
    try {
      const [detail, tiltResult, scoutingResult] = await Promise.all([
        this.api.get(id),
        this.api.getTilt(id).catch(() => null),
        this.api.getScouting(id).catch(() => null),
      ]);
      if (request !== this.request) {
        return;
      }
      this.detail.set(detail);
      this.tilt.set(tiltResult);
      this.scoutingReport.set(scoutingResult);
      this.state.set('ready');
      if (detail.pendingHands > 0) {
        this.refreshTimer = setTimeout(() => void this.load(id), PENDING_REFRESH_MS);
      }
    } catch (error) {
      if (request === this.request) {
        this.state.set(
          error instanceof HttpErrorResponse && error.status === 404 ? 'notFound' : 'error',
        );
      }
    }
  }
}
