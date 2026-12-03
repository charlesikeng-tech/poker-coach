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

import { BillingService } from '../../core/billing/billing.service';
import { LanguageService } from '../../core/i18n/language.service';
import { Button } from '../../shared/ui/button/button';
import { CoachingQa } from '../../shared/ui/coaching-qa/coaching-qa';
import { Icon } from '../../shared/ui/icon/icon';
import { PlanLock } from '../../shared/ui/plan-lock/plan-lock';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { coachDate, coachPanelIcons, coachWrite } from './coach-panel-utils';
import { CoachingApi, PhaseStrategy, notWrittenYet } from './coaching-api';

type PanelState =
  | { readonly kind: 'loading' }
  | { readonly kind: 'empty' }
  | { readonly kind: 'ready'; readonly advice: PhaseStrategy }
  | { readonly kind: 'failed' };

@Component({
  selector: 'app-phase-strategy-panel',
  imports: [TranslocoDirective, RouterLink, PlanLock, Button, Icon, CoachingQa, Spotlight],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './phase-strategy-panel.html',
  styleUrls: ['./coach-panel.scss'],
})
export class PhaseStrategyPanel {
  private readonly api = inject(CoachingApi);
  private readonly language = inject(LanguageService);
  protected readonly billing = inject(BillingService);

  protected readonly state = signal<PanelState>({ kind: 'loading' });
  protected readonly writing = signal(false);
  protected readonly writeError = signal<string | null>(null);
  protected readonly icons = coachPanelIcons;
  protected readonly activePhase = signal<'early' | 'middle' | 'late'>('early');

  protected readonly reportText = computed(() => {
    const s = this.state();
    if (s.kind !== 'ready') return '';
    const a = s.advice;
    const phaseTexts = a.phases.map((p) =>
      [p.headline, ...p.instructions, p.rangeAdvice ?? ''].join('\n'),
    );
    return [a.title, a.summary, ...phaseTexts].join('\n');
  });

  constructor() {
    effect(() => {
      this.language.current();
      untracked(() => void this.load());
    });
  }

  async load(): Promise<void> {
    this.state.set({ kind: 'loading' });
    this.writeError.set(null);
    try {
      const advice = await this.api.phaseStrategy(this.language.current());
      this.state.set({ kind: 'ready', advice });
    } catch (error) {
      this.state.set({ kind: notWrittenYet(error) ? 'empty' : 'failed' });
    }
  }

  protected async write(): Promise<void> {
    await coachWrite(this.writing, this.writeError, async () => {
      const advice = await this.api.writePhaseStrategy(this.language.current());
      this.state.set({ kind: 'ready', advice });
    });
  }

  protected setPhase(phase: 'early' | 'middle' | 'late'): void {
    this.activePhase.set(phase);
  }

  protected readonly date = coachDate(this.language);
}
