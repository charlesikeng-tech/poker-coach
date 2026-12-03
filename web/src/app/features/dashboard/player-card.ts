import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';

@Component({
  selector: 'app-player-card',
  imports: [TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'glass' },
  template: `
    <ng-container *transloco="let t; prefix: 'pages.dashboard.profile'">
      <div class="profile-top">
        <div class="avatar" [attr.data-plan]="plan()">
          {{ initials() }}
        </div>
        <div class="profile-info">
          <span class="name">{{ displayName() }}</span>
          <span class="plan-badge" [attr.data-plan]="plan()">⭐ {{ t('level.' + plan()) }}</span>
        </div>
        <div class="deco-cards" aria-hidden="true">
          @for (card of decoCards; track card.rank) {
            <div class="deco-card" [style.--i]="$index">
              <span class="deco-card__rank" [class]="card.color">{{ card.rank }}</span>
              <span class="deco-card__suit" [class]="card.color">{{ card.suit }}</span>
            </div>
          }
        </div>
      </div>
      <div class="profile-stats">
        <div class="profile-stat">
          <span class="profile-stat__value" [attr.data-sign]="roiSign()">
            {{ formatPercent()(roi30d()) }}
          </span>
          <span class="profile-stat__label">{{ t('roi30d') }}</span>
        </div>
        <div class="profile-stat">
          <span class="profile-stat__value numeric">
            {{ formatInt()(handsPlayed()) }}
          </span>
          <span class="profile-stat__label">{{ t(countLabelKey()) }}</span>
        </div>
      </div>
    </ng-container>
  `,
  styles: `
    :host {
      display: block;
      padding: var(--space-5);
      position: relative;
      overflow: hidden;
    }

    .profile-top {
      display: flex;
      align-items: center;
      gap: var(--space-3);
      margin-bottom: var(--space-4);
      position: relative;
    }

    .avatar {
      width: 48px;
      height: 48px;
      border-radius: 50%;
      background: linear-gradient(
        135deg,
        var(--accent-primary),
        color-mix(in srgb, var(--accent-primary) 60%, #d4a147)
      );
      display: flex;
      align-items: center;
      justify-content: center;
      font-weight: var(--font-weight-bold);
      font-size: var(--font-size-md);
      color: var(--surface-primary);
      flex-shrink: 0;
      box-shadow: 0 0 16px color-mix(in srgb, var(--accent-primary) 30%, transparent);
    }

    .profile-info {
      display: flex;
      flex-direction: column;
      gap: 2px;
      min-width: 0;
    }

    .name {
      font-weight: var(--font-weight-semibold);
      font-size: var(--font-size-md);
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
    }

    .plan-badge {
      font-size: var(--font-size-xs);
      color: var(--accent-primary);
    }

    /* ── Decorative poker cards ───────────────────────────────── */

    .deco-cards {
      position: absolute;
      right: -4px;
      top: 50%;
      transform: translateY(-50%);
      width: 110px;
      height: 60px;
    }

    .deco-card {
      position: absolute;
      width: 36px;
      height: 50px;
      border-radius: 4px;
      background: linear-gradient(145deg, #faf8f0, #e8e4d8);
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      line-height: 1;
      box-shadow: 0 2px 8px rgba(0, 0, 0, 0.3);
      right: calc(var(--i) * 20px);
      transform: rotate(calc((var(--i) - 1.5) * -8deg));
      animation: card-appear 0.4s var(--easing-emphasized) calc(var(--i) * 80ms + 200ms) backwards;
    }

    .deco-card__rank {
      font-size: 0.85rem;
      font-weight: 700;
    }

    .deco-card__suit {
      font-size: 0.7rem;
      margin-top: -2px;
    }

    .deco-card .red {
      color: #c0392b;
    }

    .deco-card .black {
      color: #1a1a2e;
    }

    @keyframes card-appear {
      from {
        opacity: 0;
        transform: translateY(20px) rotate(0deg);
      }
    }

    /* ── Stats row ────────────────────────────────────────────── */

    .profile-stats {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: var(--space-3);
      padding-top: var(--space-3);
      border-top: 1px solid var(--border-subtle);
    }

    .profile-stat {
      text-align: center;
    }

    .profile-stat__value {
      display: block;
      font-family: var(--font-display);
      font-size: var(--font-size-xl);
      font-weight: var(--font-weight-semibold);
      font-variant-numeric: tabular-nums;
    }

    .profile-stat__value[data-sign='positive'] {
      color: var(--success);
      text-shadow: 0 0 20px color-mix(in srgb, var(--success) 25%, transparent);
    }

    .profile-stat__value[data-sign='negative'] {
      color: var(--danger);
      text-shadow: 0 0 20px color-mix(in srgb, var(--danger) 20%, transparent);
    }

    .profile-stat__label {
      display: block;
      margin-top: 2px;
      font-size: var(--font-size-xs);
      color: var(--text-muted);
      text-transform: uppercase;
      letter-spacing: 0.05em;
    }

    @media (prefers-reduced-motion: reduce) {
      .deco-card {
        animation: none;
      }
    }
  `,
})
export class PlayerCard {
  readonly displayName = input.required<string>();
  readonly plan = input<string>('starter');
  readonly roi30d = input<number | null>(null);
  readonly handsPlayed = input<number>(0);
  readonly countLabelKey = input<string>('handsPlayed');
  readonly formatPercent = input.required<(v: number | null) => string>();
  readonly formatInt = input.required<(v: number | null) => string>();

  protected readonly decoCards = [
    { rank: 'A', suit: '♠', color: 'black' },
    { rank: 'K', suit: '♥', color: 'red' },
    { rank: 'Q', suit: '♦', color: 'red' },
    { rank: 'J', suit: '♣', color: 'black' },
  ];

  protected readonly initials = computed(() => {
    const name = this.displayName();
    const parts = name.trim().split(/\s+/);
    if (parts.length >= 2) return (parts[0][0] + parts[1][0]).toUpperCase();
    return name.substring(0, 2).toUpperCase();
  });

  protected readonly roiSign = computed(() => {
    const v = this.roi30d();
    if (v === null || v === 0) return null;
    return v > 0 ? 'positive' : 'negative';
  });
}
