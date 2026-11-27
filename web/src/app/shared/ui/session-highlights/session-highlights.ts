import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

import { PlayingCard } from '../playing-card/playing-card';

/** Pre-formatted moment data: the parent handles i18n and number formatting. */
export interface HighlightMoment {
  readonly number: number;
  readonly handId: string;
  readonly heroCards: readonly string[];
  /** Pre-formatted hand label, e.g. "Hand #12 · L4". */
  readonly label: string;
  /** Pre-formatted signed BB swing, e.g. "+12.5 BB". */
  readonly netBb: string;
  readonly positive: boolean;
  /** Pre-translated kind, e.g. "Double-up", "Bust". */
  readonly kindLabel: string;
  /** Pre-translated stage, e.g. "Showdown" (optional, tournament only). */
  readonly stageLabel?: string;
  /** Pre-formatted stack share, e.g. "+58%" (optional, tournament only). */
  readonly shareLabel?: string;
}

/**
 * Horizontal scrollable strip of key moment cards.
 * Pure presentation: the parent maps its domain model to `HighlightMoment`.
 */
@Component({
  selector: 'app-session-highlights',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PlayingCard],
  host: { class: 'session-highlights' },
  template: `
    <div class="strip" role="list">
      @for (m of moments(); track m.number; let i = $index) {
        <a
          class="moment glass list-stagger"
          [style.--i]="i"
          [class.moment--positive]="m.positive"
          [class.moment--negative]="!m.positive"
          [href]="'/hands/' + m.handId"
          (click)="onMomentClick(m.handId, $event)"
          role="listitem"
        >
          <span class="moment__badge">{{ m.number }}</span>
          <span class="moment__cards">
            @for (card of m.heroCards; track $index) {
              <app-playing-card [card]="card" size="small" />
            }
          </span>
          <span class="moment__swing numeric">{{ m.netBb }}</span>
          <span class="moment__kind">{{ m.kindLabel }}</span>
          @if (m.stageLabel) {
            <span class="moment__stage">{{ m.stageLabel }}</span>
          }
          @if (m.shareLabel) {
            <span class="moment__share">{{ m.shareLabel }}</span>
          }
          <span class="moment__label">{{ m.label }}</span>
        </a>
      }
    </div>
  `,
  styles: `
    :host {
      display: block;
    }

    .strip {
      position: relative;
      display: flex;
      gap: var(--space-3);
      overflow-x: auto;
      padding: var(--space-2) var(--space-1);
      scroll-snap-type: x proximity;
      scrollbar-width: thin;
    }

    // Connecting line behind the moment cards.
    .strip::before {
      content: '';
      position: absolute;
      top: 2.2rem;
      left: 1rem;
      right: 1rem;
      height: 2px;
      background: linear-gradient(
        90deg,
        transparent,
        var(--border-default) 5%,
        var(--border-default) 95%,
        transparent
      );
      pointer-events: none;
    }

    .moment {
      position: relative;
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: var(--space-2);
      min-width: 7.5rem;
      padding: var(--space-4) var(--space-3) var(--space-3);
      scroll-snap-align: start;
      cursor: pointer;
      color: inherit;
      text-decoration: none;
      transition:
        transform var(--motion-fast) var(--easing-standard),
        box-shadow var(--motion-fast) var(--easing-standard),
        border-color var(--motion-fast) var(--easing-standard);

      &:hover {
        transform: translateY(-4px);
        box-shadow: 0 8px 24px rgba(0 0 0 / 0.25);
        border-color: var(--swing, var(--border-strong));
      }

      &:focus-visible {
        outline: 2px solid var(--focus-ring);
      }
    }

    .moment--positive {
      --swing: var(--success);
    }

    .moment--negative {
      --swing: var(--danger);
    }

    .moment__badge {
      display: grid;
      place-items: center;
      width: 1.75rem;
      height: 1.75rem;
      border: 2px solid var(--swing, var(--border-default));
      border-radius: 50%;
      background: color-mix(in srgb, var(--swing, var(--accent-primary)) 12%, transparent);
      color: var(--swing, var(--text-primary));
      font-family: var(--font-display);
      font-size: var(--font-size-xs);
      font-weight: var(--font-weight-semibold);
    }

    .moment__cards {
      display: flex;
      gap: 2px;
    }

    .moment__swing {
      font-family: var(--font-display);
      font-size: var(--font-size-md);
      font-weight: var(--font-weight-semibold);
      color: var(--swing, var(--text-primary));
    }

    .moment__kind {
      font-size: var(--font-size-xs);
      font-weight: var(--font-weight-medium);
      color: var(--text-secondary);
    }

    .moment__stage {
      font-size: var(--font-size-xs);
      color: var(--text-muted);
    }

    .moment__share {
      font-size: var(--font-size-xs);
      color: var(--swing, var(--text-muted));
      font-weight: var(--font-weight-medium);
    }

    .moment__label {
      font-size: 0.65rem;
      color: var(--text-muted);
      white-space: nowrap;
    }

    @media (prefers-reduced-motion: reduce) {
      .moment {
        animation: none !important;
      }
    }
  `,
})
export class SessionHighlights {
  readonly moments = input.required<readonly HighlightMoment[]>();
  readonly momentClick = output<{ handId: string; event: MouseEvent }>();

  protected onMomentClick(handId: string, event: MouseEvent): void {
    if (event.ctrlKey || event.metaKey || event.shiftKey) return;
    event.preventDefault();
    this.momentClick.emit({ handId, event });
  }
}
