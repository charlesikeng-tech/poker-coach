import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  output,
  signal,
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
import { CoachingApi, SpinDebrief, SpinDebriefMoment, notWrittenYet } from './coaching-api';

export const MIN_SPIN_DEBRIEF_SPINS = 5;

const spinDebriefSuggestions = [
  'What are the most common mistakes in 3-max spots?',
  'How should I adjust my push/fold ranges?',
];

type PanelState =
  | { readonly kind: 'loading' }
  | { readonly kind: 'empty' }
  | { readonly kind: 'ready'; readonly debrief: SpinDebrief }
  | { readonly kind: 'failed' };

@Component({
  selector: 'app-spin-debrief-panel',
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
  templateUrl: './spin-debrief-panel.html',
  styleUrls: ['./coach-panel.scss', './debrief-panel.scss'],
})
export class SpinDebriefPanel {
  private readonly api = inject(CoachingApi);
  private readonly language = inject(LanguageService);
  protected readonly billing = inject(BillingService);

  readonly sessionId = input.required<string>();
  readonly spinCount = input.required<number>();
  readonly handClick = output<string>();

  protected readonly state = signal<PanelState>({ kind: 'empty' });
  protected readonly writing = signal(false);
  protected readonly writeError = signal<string | null>(null);
  protected readonly icons = coachPanelIcons;
  protected readonly minSpins = MIN_SPIN_DEBRIEF_SPINS;

  protected readonly blocked = computed(() =>
    this.spinCount() < MIN_SPIN_DEBRIEF_SPINS ? 'tooFew' : null,
  );

  protected readonly comments = computed(() => {
    const state = this.state();
    return state.kind === 'ready' ? state.debrief.moments.filter((m) => m.note !== null) : [];
  });

  protected readonly reportText = computed(() => {
    const s = this.state();
    if (s.kind !== 'ready') return '';
    const d = s.debrief;
    return [d.headline, d.story, ...d.strengths, ...d.workOn].join('\n');
  });

  protected readonly qaSuggestions = computed(() => {
    const s = this.state();
    return s.kind === 'ready' ? spinDebriefSuggestions : [];
  });

  async load(): Promise<void> {
    this.state.set({ kind: 'loading' });
    this.writeError.set(null);
    try {
      const debrief = await this.api.spinDebrief(this.sessionId(), this.language.current());
      this.state.set({ kind: 'ready', debrief });
    } catch (error) {
      this.state.set({ kind: notWrittenYet(error) ? 'empty' : 'failed' });
    }
  }

  protected async write(): Promise<void> {
    if (this.blocked()) return;
    await coachWrite(this.writing, this.writeError, async () => {
      const debrief = await this.api.writeSpinDebrief(this.sessionId(), this.language.current());
      this.state.set({ kind: 'ready', debrief });
    });
  }

  /** Emit to parent drawer; Ctrl/Cmd+click falls through to browser navigation. */
  protected openHand(handId: string, event: MouseEvent): void {
    if (event.ctrlKey || event.metaKey || event.shiftKey) return;
    event.preventDefault();
    this.handClick.emit(handId);
  }

  protected number(moment: SpinDebriefMoment): string {
    return moment.ref.slice(1);
  }

  protected cards(text: string | null): readonly (string | null)[] {
    return text && text.length === 4 ? [text.slice(0, 2), text.slice(2)] : [null, null];
  }

  protected swing(moment: SpinDebriefMoment): string {
    return `${new Intl.NumberFormat(this.language.current(), {
      maximumFractionDigits: 1,
      signDisplay: 'exceptZero',
    }).format(moment.netBigBlinds)} BB`;
  }

  protected readonly date = coachDate(this.language);
}
