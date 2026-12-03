import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';

@Component({
  selector: 'app-achievements-widget',
  imports: [TranslocoDirective, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'glass' },
  template: `
    <ng-container *transloco="let t; prefix: 'pages.dashboard.achievementsWidget'">
      <header class="widget-header">
        <h3 class="widget-title">🏆 {{ t('title') }}</h3>
        <span class="widget-count">{{ count() }}/{{ total() }}</span>
        <a class="widget-link" routerLink="/achievements">{{ t('more') }}</a>
      </header>
      <div class="badge-grid">
        @for (a of displayedAchievements(); track a.key) {
          <div
            class="badge"
            [class.badge--locked]="!unlocked().has(a.key)"
            [class.badge--gold]="a.tier === 'gold' && unlocked().has(a.key)"
            [attr.title]="a.key"
          >
            {{ a.icon }}
          </div>
        }
      </div>
    </ng-container>
  `,
  styles: `
    :host {
      display: block;
      padding: var(--space-4) var(--space-5);
    }

    .widget-header {
      display: flex;
      align-items: baseline;
      gap: var(--space-2);
      margin-bottom: var(--space-3);
    }

    .widget-title {
      font-size: var(--font-size-md);
      font-weight: var(--font-weight-semibold);
      margin: 0;
    }

    .widget-count {
      font-size: var(--font-size-sm);
      color: var(--text-secondary);
      font-variant-numeric: tabular-nums;
    }

    .widget-link {
      margin-left: auto;
      font-size: var(--font-size-sm);
      text-decoration: none;
      color: var(--text-secondary);

      &:hover {
        text-decoration: underline;
        color: var(--text-primary);
      }
    }

    .badge-grid {
      display: grid;
      grid-template-columns: repeat(4, 1fr);
      gap: var(--space-2);
      justify-items: center;
    }

    .badge {
      width: 2.5rem;
      height: 2.5rem;
      border-radius: 50%;
      display: flex;
      align-items: center;
      justify-content: center;
      font-size: 1.25rem;
      background: color-mix(in srgb, var(--surface-secondary) 50%, transparent);
      transition:
        transform var(--motion-fast) var(--easing-standard),
        box-shadow var(--motion-fast) var(--easing-standard);

      &:hover {
        transform: scale(1.15);
      }
    }

    .badge--locked {
      opacity: 0.25;
      filter: grayscale(1);

      &:hover {
        transform: none;
      }
    }

    .badge--gold {
      box-shadow: 0 0 10px color-mix(in srgb, #f1c40f 35%, transparent);

      &:hover {
        box-shadow: 0 0 16px color-mix(in srgb, #f1c40f 50%, transparent);
      }
    }
  `,
})
export class AchievementsWidget {
  readonly achievements = input.required<readonly { key: string; icon: string; tier: string }[]>();
  readonly unlocked = input.required<ReadonlySet<string>>();
  readonly count = input.required<number>();
  readonly total = input.required<number>();

  protected readonly displayedAchievements = computed(() => this.achievements().slice(0, 8));
}
