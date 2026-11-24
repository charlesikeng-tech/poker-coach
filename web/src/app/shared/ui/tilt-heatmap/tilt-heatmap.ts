import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

import { TiltSnapshot, TiltZone } from '../../../features/cash-sessions/cash-sessions-api';

const ZONE_COLORS: Record<TiltZone, string> = {
  aGame: 'var(--tilt-agame, #22c55e)',
  alert: 'var(--tilt-alert, #eab308)',
  tilting: 'var(--tilt-tilting, #f97316)',
  redZone: 'var(--tilt-redzone, #ef4444)',
  steam: 'var(--tilt-steam, #991b1b)',
};

@Component({
  selector: 'app-tilt-heatmap',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'img', '[attr.aria-label]': 'ariaLabel()' },
  template: `
    <svg
      [attr.viewBox]="'0 0 ' + (snapshots() ?? []).length + ' 1'"
      preserveAspectRatio="none"
      class="heatmap"
    >
      @for (seg of segments(); track seg.start) {
        <rect
          [attr.x]="seg.start"
          y="0"
          [attr.width]="seg.length"
          height="1"
          [attr.fill]="seg.color"
        />
      }
    </svg>
  `,
  styles: `
    :host {
      display: block;
      width: 100%;
      height: 8px;
      border-radius: 4px;
      overflow: hidden;
    }
    .heatmap {
      display: block;
      width: 100%;
      height: 100%;
    }
  `,
})
export class TiltHeatmapComponent {
  readonly snapshots = input.required<readonly TiltSnapshot[]>();
  readonly ariaLabel = input('Tilt heatmap');

  /** Merge consecutive same-zone snapshots into colored segments. */
  protected readonly segments = computed(() => {
    const snaps = this.snapshots() ?? [];
    if (snaps.length === 0) return [];

    const segs: { start: number; length: number; color: string }[] = [];
    let currentZone = snaps[0].zone;
    let start = 0;

    for (let i = 1; i <= snaps.length; i++) {
      const zone = i < snaps.length ? snaps[i].zone : null;
      if (zone !== currentZone) {
        segs.push({ start, length: i - start, color: ZONE_COLORS[currentZone] });
        if (zone !== null) {
          currentZone = zone;
          start = i;
        }
      }
    }

    return segs;
  });
}
