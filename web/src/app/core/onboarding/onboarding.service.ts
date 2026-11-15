import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SessionService } from '../auth/session.service';

export type OnboardingStep =
  'importHands' | 'viewLeaks' | 'getCoaching' | 'tryDrill' | 'checkOpponent';

export const ALL_STEPS: readonly OnboardingStep[] = [
  'importHands',
  'viewLeaks',
  'getCoaching',
  'tryDrill',
  'checkOpponent',
];

@Injectable({ providedIn: 'root' })
export class OnboardingService {
  private readonly http = inject(HttpClient);
  private readonly session = inject(SessionService);

  /** Locally tracked completed steps — synced from session + local completions. */
  private readonly completedSet = signal<ReadonlySet<OnboardingStep>>(new Set());
  private readonly dismissed = signal(false);

  /** Whether the checklist is visible. */
  readonly visible = computed(() => {
    const user = this.session.user();
    if (!user) return false;
    if (this.dismissed()) return false;
    // All steps done → hide
    if (this.completedSet().size >= ALL_STEPS.length) return false;
    return true;
  });

  readonly completedSteps = computed(() => this.completedSet());
  readonly progress = computed(() => this.completedSet().size);
  readonly total = ALL_STEPS.length;

  /** Call once after session.load() resolves. */
  sync(): void {
    const user = this.session.user();
    if (!user?.onboarding) {
      this.dismissed.set(user?.onboarding === null);
      return;
    }
    this.completedSet.set(new Set(user.onboarding.completedSteps as OnboardingStep[]));
    this.dismissed.set(false);
  }

  isCompleted(step: OnboardingStep): boolean {
    return this.completedSet().has(step);
  }

  async complete(step: OnboardingStep): Promise<void> {
    if (this.dismissed() || this.completedSet().has(step)) return;

    // Optimistic update
    const next = new Set(this.completedSet());
    next.add(step);
    this.completedSet.set(next);

    try {
      await firstValueFrom(this.http.post(`/api/me/onboarding/${step}`, null));
    } catch {
      // Rollback on failure
      const rollback = new Set(this.completedSet());
      rollback.delete(step);
      this.completedSet.set(rollback);
    }
  }

  async dismiss(): Promise<void> {
    this.dismissed.set(true);
    try {
      await firstValueFrom(this.http.post('/api/me/onboarding/dismiss', null));
    } catch {
      this.dismissed.set(false);
    }
  }
}
