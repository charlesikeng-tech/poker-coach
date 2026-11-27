import { Injectable, inject, signal } from '@angular/core';
import { DOCUMENT } from '@angular/common';

import { LocalPreferenceStore } from '../storage/local-preference-store';

const STORAGE_KEY = 'sound';

type SoundName = 'cardFlip' | 'correct' | 'incorrect' | 'achieve' | 'chipSlide' | 'potWin';

/**
 * Lightweight sound effects: short audio cues for key interactions.
 * Sounds are synthesized via Web Audio API — no external files needed.
 * Muted by default; the user opts in. Respects prefers-reduced-motion.
 */
@Injectable({ providedIn: 'root' })
export class AudioService {
  private readonly store = inject(LocalPreferenceStore);
  private readonly document = inject(DOCUMENT);
  private context: AudioContext | null = null;

  private readonly enabledSignal = signal(false);
  readonly enabled = this.enabledSignal.asReadonly();

  initialize(): void {
    this.enabledSignal.set(this.store.read(STORAGE_KEY) === 'true');
  }

  toggle(): void {
    const next = !this.enabledSignal();
    this.enabledSignal.set(next);
    this.store.write(STORAGE_KEY, String(next));
    if (next) this.play('correct'); // audible confirmation
  }

  play(sound: SoundName): void {
    const window = this.document.defaultView;
    if (!this.enabledSignal() || !window) return;
    if (window.matchMedia?.('(prefers-reduced-motion: reduce)').matches) return;

    // Lazy-create AudioContext on first user-initiated sound (browser autoplay policy).
    if (!this.context) {
      this.context = new AudioContext();
    }

    const ctx = this.context;
    if (ctx.state === 'suspended') {
      void ctx.resume();
    }

    switch (sound) {
      case 'cardFlip':
        this.synthClick(ctx, 1800, 0.06);
        break;
      case 'correct':
        this.synthTone(ctx, [523, 659], 0.12); // C5 → E5 rising
        break;
      case 'incorrect':
        this.synthTone(ctx, [330, 262], 0.15); // E4 → C4 falling
        break;
      case 'achieve':
        this.synthTone(ctx, [523, 659, 784], 0.18); // C5 → E5 → G5 triad
        break;
      case 'chipSlide':
        this.synthClick(ctx, 2200, 0.05);
        break;
      case 'potWin':
        this.synthTone(ctx, [587, 784, 988], 0.1); // D5 → G5 → B5 bright ascending
        break;
    }
  }

  /** Short click/tap sound: filtered noise burst. */
  private synthClick(ctx: AudioContext, freq: number, duration: number): void {
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.type = 'sine';
    osc.frequency.value = freq;
    gain.gain.setValueAtTime(0.08, ctx.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + duration);
    osc.connect(gain).connect(ctx.destination);
    osc.start(ctx.currentTime);
    osc.stop(ctx.currentTime + duration);
  }

  /** Multi-note tone: plays a sequence of frequencies. */
  private synthTone(ctx: AudioContext, frequencies: number[], noteDuration: number): void {
    frequencies.forEach((freq, i) => {
      const osc = ctx.createOscillator();
      const gain = ctx.createGain();
      const start = ctx.currentTime + i * noteDuration * 0.7;
      osc.type = 'sine';
      osc.frequency.value = freq;
      gain.gain.setValueAtTime(0.06, start);
      gain.gain.exponentialRampToValueAtTime(0.001, start + noteDuration);
      osc.connect(gain).connect(ctx.destination);
      osc.start(start);
      osc.stop(start + noteDuration);
    });
  }
}
