import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { ArrowLeft, Monitor } from 'lucide';

import { LanguageService } from '../../core/i18n/language.service';
import { formatDateTime } from '../../shared/format/format';
import { Button } from '../../shared/ui/button/button';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { Icon } from '../../shared/ui/icon/icon';
import { HudOpponentDetail, OpponentsApi, PlayerType } from './opponents-api';

type LoadState = 'loading' | 'ready' | 'error';

@Component({
  selector: 'app-hud-opponent-detail',
  imports: [TranslocoDirective, RouterLink, Button, Icon, Spotlight],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './hud-opponent-detail.html',
  styleUrl: './opponent-detail.scss',
})
export class HudOpponentDetailPage {
  private readonly api = inject(OpponentsApi);
  private readonly language = inject(LanguageService);

  readonly name = input.required<string>();

  protected readonly state = signal<LoadState>('loading');
  protected readonly data = signal<HudOpponentDetail | null>(null);
  protected readonly icons = { ArrowLeft, Monitor };

  private readonly locale = computed(() => this.language.current());

  constructor() {
    effect(() => {
      const name = this.name();
      untracked(() => void this.load(name));
    });
  }

  protected percent(value: number | null): string {
    if (value === null) return '—';
    return (value * 100).toFixed(1) + ' %';
  }

  protected date(value: string): string {
    return formatDateTime(value, this.locale());
  }

  protected typeClass(type: PlayerType): string {
    return `type--${type}`;
  }

  protected retry(): void {
    void this.load(this.name());
  }

  private async load(name: string): Promise<void> {
    this.state.set('loading');
    try {
      const data = await this.api.hudGet(name);
      this.data.set(data);
      this.state.set('ready');
    } catch {
      this.state.set('error');
    }
  }
}
