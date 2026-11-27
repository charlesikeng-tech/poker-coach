import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

export interface RadarAxis {
  readonly label: string;
  /** 0–100 score: 100 = perfectly within reference range. */
  readonly score: number;
}

/** Internal coordinate space: the chart is drawn at center 100,100 with radius 80. */
const CENTER = 100;
const RADIUS = 80;
const RINGS = 4;
const LABEL_OFFSET = 16;

/**
 * The viewBox extends beyond the 200×200 grid to give room for axis labels and scores.
 * -45 -20 → 45px left padding, 20px top padding.
 * 290×245 → labels up to ~40px past the grid edge are visible on all sides.
 */
const VIEWBOX = '-45 -20 290 245';

/**
 * SVG radar chart showing 5–8 skill dimensions as a filled polygon.
 * Scores are 0–100; the reference zone is the outer ring.
 * Fully responsive via viewBox; no external styles needed.
 */
@Component({
  selector: 'app-skill-radar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'skill-radar' },
  template: `
    <svg [attr.viewBox]="viewbox" [attr.aria-label]="ariaLabel()" role="img" class="radar-svg">
      <!-- Grid rings -->
      @for (ring of rings; track ring) {
        <polygon [attr.points]="gridRing(ring)" class="radar-ring" />
      }

      <!-- Axis lines -->
      @for (axis of axisLines(); track $index) {
        <line
          [attr.x1]="center"
          [attr.y1]="center"
          [attr.x2]="axis.x"
          [attr.y2]="axis.y"
          class="radar-axis"
        />
      }

      <!-- Player polygon -->
      <polygon [attr.points]="playerPolygon()" class="radar-player" />
      <polygon [attr.points]="playerPolygon()" class="radar-player-stroke" />

      <!-- Score dots -->
      @for (dot of playerDots(); track $index) {
        <circle [attr.cx]="dot.x" [attr.cy]="dot.y" r="3" class="radar-dot" />
      }

      <!-- Labels -->
      @for (lbl of labels(); track $index) {
        <text
          [attr.x]="lbl.x"
          [attr.y]="lbl.y"
          [attr.text-anchor]="lbl.anchor"
          [attr.dominant-baseline]="lbl.baseline"
          class="radar-label"
        >
          {{ lbl.text }}
        </text>
        <text
          [attr.x]="lbl.x"
          [attr.y]="lbl.y + 12"
          [attr.text-anchor]="lbl.anchor"
          [attr.dominant-baseline]="lbl.baseline"
          class="radar-score"
        >
          {{ lbl.score }}
        </text>
      }
    </svg>
  `,
  styles: `
    :host {
      display: block;
    }
    .radar-svg {
      width: 100%;
      max-width: 320px;
      height: auto;
      margin: 0 auto;
      display: block;
    }
    .radar-ring {
      fill: none;
      stroke: var(--surface-border, rgba(255 255 255 / 0.08));
      stroke-width: 0.75;
    }
    .radar-axis {
      stroke: var(--surface-border, rgba(255 255 255 / 0.06));
      stroke-width: 0.5;
    }
    .radar-player {
      fill: var(--accent-primary, #34d399);
      fill-opacity: 0.18;
    }
    .radar-player-stroke {
      fill: none;
      stroke: var(--accent-primary, #34d399);
      stroke-width: 1.5;
      stroke-linejoin: round;
    }
    .radar-dot {
      fill: var(--accent-primary, #34d399);
    }
    .radar-label {
      fill: var(--text-secondary, rgba(255 255 255 / 0.7));
      font-size: 9px;
      font-family: var(--font-body);
      font-weight: 500;
    }
    .radar-score {
      fill: var(--text-primary, rgba(255 255 255 / 0.9));
      font-size: 10px;
      font-family: var(--font-display);
      font-weight: 600;
    }
  `,
})
export class SkillRadar {
  readonly axes = input.required<readonly RadarAxis[]>();
  readonly ariaLabel = input('Skill radar chart');

  protected readonly viewbox = VIEWBOX;
  protected readonly center = CENTER;
  protected readonly rings = Array.from({ length: RINGS }, (_, i) => (i + 1) / RINGS);

  protected readonly axisLines = computed(() => {
    const count = this.axes().length;
    return this.axes().map((_, i) => {
      const angle = (Math.PI * 2 * i) / count - Math.PI / 2;
      return { x: CENTER + RADIUS * Math.cos(angle), y: CENTER + RADIUS * Math.sin(angle) };
    });
  });

  protected gridRing(fraction: number): string {
    const count = this.axes().length;
    const r = RADIUS * fraction;
    return Array.from({ length: count }, (_, i) => {
      const angle = (Math.PI * 2 * i) / count - Math.PI / 2;
      return `${CENTER + r * Math.cos(angle)},${CENTER + r * Math.sin(angle)}`;
    }).join(' ');
  }

  protected readonly playerPolygon = computed(() => {
    const axes = this.axes();
    const count = axes.length;
    return axes
      .map((a, i) => {
        const angle = (Math.PI * 2 * i) / count - Math.PI / 2;
        const r = RADIUS * (Math.max(0, Math.min(100, a.score)) / 100);
        return `${CENTER + r * Math.cos(angle)},${CENTER + r * Math.sin(angle)}`;
      })
      .join(' ');
  });

  protected readonly playerDots = computed(() => {
    const axes = this.axes();
    const count = axes.length;
    return axes.map((a, i) => {
      const angle = (Math.PI * 2 * i) / count - Math.PI / 2;
      const r = RADIUS * (Math.max(0, Math.min(100, a.score)) / 100);
      return { x: CENTER + r * Math.cos(angle), y: CENTER + r * Math.sin(angle) };
    });
  });

  protected readonly labels = computed(() => {
    const axes = this.axes();
    const count = axes.length;
    return axes.map((a, i) => {
      const angle = (Math.PI * 2 * i) / count - Math.PI / 2;
      const lx = CENTER + (RADIUS + LABEL_OFFSET) * Math.cos(angle);
      const ly = CENTER + (RADIUS + LABEL_OFFSET) * Math.sin(angle);
      const cos = Math.cos(angle);
      const anchor = Math.abs(cos) < 0.1 ? 'middle' : cos > 0 ? 'start' : 'end';
      const sin = Math.sin(angle);
      const baseline = Math.abs(sin) < 0.1 ? 'middle' : sin > 0 ? 'hanging' : 'auto';
      return { text: a.label, score: Math.round(a.score), x: lx, y: ly, anchor, baseline };
    });
  });
}
