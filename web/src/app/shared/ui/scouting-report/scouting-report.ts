import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';

export type ScoutPlayerType =
  'unknown' | 'nit' | 'tag' | 'lag' | 'callingStation' | 'maniac' | 'shark';

export interface ScoutOpponent {
  readonly id: string | null;
  readonly name: string;
  readonly hands: number;
  readonly type: ScoutPlayerType;
  readonly confidence: string;
  readonly vpipRate: number;
  readonly pfrRate: number;
  readonly af: number;
  readonly cbetFlopRate: number | null;
  readonly threeBetRate: number;
  readonly wtsdRate: number;
  /** Translated label for the player type (e.g. "LAG", "Nit"). */
  readonly typeLabel: string;
  /** Translated label for the confidence level (e.g. "High", "Low"). */
  readonly confidenceLabel: string;
}

export interface ScoutComposition {
  readonly total: number;
  readonly segments: readonly {
    readonly type: ScoutPlayerType;
    readonly count: number;
    readonly label: string;
  }[];
}

@Component({
  selector: 'app-scouting-report',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'scouting' },
  template: `
    <div class="composition">
      @for (seg of composition().segments; track seg.type) {
        @if (seg.count > 0) {
          <span
            class="composition__segment"
            [attr.data-type]="seg.type"
            [style.--share.%]="(seg.count / composition().total) * 100"
          >
            {{ seg.label }} ({{ seg.count }})
          </span>
        }
      }
    </div>

    <div class="composition-bar">
      @for (seg of composition().segments; track seg.type) {
        @if (seg.count > 0) {
          <span
            class="composition-bar__slice"
            [attr.data-type]="seg.type"
            [style.flex-grow]="seg.count"
          ></span>
        }
      }
    </div>

    <div class="opponents">
      @for (opp of opponents(); track opp.name) {
        <button
          type="button"
          class="opp-card glass"
          [attr.data-type]="opp.type"
          [class.opp-card--linked]="!!opp.id"
          (click)="opp.id ? opponentClick.emit(opp.id) : null"
        >
          <div class="opp-card__head">
            <span class="opp-card__name">{{ opp.name }}</span>
            <span class="opp-card__type" [attr.data-type]="opp.type">{{ opp.typeLabel }}</span>
          </div>
          <div class="opp-card__stats numeric">
            <span class="opp-card__stat" [attr.title]="'VPIP'">{{ pct(opp.vpipRate) }}</span>
            <span class="opp-card__sep">/</span>
            <span class="opp-card__stat" [attr.title]="'PFR'">{{ pct(opp.pfrRate) }}</span>
            <span class="opp-card__sep">/</span>
            <span class="opp-card__stat" [attr.title]="'AF'">{{ af(opp.af) }}</span>
          </div>
          <div class="opp-card__extra numeric">
            <span [attr.title]="'3-Bet'">3B: {{ pct(opp.threeBetRate) }}</span>
            @if (opp.cbetFlopRate !== null) {
              <span [attr.title]="'C-Bet flop'">CB: {{ pct(opp.cbetFlopRate) }}</span>
            }
            <span [attr.title]="'WTSD'">SD: {{ pct(opp.wtsdRate) }}</span>
          </div>
          <span class="opp-card__hands">{{ opp.hands }} hands</span>
        </button>
      }
    </div>
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: var(--space-3);
    }

    // Composition summary pills
    .composition {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
    }

    .composition__segment {
      padding: var(--space-1) var(--space-3);
      border-radius: var(--radius-pill);
      font-size: var(--font-size-xs);
      font-weight: var(--font-weight-semibold);

      &[data-type='nit'] {
        background: color-mix(in srgb, #6b7280 18%, transparent);
        color: #9ca3af;
      }
      &[data-type='tag'] {
        background: color-mix(in srgb, #3b82f6 18%, transparent);
        color: #60a5fa;
      }
      &[data-type='lag'] {
        background: color-mix(in srgb, #f59e0b 18%, transparent);
        color: #fbbf24;
      }
      &[data-type='callingStation'] {
        background: color-mix(in srgb, #ef4444 18%, transparent);
        color: #f87171;
      }
      &[data-type='maniac'] {
        background: color-mix(in srgb, #dc2626 18%, transparent);
        color: #ef4444;
      }
      &[data-type='shark'] {
        background: color-mix(in srgb, #10b981 18%, transparent);
        color: #34d399;
      }
      &[data-type='unknown'] {
        background: color-mix(in srgb, var(--text-muted) 18%, transparent);
        color: var(--text-muted);
      }
    }

    // Composition stacked bar
    .composition-bar {
      display: flex;
      height: 0.5rem;
      border-radius: var(--radius-pill);
      overflow: hidden;
      animation: bar-reveal 0.5s var(--easing-standard) both;
    }

    .composition-bar__slice {
      transition: flex-grow 0.5s var(--easing-standard);

      &[data-type='nit'] {
        background: #6b7280;
      }
      &[data-type='tag'] {
        background: #3b82f6;
      }
      &[data-type='lag'] {
        background: #f59e0b;
      }
      &[data-type='callingStation'] {
        background: #ef4444;
      }
      &[data-type='maniac'] {
        background: #dc2626;
      }
      &[data-type='shark'] {
        background: #10b981;
      }
      &[data-type='unknown'] {
        background: var(--text-muted);
        opacity: 0.4;
      }
    }

    @keyframes bar-reveal {
      from {
        opacity: 0;
        transform: scaleX(0.4);
      }
    }

    // Opponent cards grid
    .opponents {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(11rem, 1fr));
      gap: var(--space-3);
    }

    .opp-card {
      display: flex;
      flex-direction: column;
      gap: var(--space-1);
      padding: var(--space-3);
      border: 1px solid var(--border-subtle);
      border-radius: var(--radius-md);
      background: none;
      font: inherit;
      text-align: left;
      cursor: default;
      animation: card-enter 0.3s var(--easing-standard) both;
      animation-delay: calc(var(--i, 0) * 40ms);
      transition:
        transform var(--motion-fast),
        box-shadow var(--motion-fast);
    }

    .opp-card--linked {
      cursor: pointer;

      &:hover {
        transform: translateY(-2px);
        box-shadow: 0 4px 16px color-mix(in srgb, var(--shadow-color) 10%, transparent);
      }

      &:focus-visible {
        outline: 2px solid var(--focus-ring);
        outline-offset: 2px;
      }
    }

    @keyframes card-enter {
      from {
        opacity: 0;
        transform: translateY(8px);
      }
    }

    .opp-card__head {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: var(--space-2);
    }

    .opp-card__name {
      font-weight: var(--font-weight-semibold);
      font-size: var(--font-size-sm);
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
    }

    .opp-card__type {
      flex: none;
      padding: 1px var(--space-1);
      border-radius: var(--radius-sm);
      font-size: 0.625rem;
      font-weight: var(--font-weight-semibold);
      text-transform: uppercase;
      letter-spacing: 0.03em;

      &[data-type='nit'] {
        background: color-mix(in srgb, #6b7280 18%, transparent);
        color: #9ca3af;
      }
      &[data-type='tag'] {
        background: color-mix(in srgb, #3b82f6 18%, transparent);
        color: #60a5fa;
      }
      &[data-type='lag'] {
        background: color-mix(in srgb, #f59e0b 18%, transparent);
        color: #fbbf24;
      }
      &[data-type='callingStation'] {
        background: color-mix(in srgb, #ef4444 18%, transparent);
        color: #f87171;
      }
      &[data-type='maniac'] {
        background: color-mix(in srgb, #dc2626 18%, transparent);
        color: #ef4444;
      }
      &[data-type='shark'] {
        background: color-mix(in srgb, #10b981 18%, transparent);
        color: #34d399;
      }
      &[data-type='unknown'] {
        background: color-mix(in srgb, var(--text-muted) 18%, transparent);
        color: var(--text-muted);
      }
    }

    .opp-card__stats {
      display: flex;
      align-items: baseline;
      gap: 2px;
      font-size: var(--font-size-lg);
      font-weight: var(--font-weight-semibold);
      letter-spacing: -0.02em;
    }

    .opp-card__sep {
      color: var(--text-muted);
      font-size: var(--font-size-sm);
    }

    .opp-card__extra {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
      color: var(--text-secondary);
      font-size: var(--font-size-xs);
    }

    .opp-card__hands {
      color: var(--text-muted);
      font-size: 0.625rem;
    }

    @media (prefers-reduced-motion: reduce) {
      .composition-bar {
        animation: none;
      }

      .opp-card {
        animation: none;
      }
    }
  `,
})
export class ScoutingReportComponent {
  readonly opponents = input.required<readonly ScoutOpponent[]>();
  readonly composition = input.required<ScoutComposition>();
  readonly opponentClick = output<string>();

  protected pct(rate: number): string {
    return `${Math.round(rate * 100)}`;
  }

  protected af(rate: number): string {
    return rate.toFixed(1);
  }
}
