import { ChangeDetectionStrategy, Component, computed, inject, OnInit } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { TranslocoDirective } from '@jsverse/transloco';
import { Award } from 'lucide';

import { AchievementService } from '../../core/achievements/achievement.service';
import { ACHIEVEMENTS, AchievementSnapshot } from '../../core/achievements/achievements';
import { Icon } from '../../shared/ui/icon/icon';
import { PageHeader } from '../../shared/ui/page-header/page-header';

@Component({
  selector: 'app-achievements-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, PageHeader, Icon],
  host: { class: 'page-enter' },
  template: `
    <ng-container *transloco="let t; prefix: 'achievements'">
      <app-page-header [heading]="t('title')" [description]="t('description')" />

      <div class="progress-bar glass">
        <div class="progress-bar__fill" [style.width.%]="progressPercent()"></div>
        <span class="progress-bar__label">
          {{ t('progress', { current: unlocked().size, total: total }) }}
        </span>
      </div>

      <div class="grid">
        @for (a of achievements; track a.key; let i = $index) {
          <div
            class="badge glass list-stagger"
            [style.--i]="i"
            [attr.data-tier]="a.tier"
            [class.badge--locked]="!unlocked().has(a.key)"
          >
            <span class="badge__icon">{{ a.icon }}</span>
            <span class="badge__name">{{ t(a.key + '.name') }}</span>
            <span class="badge__desc">{{ t(a.key + '.desc') }}</span>
            @if (!unlocked().has(a.key)) {
              <span class="badge__lock">
                <app-icon [icon]="icons.Award" />
              </span>
            }
          </div>
        }
      </div>
    </ng-container>
  `,
  styles: `
    :host {
      display: block;
    }

    .progress-bar {
      position: relative;
      height: 2.5rem;
      margin-bottom: var(--space-6);
      border-radius: var(--radius-lg);
      overflow: hidden;
    }

    .progress-bar__fill {
      position: absolute;
      inset: 0;
      right: auto;
      background: linear-gradient(90deg, var(--accent-primary), var(--success));
      border-radius: var(--radius-lg);
      transition: width var(--motion-slow) var(--easing-emphasized);
      box-shadow: 0 0 16px color-mix(in srgb, var(--accent-primary) 30%, transparent);
    }

    .progress-bar__label {
      position: relative;
      display: flex;
      align-items: center;
      justify-content: center;
      height: 100%;
      font-family: var(--font-display);
      font-weight: var(--font-weight-semibold);
      font-size: var(--font-size-sm);
      color: var(--text-primary);
      text-shadow: 0 1px 4px rgba(0 0 0 / 0.3);
    }

    .grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(10rem, 1fr));
      gap: var(--space-4);
    }

    .badge {
      position: relative;
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: var(--space-2);
      padding: var(--space-5) var(--space-3);
      border-radius: var(--radius-lg);
      text-align: center;
      transition:
        transform var(--motion-fast) var(--easing-standard),
        box-shadow var(--motion-fast) var(--easing-standard);

      &:hover {
        transform: translateY(-3px);
        box-shadow: 0 8px 24px rgba(0 0 0 / 0.2);
      }
    }

    .badge[data-tier='gold']:not(.badge--locked) {
      border-color: color-mix(in srgb, #fbbf24 30%, transparent);
      box-shadow: 0 0 20px color-mix(in srgb, #fbbf24 12%, transparent);
    }

    .badge[data-tier='silver']:not(.badge--locked) {
      border-color: color-mix(in srgb, #94a3b8 30%, transparent);
    }

    .badge--locked {
      opacity: 0.4;
      filter: grayscale(0.8);
    }

    .badge__icon {
      font-size: 2.5rem;
      line-height: 1;
    }

    .badge__name {
      font-family: var(--font-display);
      font-size: var(--font-size-sm);
      font-weight: var(--font-weight-semibold);
      color: var(--text-primary);
    }

    .badge__desc {
      font-size: var(--font-size-xs);
      color: var(--text-muted);
      line-height: var(--line-height-body);
    }

    .badge__lock {
      position: absolute;
      top: var(--space-2);
      right: var(--space-2);
      color: var(--text-muted);
      --icon-size: 0.875rem;
    }
  `,
})
export class AchievementsPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly service = inject(AchievementService);
  protected readonly achievements = ACHIEVEMENTS;
  protected readonly total = ACHIEVEMENTS.length;
  protected readonly unlocked = this.service.unlocked;
  protected readonly icons = { Award };

  protected readonly progressPercent = computed(() => (this.unlocked().size / this.total) * 100);

  async ngOnInit(): Promise<void> {
    try {
      const snapshot = await firstValueFrom(
        this.http.get<AchievementSnapshot>('/api/achievements/snapshot'),
      );
      this.service.evaluate(snapshot);
    } catch {
      // Non-blocking: achievements just won't retroactively update.
    }
  }
}
