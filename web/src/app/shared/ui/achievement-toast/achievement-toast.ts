import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  signal,
} from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';

import { AchievementService } from '../../../core/achievements/achievement.service';
import { AchievementDef } from '../../../core/achievements/achievements';

const DISPLAY_MS = 4000;

/**
 * Floating toast that shows newly unlocked achievements one by one.
 * Auto-dismisses after 4 seconds. Placed in the shell, outside the main content.
 */
@Component({
  selector: 'app-achievement-toast',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective],
  host: { class: 'achievement-toast-host' },
  template: `
    <ng-container *transloco="let t; prefix: 'achievements'">
      @if (current(); as achievement) {
        <div class="toast glass" [attr.data-tier]="achievement.tier" role="status">
          <span class="toast__icon">{{ achievement.icon }}</span>
          <div class="toast__body">
            <span class="toast__label">{{ t('unlocked') }}</span>
            <span class="toast__name">{{ t(achievement.key + '.name') }}</span>
          </div>
        </div>
      }
    </ng-container>
  `,
  styles: `
    :host {
      position: fixed;
      bottom: var(--space-6);
      left: 50%;
      translate: -50% 0;
      z-index: 9000;
      pointer-events: none;
    }

    .toast {
      display: flex;
      align-items: center;
      gap: var(--space-3);
      padding: var(--space-3) var(--space-5);
      border-radius: var(--radius-lg);
      border: 1px solid color-mix(in srgb, var(--accent-primary) 30%, transparent);
      box-shadow:
        0 8px 32px rgba(0 0 0 / 0.3),
        0 0 20px color-mix(in srgb, var(--accent-primary) 15%, transparent);
      animation: toast-in var(--motion-base) var(--easing-emphasized);
      white-space: nowrap;
      pointer-events: auto;
    }

    .toast[data-tier='gold'] {
      border-color: color-mix(in srgb, #fbbf24 40%, transparent);
      box-shadow:
        0 8px 32px rgba(0 0 0 / 0.3),
        0 0 24px color-mix(in srgb, #fbbf24 20%, transparent);
    }

    .toast__icon {
      font-size: 1.75rem;
      line-height: 1;
      animation: icon-bounce var(--motion-slow) var(--easing-emphasized);
    }

    .toast__body {
      display: flex;
      flex-direction: column;
    }

    .toast__label {
      font-size: var(--font-size-xs);
      font-weight: var(--font-weight-semibold);
      text-transform: uppercase;
      letter-spacing: 0.06em;
      color: var(--accent-primary);
    }

    .toast__name {
      font-family: var(--font-display);
      font-size: var(--font-size-md);
      font-weight: var(--font-weight-semibold);
      color: var(--text-primary);
    }

    @keyframes toast-in {
      from {
        opacity: 0;
        transform: translateY(20px) scale(0.9);
      }
    }

    @keyframes icon-bounce {
      0% {
        transform: scale(0);
      }
      50% {
        transform: scale(1.3);
      }
      100% {
        transform: scale(1);
      }
    }

    @media (prefers-reduced-motion: reduce) {
      .toast,
      .toast__icon {
        animation: none;
      }
    }
  `,
})
export class AchievementToast {
  private readonly achievements = inject(AchievementService);
  private readonly queue = signal<AchievementDef[]>([]);
  protected readonly current = signal<AchievementDef | null>(null);
  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));

    effect(() => {
      const newlyUnlocked = this.achievements.newlyUnlocked();
      if (newlyUnlocked.length === 0) return;
      this.queue.update((q) => [...q, ...newlyUnlocked]);
      this.achievements.clearNew();
      if (!this.current()) {
        this.showNext();
      }
    });
  }

  private showNext(): void {
    const q = this.queue();
    if (q.length === 0) {
      this.current.set(null);
      return;
    }
    const [next, ...rest] = q;
    this.queue.set(rest);
    this.current.set(next);
    this.timer = setTimeout(() => this.showNext(), DISPLAY_MS);
  }
}
