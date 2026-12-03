import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { Check, CircleAlert, Flame, History, X } from 'lucide';

import { AudioService } from '../../core/audio/audio.service';
import { BillingService, Feature } from '../../core/billing/billing.service';
import { LanguageService } from '../../core/i18n/language.service';
import { Button } from '../../shared/ui/button/button';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { FormatToggle, TableFormat } from '../../shared/ui/format-toggle/format-toggle';
import { Icon } from '../../shared/ui/icon/icon';
import { PageHeader } from '../../shared/ui/page-header/page-header';
import { PlanLock } from '../../shared/ui/plan-lock/plan-lock';
import { PlayingCard } from '../../shared/ui/playing-card/playing-card';
import { CbetApi, CbetDecision, CbetResult, CbetSpot } from './cbet-api';

type CbetMode = 'drill' | 'real';
type LoadState = 'loading' | 'ready' | 'sizing' | 'answered' | 'error' | 'done';

@Component({
  selector: 'app-cbet-drill-page',
  templateUrl: './cbet-drill-page.html',
  styleUrl: './cbet-drill-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    TranslocoDirective,
    RouterLink,
    PageHeader,
    EmptyState,
    Button,
    Icon,
    PlayingCard,
    FormatToggle,
    PlanLock,
    Spotlight,
  ],
  host: { class: 'page-enter', '(window:keydown)': 'onKey($event)' },
})
export class CbetDrillPage {
  private readonly api = inject(CbetApi);
  private readonly audio = inject(AudioService);
  protected readonly billing = inject(BillingService);
  private readonly language = inject(LanguageService);
  private readonly locale = computed(() => this.language.current());

  protected readonly modes: readonly CbetMode[] = ['drill', 'real'];
  protected readonly mode = signal<CbetMode>('drill');
  protected readonly format = signal<TableFormat>('sixMax');
  protected readonly state = signal<LoadState>('loading');
  protected readonly spot = signal<CbetSpot | null>(null);
  protected readonly answer = signal<CbetDecision | null>(null);
  protected readonly result = signal<CbetResult | null>(null);
  protected readonly session = signal({ answered: 0, correct: 0 });
  protected readonly busy = signal(false);
  protected readonly streak = signal(0);
  protected readonly sizingAnswer = signal<string | null>(null);
  protected readonly sizingCorrect = signal<boolean | null>(null);
  protected readonly icons = { Check, CircleAlert, Flame, History, X };
  protected readonly locked = computed<Feature | null>(() =>
    !this.billing.allows('trainingDrills')
      ? 'trainingDrills'
      : this.mode() === 'real' && !this.billing.allows('trainingOwnHands')
        ? 'trainingOwnHands'
        : null,
  );

  protected readonly accuracy = computed(() => {
    const s = this.session();
    return s.answered > 0 ? s.correct / s.answered : null;
  });

  constructor() {
    void this.nextSpot();
  }

  protected percent(value: number | null): string {
    return value === null
      ? '—'
      : new Intl.NumberFormat(this.locale(), {
          style: 'percent',
          maximumFractionDigits: 0,
        }).format(value);
  }

  protected async choose(decision: CbetDecision): Promise<void> {
    const spot = this.spot();
    if (!spot || this.answer() !== null || this.busy()) {
      return;
    }
    this.answer.set(decision);
    this.busy.set(true);
    try {
      const result = await this.api.answer(spot, decision);
      this.result.set(result);
      this.session.update((s) => ({
        answered: s.answered + 1,
        correct: s.correct + (result.correct ? 1 : 0),
      }));
      this.streak.update((s) => (result.correct ? s + 1 : 0));
      this.audio.play(result.correct ? 'correct' : 'incorrect');
      // If the player chose "bet", ask for sizing before showing the full result.
      if (decision === 'bet') {
        this.state.set('sizing');
      } else {
        this.state.set('answered');
      }
    } catch {
      this.answer.set(null);
      this.state.set('error');
    } finally {
      this.busy.set(false);
    }
  }

  protected chooseSizing(size: string): void {
    const result = this.result();
    if (!result || this.sizingAnswer() !== null) {
      return;
    }
    this.sizingAnswer.set(size);
    this.sizingCorrect.set(size.toLowerCase() === result.recommendedSize.toLowerCase());
    this.state.set('answered');
  }

  protected setMode(value: CbetMode): void {
    this.session.set({ answered: 0, correct: 0 });
    this.streak.set(0);
    this.mode.set(value);
    void this.nextSpot();
  }

  protected changeFormat(format: TableFormat): void {
    this.format.set(format);
    this.session.set({ answered: 0, correct: 0 });
    this.streak.set(0);
    void this.nextSpot();
  }

  protected playedOn(iso: string): string {
    return new Intl.DateTimeFormat(this.locale(), { day: 'numeric', month: 'long' }).format(
      new Date(iso),
    );
  }

  protected nextHand(): void {
    void this.nextSpot();
  }

  protected onKey(event: KeyboardEvent): void {
    const target = event.target as HTMLElement | null;
    if (target?.closest('input, select, textarea')) {
      return;
    }
    const key = event.key.toLowerCase();
    if (this.state() === 'ready' && this.answer() === null) {
      if (key === 'b') {
        event.preventDefault();
        void this.choose('bet');
      } else if (key === 'c') {
        event.preventDefault();
        void this.choose('check');
      }
    } else if (this.state() === 'sizing' && this.sizingAnswer() === null) {
      if (key === '1') {
        event.preventDefault();
        this.chooseSizing('small');
      } else if (key === '2') {
        event.preventDefault();
        this.chooseSizing('medium');
      } else if (key === '3') {
        event.preventDefault();
        this.chooseSizing('large');
      }
    } else if (this.state() === 'answered' && (key === ' ' || key === 'enter')) {
      if (!target?.closest('button')) {
        event.preventDefault();
        this.nextHand();
      }
    }
  }

  private async nextSpot(): Promise<void> {
    await this.billing.load();
    if (this.locked() !== null) {
      return;
    }
    this.state.set('loading');
    this.answer.set(null);
    this.result.set(null);
    this.sizingAnswer.set(null);
    this.sizingCorrect.set(null);
    try {
      const spot =
        this.mode() === 'real'
          ? await this.api.realSpot(this.format())
          : await this.api.spot(this.format());
      this.spot.set(spot);
      this.state.set('ready');
    } catch (error) {
      const code =
        error instanceof HttpErrorResponse
          ? (error.error as { code?: string } | null)?.code
          : undefined;
      this.state.set(code === 'NO_REAL_CBET_SPOT_LEFT' ? 'done' : 'error');
    }
  }
}
