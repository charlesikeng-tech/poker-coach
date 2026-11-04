import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { TranslocoDirective } from '@jsverse/transloco';

import { BrandMark } from '../../shared/ui/brand-mark/brand-mark';
import { PokerChip } from '../../shared/ui/poker-chip/poker-chip';

import { GitHubReleaseService, HudRelease } from './github-release.service';

type Platform = 'mac' | 'win' | 'other';

@Component({
  selector: 'app-download-page',
  imports: [TranslocoDirective, BrandMark, PokerChip],
  templateUrl: './download-page.html',
  styleUrl: './download-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DownloadPage {
  private readonly releaseService = inject(GitHubReleaseService);

  protected readonly release = toSignal(this.releaseService.latest$, { initialValue: null });
  protected readonly error = signal(false);
  protected readonly platform = detectPlatform();

  protected readonly primaryAsset = computed(() => {
    const r = this.release();
    if (!r) return null;
    return this.platform === 'win' ? r.win : r.mac;
  });

  protected readonly secondaryAsset = computed(() => {
    const r = this.release();
    if (!r) return null;
    return this.platform === 'win' ? r.mac : r.win;
  });

  protected readonly primaryLabel = computed(() => (this.platform === 'win' ? 'windows' : 'macOS'));

  protected readonly secondaryLabel = computed(() =>
    this.platform === 'win' ? 'macOS' : 'windows',
  );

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
