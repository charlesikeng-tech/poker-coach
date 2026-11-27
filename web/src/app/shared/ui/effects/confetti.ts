import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  input,
  effect,
} from '@angular/core';
import { DOCUMENT } from '@angular/common';

const PARTICLE_COUNT = 60;
const DURATION_MS = 2200;
const COLORS = ['#e9b949', '#c4a44a', '#f5d87a', '#a8d060', '#5ec4c4', '#c462c4'];

/**
 * Celebratory confetti burst — renders once when `trigger` becomes true.
 * Pure CSS particles: no canvas, no lib. Respects prefers-reduced-motion.
 */
@Component({
  selector: 'app-confetti',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: '',
  styles: `
    :host {
      position: absolute;
      inset: 0;
      pointer-events: none;
      overflow: hidden;
      z-index: 10;
    }

    @media (prefers-reduced-motion: reduce) {
      :host {
        display: none;
      }
    }
  `,
})
export class Confetti {
  /** Fires one burst each time this flips to true. */
  readonly trigger = input(false);

  private readonly el = inject(ElementRef<HTMLElement>).nativeElement as HTMLElement;
  private readonly document = inject(DOCUMENT);
  private readonly destroyRef = inject(DestroyRef);
  private timeout = 0;

  constructor() {
    const window = this.document.defaultView;
    const reduced = window?.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? true;

    this.destroyRef.onDestroy(() => {
      if (this.timeout) window?.clearTimeout(this.timeout);
    });

    effect(() => {
      if (!this.trigger() || reduced || !window) return;
      this.burst(window);
    });
  }

  private burst(window: Window): void {
    const frag = this.document.createDocumentFragment();

    for (let i = 0; i < PARTICLE_COUNT; i++) {
      const particle = this.document.createElement('span');
      const color = COLORS[Math.floor(Math.random() * COLORS.length)];
      const angle = Math.random() * Math.PI * 2;
      const velocity = 60 + Math.random() * 140;
      const tx = Math.cos(angle) * velocity;
      const ty = Math.sin(angle) * velocity - 80; // bias upward
      const rot = Math.random() * 720 - 360;
      const size = 4 + Math.random() * 4;
      const delay = Math.random() * 200;
      const duration = DURATION_MS - delay;

      Object.assign(particle.style, {
        position: 'absolute',
        left: '50%',
        top: '40%',
        width: `${size}px`,
        height: `${size * (0.4 + Math.random() * 0.6)}px`,
        borderRadius: Math.random() > 0.5 ? '50%' : '1px',
        background: color,
        opacity: '1',
        animation: `confetti-fly ${duration}ms cubic-bezier(0.25, 0.46, 0.45, 0.94) ${delay}ms forwards`,
        ['--tx' as string]: `${tx}px`,
        ['--ty' as string]: `${ty}px`,
        ['--rot' as string]: `${rot}deg`,
      });

      frag.appendChild(particle);
    }

    this.el.appendChild(frag);

    // Clean up after animation completes.
    this.timeout = window.setTimeout(() => {
      this.el.replaceChildren();
    }, DURATION_MS + 300);
  }
}
