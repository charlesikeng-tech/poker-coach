import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { User } from 'lucide';

import { BillingService } from '../../core/billing/billing.service';
import { GameTypeService } from '../../core/game-type/game-type.service';
import { LanguageService } from '../../core/i18n/language.service';
import { Button } from '../../shared/ui/button/button';
import { CoachingQa } from '../../shared/ui/coaching-qa/coaching-qa';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { Icon } from '../../shared/ui/icon/icon';
import { coachDate, coachPanelIcons } from '../coaching/coach-panel-utils';
import {
  CoachingApi,
  PlayerArchetype,
  PlayerProfile,
  coachErrorCode,
  notWrittenYet,
} from '../coaching/coaching-api';

type PanelState =
  | { readonly kind: 'idle' }
  | { readonly kind: 'loading' }
  | { readonly kind: 'analyzing' }
  | { readonly kind: 'ready'; readonly profile: PlayerProfile }
  | { readonly kind: 'failed' };

const ARCHETYPE_AVATARS: Record<PlayerArchetype, string> = {
  nit: '🛡️',
  tag: '🦈',
  lag: '🧨',
  calling_station: '📞',
  maniac: '🔥',
  shark: '🏆',
};

@Component({
  selector: 'app-player-profile-panel',
  imports: [TranslocoDirective, RouterLink, Button, Icon, CoachingQa, Spotlight],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './player-profile-panel.html',
  styleUrl: './player-profile-panel.scss',
})
export class PlayerProfilePanel {
  private readonly api = inject(CoachingApi);
  private readonly language = inject(LanguageService);
  private readonly gameTypeService = inject(GameTypeService);
  protected readonly billing = inject(BillingService);

  protected readonly state = signal<PanelState>({ kind: 'idle' });
  protected readonly writing = signal(false);
  protected readonly writeError = signal<string | null>(null);
  protected readonly icons = { ...coachPanelIcons, User };

  protected readonly reportText = computed(() => {
    const s = this.state();
    if (s.kind !== 'ready') return '';
    const p = s.profile;
    return [p.title, p.description, ...p.strengths, ...p.weaknesses, p.advice].join('\n');
  });

  constructor() {
    effect(() => {
      this.gameTypeService.current();
      untracked(() => void this.load());
    });
  }

  async load(): Promise<void> {
    this.state.set({ kind: 'loading' });
    this.writeError.set(null);
    try {
      const profile = await this.api.playerProfile(
        this.language.current(),
        this.gameTypeService.current(),
      );
      if (profile.stale) {
        void this.analyze();
      } else {
        this.state.set({ kind: 'ready', profile });
      }
    } catch (error) {
      this.state.set({ kind: notWrittenYet(error) ? 'idle' : 'failed' });
    }
  }

  protected async analyze(): Promise<void> {
    if (this.writing()) return;
    this.writing.set(true);
    this.writeError.set(null);
    this.state.set({ kind: 'analyzing' });
    try {
      const profile = await this.api.writePlayerProfile(
        this.language.current(),
        this.gameTypeService.current(),
      );
      this.state.set({ kind: 'ready', profile });
    } catch (error) {
      this.writeError.set(coachErrorCode(error));
      this.state.set({ kind: 'idle' });
    } finally {
      this.writing.set(false);
    }
  }

  protected avatar(archetype: PlayerArchetype): string {
    return ARCHETYPE_AVATARS[archetype] ?? '🃏';
  }

  protected readonly date = coachDate(this.language);
}
