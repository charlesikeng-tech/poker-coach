import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';

import { Reliability, reliability } from '../../stats/reliability';

/**
 * Inline badge indicating how reliable a stat rate is given its sample size.
 *
 * Shows nothing when reliability is `high` (confident) or `none` (no data at all).
 * Only `low` (< 10) and `medium` (10–29) render a visual cue.
 */
@Component({
  selector: 'app-reliability-badge',
  standalone: true,
  imports: [TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t; prefix: 'shared.reliability'">
      @if (level() === 'low' || level() === 'medium') {
        <span
          class="badge"
          [class.badge--low]="level() === 'low'"
          [class.badge--medium]="level() === 'medium'"
          [attr.title]="t(level() + 'Tooltip', { n: opportunities() })"
          role="img"
          [attr.aria-label]="t(level() + 'Tooltip', { n: opportunities() })"
        >
          {{ t(level()) }}
        </span>
      }
    </ng-container>
  `,
  styles: `
    .badge {
      display: inline-flex;
      align-items: center;
      gap: 2px;
      padding: 1px var(--space-2);
      border-radius: var(--radius-pill);
      font-size: var(--font-size-2xs, 0.625rem);
      font-weight: var(--font-weight-semibold);
      line-height: 1.4;
      letter-spacing: 0.03em;
      text-transform: uppercase;
      white-space: nowrap;
      vertical-align: middle;
    }

    .badge--low {
      background: color-mix(in srgb, var(--danger) 14%, transparent);
      color: var(--danger);
    }

    .badge--medium {
      background: color-mix(in srgb, var(--warning) 14%, transparent);
      color: var(--warning);
    }
  `,
})
export class ReliabilityBadge {
  readonly opportunities = input.required<number>();

  protected readonly level = computed<Reliability>(() => reliability(this.opportunities()));
}
