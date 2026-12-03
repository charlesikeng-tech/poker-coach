import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';

import { BillingService } from '../../core/billing/billing.service';
import { LanguageService } from '../../core/i18n/language.service';
import { Button } from '../../shared/ui/button/button';
import { CoachingQa } from '../../shared/ui/coaching-qa/coaching-qa';
import { Icon } from '../../shared/ui/icon/icon';
import { PlanLock } from '../../shared/ui/plan-lock/plan-lock';
import { PlayingCard } from '../../shared/ui/playing-card/playing-card';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { coachDate, coachPanelIcons, coachWrite } from './coach-panel-utils';
import { CoachingApi, Debrief, DebriefMoment, notWrittenYet } from './coaching-api';

/** Mirrors TournamentDebriefService.MinHands: below it the button explains instead of calling. */
export const MIN_DEBRIEF_HANDS = 20;

const debriefSuggestions = [
  'What should I have done differently in the biggest mistake?',
  'How can I improve my ICM decisions?',
];

type PanelState =
  | { readonly kind: 'loading' }
  | { readonly kind: 'empty' }
  | { readonly kind: 'ready'; readonly debrief: Debrief }
  | { readonly kind: 'failed' };

/**
 * The coach's debrief of one tournament (ADR-0012). Reading a stored debrief is free; writing one is a
 * paid model call, so it only happens when the player asks.
 */
@Component({
  selector: 'app-debrief-panel',
  imports: [
    TranslocoDirective,
    RouterLink,
    PlanLock,
    Button,
    Icon,
    PlayingCard,
    CoachingQa,
    Spotlight,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './debrief-panel.html',
  styleUrls: ['./coach-panel.scss', './debrief-panel.scss'],
})
export class DebriefPanel {
  private readonly api = inject(CoachingApi);
  private readonly language = inject(LanguageService);
  protected readonly billing = inject(BillingService);

  readonly tournamentId = input.required<string>();
  /** Hands the hero was dealt (the stack curve's length). */
  readonly handsDealt = input.required<number>();
  readonly pendingHands = input.required<number>();
  readonly handClick = output<{ handId: string; event: MouseEvent }>();

  protected readonly state = signal<PanelState>({ kind: 'loading' });
  protected readonly writing = signal(false);
  protected readonly writeError = signal<string | null>(null);
  protected readonly icons = coachPanelIcons;
  protected readonly minHands = MIN_DEBRIEF_HANDS;

  /** Why the button is disabled, as a translation key; null when the debrief can be written. */
  protected readonly blocked = computed(() =>
    this.pendingHands() > 0 ? 'pending' : this.handsDealt() < MIN_DEBRIEF_HANDS ? 'tooShort' : null,
  );

  /** Only the moments the coach commented, in play order. */
  protected readonly comments = computed(() => {
    const state = this.state();
    if (state.kind !== 'ready') return [];
    const moments = state.debrief.moments;
    return Array.isArray(moments) ? moments.filter((m) => m.note !== null) : [];
  });

  /** Full report text sent as context for Q&A. */
  protected readonly reportText = computed(() => {
    const s = this.state();
    if (s.kind !== 'ready') return '';
    const d = s.debrief;
    return [d.headline, d.story, ...d.strengths, ...d.workOn].join('\n');
  });

  protected readonly qaSuggestions = computed(() => {
    const s = this.state();
    return s.kind === 'ready' ? debriefSuggestions : [];
  });

  private request = 0;

  constructor() {
    effect(() => {
      const id = this.tournamentId();
      const language = this.language.current();
      untracked(() => void this.load(id, language));
    });
  }

  protected async write(): Promise<void> {
    if (this.blocked()) return;
    await coachWrite(this.writing, this.writeError, async () => {
      const debrief = await this.api.writeDebrief(this.tournamentId(), this.language.current());
      this.state.set({ kind: 'ready', debrief });
    });
  }

  /** Emit to parent drawer; Ctrl/Cmd+click falls through to browser navigation. */
  protected openHand(handId: string, event: MouseEvent): void {
    if (event.ctrlKey || event.metaKey || event.shiftKey) return;
    event.preventDefault();
    this.handClick.emit({ handId, event });
  }

  /** "M3" → 3: the same number as on the stack chart and in the key-moment list. */
  protected number(moment: DebriefMoment): string {
    return moment.ref.slice(1);
  }

  protected cards(text: string | null): readonly (string | null)[] {
    return text && text.length === 4 ? [text.slice(0, 2), text.slice(2)] : [null, null];
  }

  protected swing(moment: DebriefMoment): string {
    return `${new Intl.NumberFormat(this.language.current(), {
      maximumFractionDigits: 1,
      signDisplay: 'exceptZero',
    }).format(moment.netBigBlinds)} BB`;
  }

  protected equity(value: number): string {
    return new Intl.NumberFormat(this.language.current(), {
      style: 'percent',
      maximumFractionDigits: 0,
    }).format(value);
  }

  protected readonly date = coachDate(this.language);

  private async load(id: string, language: string): Promise<void> {
    const request = ++this.request;
    this.state.set({ kind: 'loading' });
    this.writeError.set(null);
    try {
      const debrief = await this.api.debrief(id, language);
      if (request === this.request) {
        this.state.set({ kind: 'ready', debrief });
      }
    } catch (error) {
      if (request === this.request) {
        this.state.set({ kind: notWrittenYet(error) ? 'empty' : 'failed' });
      }
    }
  }
}
