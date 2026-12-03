import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { CircleAlert, Trophy } from 'lucide';

import { LanguageService } from '../../core/i18n/language.service';
import { formatInteger } from '../../shared/format/format';
import { Button } from '../../shared/ui/button/button';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { PageHeader } from '../../shared/ui/page-header/page-header';
import { LeaderboardApi, LeaderboardEntryResponse, LeaderboardResponse } from './leaderboard-api';

type LoadState = 'loading' | 'ready' | 'error';

const PERIOD_OPTIONS = [7, 30, 90] as const;

@Component({
  selector: 'app-leaderboard-page',
  imports: [TranslocoDirective, PageHeader, EmptyState, Button, Spotlight],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'page-enter' },
  templateUrl: './leaderboard-page.html',
  styleUrl: './leaderboard-page.scss',
})
export class LeaderboardPage {
  private readonly api = inject(LeaderboardApi);
  private readonly language = inject(LanguageService);

  protected readonly state = signal<LoadState>('loading');
  protected readonly data = signal<LeaderboardResponse | null>(null);
  protected readonly period = signal(30);
  protected readonly icons = { CircleAlert, Trophy };
  protected readonly periods = PERIOD_OPTIONS;

  private readonly locale = computed(() => this.language.current());

  protected readonly entries = computed(() => this.data()?.entries ?? []);
  protected readonly you = computed(() => this.data()?.you ?? null);
  protected readonly totalPlayers = computed(() => this.data()?.totalPlayers ?? 0);

  /** True when the current player is outside the top 50. */
  protected readonly youOutside = computed(() => {
    const you = this.you();
    if (!you) return false;
    return !this.entries().some((e) => e.isYou);
  });

  constructor() {
    void this.load();
  }

  protected selectPeriod(days: number): void {
    this.period.set(days);
    void this.load();
  }

  protected retry(): void {
    void this.load();
  }

  protected medal(rank: number): string {
    return rank === 1 ? '🥇' : rank === 2 ? '🥈' : rank === 3 ? '🥉' : '';
  }

  protected accuracy(entry: LeaderboardEntryResponse): string {
    return `${entry.accuracy}%`;
  }

  protected integer(value: number): string {
    return formatInteger(value, this.locale());
  }

  private async load(): Promise<void> {
    this.state.set('loading');
    try {
      this.data.set(await this.api.get(this.period()));
      this.state.set('ready');
    } catch {
      this.state.set('error');
    }
  }
}
