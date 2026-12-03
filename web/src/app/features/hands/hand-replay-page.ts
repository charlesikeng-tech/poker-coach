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
import { HttpErrorResponse } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import {
  ArrowLeft,
  Bookmark,
  BookmarkCheck,
  BotMessageSquare,
  ChevronFirst,
  ChevronLast,
  ChevronLeft,
  ChevronRight,
  CircleAlert,
  Loader,
  Pause,
  Play,
  StepBack,
  StepForward,
  UserRound,
} from 'lucide';

import { LanguageService } from '../../core/i18n/language.service';
import { formatDateTime } from '../../shared/format/format';
import { Button } from '../../shared/ui/button/button';
import { CoachingQa } from '../../shared/ui/coaching-qa/coaching-qa';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { Icon } from '../../shared/ui/icon/icon';
import { PokerTable, TableSeat, TableView } from '../../shared/ui/poker-table/poker-table';
import { PokerPosition } from '../statistics/statistics-api';
import { TournamentsApi } from '../tournaments/tournaments-api';
import {
  CommentaryVerdict,
  HandCommentary,
  HandReplay,
  HandsApi,
  ReplayAction,
  ReplaySeat,
  Street,
} from './hands-api';
import { Frame, SeatState, buildFrames, isPost, streetTotal, tableAt } from './replay';

type LoadState = 'loading' | 'ready' | 'notFound' | 'error';
type Unit = 'bigBlinds' | 'chips';

/** Autoplay pacing at 1×: a new street and the result get time for their animations to land. */
const PACE_MS = { action: 950, street: 1300 } as const;
export const SPEEDS = [0.5, 1, 2] as const;
type Speed = (typeof SPEEDS)[number];

/** Poker abbreviations: the same in every language. */
const POSITION_LABELS: Record<PokerPosition, string> = {
  utg: 'UTG',
  utg1: 'UTG+1',
  utg2: 'UTG+2',
  lojack: 'LJ',
  hijack: 'HJ',
  cutoff: 'CO',
  button: 'BTN',
  smallBlind: 'SB',
  bigBlind: 'BB',
};

const STREET_BUTTONS: readonly (Street | 'showdown')[] = [
  'preflop',
  'flop',
  'turn',
  'river',
  'showdown',
];

@Component({
  selector: 'app-hand-replay-page',
  imports: [
    TranslocoDirective,
    RouterLink,
    Button,
    CoachingQa,
    EmptyState,
    Icon,
    PokerTable,
    Spotlight,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.page-enter]': "mode() === 'page'", '(window:keydown)': 'onKey($event)' },
  templateUrl: './hand-replay-page.html',
  styleUrl: './hand-replay-page.scss',
})
export class HandReplayPage {
  private readonly api = inject(HandsApi);
  private readonly tournaments = inject(TournamentsApi);
  private readonly language = inject(LanguageService);
  private readonly transloco = inject(TranslocoService);

  /** Route parameter (component input binding), or set by a parent (drawer mode). */
  readonly id = input.required<string>();
  /** 'page' (default): full page with back link and hand navigation. 'drawer': embedded in a panel. */
  readonly mode = input<'page' | 'drawer'>('page');

  protected readonly state = signal<LoadState>('loading');
  protected readonly hand = signal<HandReplay | null>(null);
  protected readonly frameIndex = signal(0);
  protected readonly playing = signal(false);
  protected readonly unit = signal<Unit>('bigBlinds');
  protected readonly speed = signal<Speed>(1);
  protected readonly speeds = SPEEDS;
  /** Key moments of the hand's tournament, in play order. */
  private readonly keyMoments = signal<readonly { handId: string; index: number }[]>([]);
  private keyMomentsTournament: string | null = null;

  protected readonly streetButtons = STREET_BUTTONS;
  /** AI hand commentary state. */
  protected readonly commentary = signal<HandCommentary | null>(null);
  protected readonly commentaryLoading = signal(false);
  protected readonly commentaryError = signal<string | null>(null);

  /** Bookmark state. */
  protected readonly bookmarked = signal(false);
  protected readonly bookmarkLoading = signal(false);

  /** False when the hand is trivial (hero fold preflop or walk) — hides the generate button. */
  protected readonly commentaryAvailable = computed(() => {
    const hand = this.hand();
    if (!hand) return false;
    const hero = hand.seats.find((s) => s.isHero);
    if (!hero) return false;
    const heroActions = hand.actions.filter(
      (a) =>
        a.seatNumber === hero.seatNumber &&
        a.kind !== 'postSmallBlind' &&
        a.kind !== 'postBigBlind' &&
        a.kind !== 'postAnte',
    );
    // Walk: hero is BB, no voluntary action (everyone folded pre).
    if (heroActions.length === 0) return false;
    // Hero folded preflop with no other voluntary action.
    if (
      heroActions.length === 1 &&
      heroActions[0].kind === 'fold' &&
      heroActions[0].street === 'preflop'
    )
      return false;
    return true;
  });

  protected readonly commentaryReportText = computed(() => {
    const c = this.commentary();
    if (!c) return '';
    return [`Verdict: ${c.verdict}`, c.analysis, c.suggestion ? `Suggestion: ${c.suggestion}` : '']
      .filter(Boolean)
      .join('\n\n');
  });

  protected readonly handQaSuggestions = [
    'Was there a better line here?',
    'What range should I have in this spot?',
    'How should I adjust against this opponent type?',
  ];

  protected readonly icons = {
    ArrowLeft,
    Bookmark,
    BookmarkCheck,
    BotMessageSquare,
    ChevronFirst,
    ChevronLast,
    ChevronLeft,
    ChevronRight,
    CircleAlert,
    Loader,
    Pause,
    Play,
    StepBack,
    StepForward,
    UserRound,
  };

  private readonly locale = computed(() => this.language.current());
  private request = 0;
  private timer: ReturnType<typeof setTimeout> | undefined;

  protected readonly frames = computed(() => {
    const hand = this.hand();
    return hand ? buildFrames(hand) : [];
  });

  protected readonly frame = computed<Frame | null>(() => this.frames()[this.frameIndex()] ?? null);

  protected readonly table = computed(() => {
    const hand = this.hand();
    const frame = this.frame();
    return hand && frame ? tableAt(hand, frame) : null;
  });

  protected readonly heroSeat = computed(
    () => this.hand()?.seats.find((s) => s.isHero)?.seatNumber ?? 1,
  );

  /** Frames where a street starts: marks on the timeline. */
  protected readonly streetMarks = computed(() =>
    this.frames()
      .map((f, i) => ({ f, i }))
      .filter(({ f, i }) => i > 0 && f.actionIndex === null)
      .map(({ f, i }) => ({ index: i, street: f.street })),
  );

  /** The seat whose action is shown: highlighted at the table. */
  protected readonly actingSeat = computed(() => {
    const hand = this.hand();
    const index = this.frame()?.actionIndex;
    return hand && index !== null && index !== undefined ? hand.actions[index].seatNumber : null;
  });

  /** What the felt draws for the current frame. */
  protected readonly tableView = computed<TableView>(() => {
    const hand = this.hand()!;
    const frame = this.frame();
    const table = this.table();
    this.locale(); // labels follow the language
    const t = (key: string, params?: Record<string, unknown>) =>
      this.transloco.translate(`pages.hand.${key}`, params);
    const acting = this.actingSeat();
    const isResult = frame?.isResult ?? false;
    const seats: TableSeat[] = hand.seats.map((seat) => {
      const state = table?.seats.get(seat.seatNumber);
      const folded = state?.folded ?? false;
      return {
        seatNumber: seat.seatNumber,
        label: seat.isHero
          ? t('you')
          : seat.isDealt
            ? seat.opponentName || this.positionLabel(seat) || t('player')
            : t('sittingOut'),
        sublabel: seat.isHero ? this.positionLabel(seat) : this.positionLabel(seat),
        isHero: seat.isHero,
        out: !seat.isDealt,
        stack: state?.stack ?? seat.stack,
        bet: state?.bet ?? 0,
        cards: this.cardsOf(seat, folded),
        folded,
        allIn: (state?.allIn ?? false) && !isResult,
        acting: acting === seat.seatNumber,
        won: isResult ? seat.collected : 0,
      };
    });
    const index = frame?.actionIndex;
    const action = index !== null && index !== undefined ? hand.actions[index] : null;
    return {
      dealKey: hand.handId,
      maxSeats: hand.maxSeats,
      heroSeat: this.heroSeat(),
      buttonSeat: hand.buttonSeat,
      seats,
      board: hand.board.slice(0, frame?.boardCount ?? 0),
      pot: table?.pot ?? 0,
      bubble: action
        ? {
            key: index!,
            seatNumber: action.seatNumber,
            text:
              t('actions.' + action.kind, { amount: this.actionAmount(index!) }) +
              (action.isAllIn ? ` · ${t('allIn')}` : ''),
            kind: action.isAllIn ? 'allIn' : action.kind,
          }
        : null,
      payouts: isResult ? hand.seats.filter((s) => s.collected > 0).map((s) => s.seatNumber) : [],
    };
  });

  /** The log: voluntary actions grouped by street, with their index in the hand. */
  protected readonly log = computed(() => {
    const hand = this.hand();
    if (!hand) {
      return [];
    }
    const streets: { street: Street; actions: { action: ReplayAction; index: number }[] }[] = [];
    hand.actions.forEach((action, index) => {
      if (isPost(action)) {
        return;
      }
      let group = streets.at(-1);
      if (!group || group.street !== action.street) {
        group = { street: action.street, actions: [] };
        streets.push(group);
      }
      group.actions.push({ action, index });
    });
    return streets;
  });

  protected readonly heroResult = computed(() => {
    const hand = this.hand();
    const hero = hand?.seats.find((s) => s.isHero);
    if (!hand || !hero) {
      return null;
    }
    const invested = hand.actions
      .filter((a) => a.seatNumber === hero.seatNumber)
      .reduce((sum, a) => sum + a.amount, 0);
    return hero.collected - invested;
  });

  /** This hand's key-moment number, and the key moments before and after it in play order. */
  protected readonly keyMoment = computed(() => {
    const hand = this.hand();
    const moments = this.keyMoments();
    if (!hand) {
      return null;
    }
    const position = moments.findIndex((m) => m.handId === hand.handId);
    return {
      number: position >= 0 ? position + 1 : null,
      previous: moments.filter((m) => m.index < hand.index).at(-1)?.handId ?? null,
      next: moments.find((m) => m.index > hand.index)?.handId ?? null,
    };
  });

  constructor() {
    effect(() => {
      // Only the signals read here trigger a reload: load() reads state it also writes, untracked.
      const id = this.id();
      untracked(() => void this.load(id));
    });
    inject(DestroyRef).onDestroy(() => this.stop());
  }

  protected readonly isCashGame = computed(() => this.hand()?.tournamentId === null);

  /** Hero equity bar: visible when allInEquity is available and at least one seat is all-in. */
  protected readonly equityPercent = computed(() => {
    const hand = this.hand();
    if (!hand?.allInEquity) return null;
    const table = this.table();
    if (!table) return null;
    const anyAllIn = [...table.seats.values()].some((s) => s.allIn);
    if (!anyAllIn) return null;
    return Math.round(hand.allInEquity * 100);
  });

  /** Formatter for animated figures; rebuilt when the unit or language changes. */
  protected readonly chipsFormat = computed(() => {
    const locale = this.locale();
    const unit = this.unit();
    const hand = this.hand();
    const bigBlind = hand?.bigBlind ?? 1;
    const cash = hand?.tournamentId === null;
    const integer = new Intl.NumberFormat(locale, { maximumFractionDigits: 0 });
    const euros = new Intl.NumberFormat(locale, { style: 'currency', currency: 'EUR' });
    const bb = new Intl.NumberFormat(locale, { maximumFractionDigits: 1 });
    return (value: number | null) =>
      value === null
        ? '—'
        : unit === 'chips'
          ? cash
            ? euros.format(value / 100)
            : integer.format(value)
          : `${bb.format(value / bigBlind)} BB`;
  });

  protected amount(chips: number): string {
    const hand = this.hand();
    if (this.unit() === 'chips' || !hand) {
      if (this.isCashGame()) {
        return new Intl.NumberFormat(this.locale(), { style: 'currency', currency: 'EUR' }).format(
          chips / 100,
        );
      }
      return new Intl.NumberFormat(this.locale()).format(chips);
    }
    return `${new Intl.NumberFormat(this.locale(), { maximumFractionDigits: 1 }).format(chips / hand.bigBlind)} BB`;
  }

  protected signedAmount(chips: number): string {
    const sign = chips > 0 ? '+' : chips < 0 ? '−' : '';
    return sign + this.amount(Math.abs(chips));
  }

  protected date(value: string): string {
    return formatDateTime(value, this.locale());
  }

  protected positionLabel(seat: ReplaySeat): string {
    return seat.position ? POSITION_LABELS[seat.position] : '';
  }

  protected seatState(seatNumber: number): SeatState | undefined {
    return this.table()?.seats.get(seatNumber);
  }

  protected seatOf(seatNumber: number): ReplaySeat | undefined {
    return this.hand()?.seats.find((s) => s.seatNumber === seatNumber);
  }

  /** "raise to" total for a raise, the amount added otherwise. */
  protected actionAmount(index: number): string {
    const hand = this.hand();
    if (!hand) {
      return '';
    }
    const action = hand.actions[index];
    return this.amount(action.kind === 'raise' ? streetTotal(hand, index) : action.amount);
  }

  /** Cards a seat shows on this frame: the hero's always, the others' only once revealed. */
  protected cardsOf(seat: ReplaySeat, folded: boolean): readonly (string | null)[] {
    if (!seat.isDealt || (folded && !seat.isHero)) {
      return [];
    }
    if (seat.isHero) {
      return seat.cards ?? [null, null];
    }
    return this.frame()?.isResult && seat.cards ? seat.cards : [null, null];
  }

  protected hasStreet(street: Street | 'showdown'): boolean {
    return this.frames().some((f) => f.street === street);
  }

  protected goToStreet(street: Street | 'showdown'): void {
    this.stop();
    const index = this.frames().findIndex((f) => f.street === street);
    if (index >= 0) {
      this.frameIndex.set(index);
    }
  }

  protected goTo(index: number): void {
    this.stop();
    this.frameIndex.set(Math.min(Math.max(index, 0), this.frames().length - 1));
  }

  /** Jumps to the frame right after an action from the log. */
  protected goToAction(actionIndex: number): void {
    this.goTo(this.frames().findIndex((f) => f.actionIndex === actionIndex));
  }

  protected togglePlay(): void {
    if (this.playing()) {
      this.stop();
      return;
    }
    if (this.frameIndex() >= this.frames().length - 1) {
      this.frameIndex.set(0);
    }
    this.playing.set(true);
    this.scheduleNext();
  }

  protected setSpeed(speed: Speed): void {
    this.speed.set(speed);
    if (this.playing()) {
      clearTimeout(this.timer);
      this.scheduleNext();
    }
  }

  /** Each step waits for the animations of the frame it lands on. */
  private scheduleNext(): void {
    const next = this.frames()[this.frameIndex() + 1];
    if (!next) {
      this.stop();
      return;
    }
    const pace = next.actionIndex === null ? PACE_MS.street : PACE_MS.action;
    this.timer = setTimeout(() => {
      this.frameIndex.update((i) => i + 1);
      this.scheduleNext();
    }, pace / this.speed());
  }

  protected onKey(event: KeyboardEvent): void {
    const target = event.target as HTMLElement | null;
    if (!this.hand() || target?.closest('input, select, textarea')) {
      return;
    }
    const last = this.frames().length - 1;
    const moves: Record<string, number> = {
      ArrowLeft: this.frameIndex() - 1,
      ArrowRight: this.frameIndex() + 1,
      Home: 0,
      End: last,
    };
    if (event.key in moves) {
      event.preventDefault();
      this.goTo(moves[event.key]);
    } else if (event.key === ' ' && !target?.closest('button, a')) {
      event.preventDefault();
      this.togglePlay();
    }
  }

  private stop(): void {
    clearTimeout(this.timer);
    this.timer = undefined;
    this.playing.set(false);
  }

  private async load(id: string): Promise<void> {
    this.stop();
    const request = ++this.request;
    this.state.set(this.hand() ? 'ready' : 'loading');
    try {
      const hand = await this.api.get(id);
      if (request !== this.request) {
        return;
      }
      this.hand.set(hand);
      this.frameIndex.set(0);
      this.state.set('ready');
      void this.loadCommentary(hand.handId);
      void this.loadBookmarkStatus(hand.handId);
      if (hand.tournamentId) {
        void this.loadKeyMoments(hand.tournamentId);
      }
    } catch (error) {
      if (request === this.request) {
        this.hand.set(null);
        this.state.set(
          error instanceof HttpErrorResponse && error.status === 404 ? 'notFound' : 'error',
        );
      }
    }
  }

  /** Once per tournament: the key moments only give navigation, the replay never waits for them. */
  private async loadKeyMoments(tournamentId: string): Promise<void> {
    if (this.keyMomentsTournament === tournamentId) {
      return;
    }
    this.keyMomentsTournament = tournamentId;
    this.keyMoments.set([]);
    try {
      const detail = await this.tournaments.get(tournamentId);
      if (this.keyMomentsTournament === tournamentId) {
        this.keyMoments.set(detail.keyMoments.map((m) => ({ handId: m.handId, index: m.index })));
      }
    } catch {
      this.keyMomentsTournament = null;
    }
  }

  protected retry(): void {
    void this.load(this.id());
  }

  /** Loads cached commentary (free). Called after the hand loads. */
  private async loadCommentary(handId: string): Promise<void> {
    this.commentary.set(null);
    this.commentaryError.set(null);
    try {
      const cached = await this.api.getCommentary(handId, this.language.current());
      if (this.hand()?.handId === handId) {
        this.commentary.set(cached);
      }
    } catch {
      // 404 = no commentary yet, that's normal.
    }
  }

  /** Loads the saved bookmark status (free). Called after the hand loads. */
  private async loadBookmarkStatus(handId: string): Promise<void> {
    this.bookmarked.set(false);
    try {
      const result = await this.api.getBookmarkStatus(handId);
      if (this.hand()?.handId === handId) {
        this.bookmarked.set(result.bookmarked);
      }
    } catch {
      // 404 = never bookmarked, that's normal.
    }
  }

  /** Toggles the bookmark for the current hand. */
  protected async toggleBookmark(): Promise<void> {
    const hand = this.hand();
    if (!hand || this.bookmarkLoading()) return;

    this.bookmarkLoading.set(true);
    const wasBookmarked = this.bookmarked();
    try {
      const result = wasBookmarked
        ? await this.api.removeBookmark(hand.handId)
        : await this.api.addBookmark(hand.handId);
      if (this.hand()?.handId === hand.handId) {
        this.bookmarked.set(result.bookmarked);
      }
    } catch {
      // Keep the previous state on error.
    } finally {
      this.bookmarkLoading.set(false);
    }
  }

  /** Generates AI commentary (costs credits). */
  protected async generateCommentary(): Promise<void> {
    const hand = this.hand();
    if (!hand || this.commentaryLoading()) return;

    this.commentaryLoading.set(true);
    this.commentaryError.set(null);
    try {
      const result = await this.api.generateCommentary(hand.handId, this.language.current());
      if (this.hand()?.handId === hand.handId) {
        this.commentary.set(result);
      }
    } catch (error) {
      if (this.hand()?.handId === hand.handId) {
        if (error instanceof HttpErrorResponse) {
          const code = error.error?.code;
          this.commentaryError.set(
            code === 'PLAN_REQUIRED'
              ? 'proRequired'
              : code === 'PLAN_LIMIT_REACHED' || code === 'COACHING_DAILY_LIMIT'
                ? 'limitReached'
                : 'error',
          );
        } else {
          this.commentaryError.set('error');
        }
      }
    } finally {
      this.commentaryLoading.set(false);
    }
  }

  protected verdictClass(verdict: CommentaryVerdict): string {
    return verdict === 'well_played' ? 'positive' : verdict === 'mistake' ? 'negative' : 'neutral';
  }
}
