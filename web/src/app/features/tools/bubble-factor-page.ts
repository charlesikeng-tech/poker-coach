import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { Calculator } from 'lucide';

import { LanguageService } from '../../core/i18n/language.service';
import { Button } from '../../shared/ui/button/button';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { Icon } from '../../shared/ui/icon/icon';
import { PageHeader } from '../../shared/ui/page-header/page-header';
import { BubbleFactorApi, BubbleFactorResponse } from './bubble-factor-api';

type LoadState = 'idle' | 'loading' | 'ready' | 'error-invalid' | 'error-server';

/** MTT standard payout presets (percentages). */
const PRESETS: { readonly labelKey: string; readonly payouts: readonly number[] }[] = [
  { labelKey: 'presetHU', payouts: [65, 35] },
  { labelKey: 'preset3', payouts: [50, 30, 20] },
  { labelKey: 'preset6', payouts: [40, 25, 15, 10, 6, 4] },
  { labelKey: 'preset9', payouts: [30, 20, 14, 10, 8, 7, 5, 4, 2] },
];

const MAX_PLAYERS = 10;

@Component({
  selector: 'app-bubble-factor-page',
  templateUrl: './bubble-factor-page.html',
  styleUrl: './bubble-factor-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, PageHeader, Button, Icon, Spotlight],
})
export class BubbleFactorPage {
  private readonly api = inject(BubbleFactorApi);
  private readonly language = inject(LanguageService);
  private readonly locale = computed(() => this.language.current());

  protected readonly icons = { Calculator };
  protected readonly presets = PRESETS;
  protected readonly maxPlayers = MAX_PLAYERS;

  protected readonly stacks = signal<number[]>([3000, 2000, 1000]);
  protected readonly payouts = signal<number[]>([50, 30, 20]);
  protected readonly heroIndex = signal(0);
  protected readonly state = signal<LoadState>('idle');
  protected readonly result = signal<BubbleFactorResponse | null>(null);

  protected readonly canAddPlayer = computed(() => this.stacks().length < MAX_PLAYERS);
  protected readonly canRemovePlayer = computed(() => this.stacks().length > 2);
  protected readonly canAddPayout = computed(() => this.payouts().length < this.stacks().length);
  protected readonly canRemovePayout = computed(() => this.payouts().length > 1);

  /** 0–1 where the BF sits on the 0.5–5.0 scale, for the gauge arc. */
  protected readonly bfPercent = computed(() => {
    const r = this.result();
    if (!r) return 0;
    return Math.min(1, Math.max(0, (r.bubbleFactor - 0.5) / 4.5));
  });

  /** Dynamic color: green (BF ≈ 1) → orange (≈ 2) → red (≈ 3+). */
  protected readonly bfColor = computed(() => {
    const r = this.result();
    if (!r) return 'var(--accent-primary)';
    const bf = r.bubbleFactor;
    if (bf <= 1.2) return '#22c55e';
    if (bf <= 2) return '#f59e0b';
    return '#ef4444';
  });

  /** Equity bar widths as percentages for visual comparison. */
  protected readonly equityBars = computed(() => {
    const r = this.result();
    if (!r) return null;
    const max = Math.max(r.icmEquityBefore, r.icmEquityAfterWin, r.icmEquityAfterLoss, 1);
    return {
      before: (r.icmEquityBefore / max) * 100,
      win: (r.icmEquityAfterWin / max) * 100,
      loss: (r.icmEquityAfterLoss / max) * 100,
    };
  });

  protected addPlayer(): void {
    this.stacks.update((s) => [...s, 1000]);
    this.reset();
  }

  protected removePlayer(): void {
    this.stacks.update((s) => {
      const next = s.slice(0, -1);
      this.payouts.update((p) => p.slice(0, next.length));
      if (this.heroIndex() >= next.length) {
        this.heroIndex.set(next.length - 1);
      }
      return next;
    });
    this.reset();
  }

  protected updateStack(index: number, value: string): void {
    const n = parseFloat(value);
    this.stacks.update((s) => {
      const copy = [...s];
      copy[index] = isNaN(n) ? 0 : n;
      return copy;
    });
    this.reset();
  }

  protected addPayout(): void {
    this.payouts.update((p) => [...p, 0]);
    this.reset();
  }

  protected removePayout(): void {
    this.payouts.update((p) => p.slice(0, -1));
    this.reset();
  }

  protected updatePayout(index: number, value: string): void {
    const n = parseFloat(value);
    this.payouts.update((p) => {
      const copy = [...p];
      copy[index] = isNaN(n) ? 0 : n;
      return copy;
    });
    this.reset();
  }

  protected selectHero(index: number): void {
    this.heroIndex.set(index);
    this.reset();
  }

  protected applyPreset(preset: (typeof PRESETS)[number]): void {
    const needed = preset.payouts.length;
    const current = this.stacks();
    if (current.length < needed) {
      const extra = Array.from({ length: needed - current.length }, () => 1000);
      this.stacks.update((s) => [...s, ...extra]);
    }
    this.payouts.set([...preset.payouts]);
    this.reset();
  }

  protected async calculate(): Promise<void> {
    const s = this.stacks();
    const p = this.payouts();

    if (s.some((v) => v <= 0) || p.some((v) => v < 0) || p.length === 0) {
      this.state.set('error-invalid');
      return;
    }

    this.state.set('loading');
    try {
      const response = await this.api.calculate({
        stacks: s,
        payouts: p,
        heroIndex: this.heroIndex(),
      });
      this.result.set(response);
      this.state.set('ready');
    } catch {
      this.state.set('error-server');
    }
  }

  protected formatBf(value: number): string {
    return new Intl.NumberFormat(this.locale(), {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(value);
  }

  protected formatEquity(value: number): string {
    return new Intl.NumberFormat(this.locale(), {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(value);
  }

  protected range(n: number): number[] {
    return Array.from({ length: n }, (_, i) => i);
  }

  private reset(): void {
    this.result.set(null);
    this.state.set('idle');
  }
}
