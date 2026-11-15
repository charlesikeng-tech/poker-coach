import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { TranslocoDirective } from '@jsverse/transloco';

import { BillingService } from '../../core/billing/billing.service';
import { BrandMark } from '../../shared/ui/brand-mark/brand-mark';
import { PlanLock } from '../../shared/ui/plan-lock/plan-lock';
import { PokerChip } from '../../shared/ui/poker-chip/poker-chip';

import { GitHubReleaseService } from './github-release.service';

type Platform = 'mac' | 'win' | 'other';

@Component({
  selector: 'app-download-page',
  imports: [TranslocoDirective, BrandMark, PokerChip, PlanLock],
  templateUrl: './download-page.html',
  styleUrl: './download-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DownloadPage {
  private readonly releaseService = inject(GitHubReleaseService);
  protected readonly billing = inject(BillingService);
  protected readonly locked = () => !this.billing.allows('hud');

  protected readonly release = toSignal(this.releaseService.latest$, { initialValue: null });
  protected readonly error = signal(false);
  protected readonly platform = detectPlatform();

  protected formatSize(bytes: number): string {
    return `${Math.round(bytes / 1024 / 1024)} Mo`;
  }

  constructor() {
    this.releaseService.latest$.subscribe({
      error: () => this.error.set(true),
    });
  }
}

function detectPlatform(): Platform {
  const ua = typeof navigator !== 'undefined' ? navigator.userAgent.toLowerCase() : '';
  if (ua.includes('win')) return 'win';
  if (ua.includes('mac')) return 'mac';
  return 'other';
}
