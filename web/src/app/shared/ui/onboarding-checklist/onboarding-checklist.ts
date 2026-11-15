import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  output,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { Check, ChevronDown, PartyPopper, X } from 'lucide';

import { Icon } from '../icon/icon';
import {
  ALL_STEPS,
  OnboardingService,
  type OnboardingStep,
} from '../../../core/onboarding/onboarding.service';

interface StepConfig {
  readonly key: OnboardingStep;
  readonly route: string;
}

const STEPS: readonly StepConfig[] = [
  { key: 'importHands', route: '/import' },
  { key: 'viewLeaks', route: '/leaks' },
  { key: 'getCoaching', route: '/coaching' },
  { key: 'tryDrill', route: '/training' },
  { key: 'checkOpponent', route: '/opponents' },
];

@Component({
  selector: 'app-onboarding-checklist',
  standalone: true,
  imports: [RouterLink, TranslocoDirective, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './onboarding-checklist.html',
  styleUrl: './onboarding-checklist.scss',
  host: {
    '[class.collapsed]': 'collapsed()',
    '[class.all-done]': 'allDone()',
  },
})
export class OnboardingChecklist {
  private readonly onboarding = inject(OnboardingService);
  readonly dismissed = output<void>();

  protected readonly icons = { Check, ChevronDown, X, PartyPopper };
  protected readonly steps = STEPS;
  protected readonly collapsed = signal(false);

  protected readonly progress = computed(() => this.onboarding.progress());
  protected readonly total = ALL_STEPS.length;
  protected readonly allDone = computed(() => this.progress() >= this.total);
  protected readonly progressPercent = computed(() => (this.progress() / this.total) * 100);

  /** SVG ring dimensions. */
  protected readonly ringRadius = 18;
  protected readonly ringCircumference = 2 * Math.PI * 18;
  protected readonly ringOffset = computed(
    () => this.ringCircumference * (1 - this.progress() / this.total),
  );

  protected isCompleted(step: OnboardingStep): boolean {
    return this.onboarding.isCompleted(step);
  }

  protected toggleCollapsed(): void {
    this.collapsed.update((v) => !v);
  }

  protected dismiss(): void {
    void this.onboarding.dismiss();
    this.dismissed.emit();
  }
}
