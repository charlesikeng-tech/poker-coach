import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map, shareReplay } from 'rxjs';

export interface ReleaseAsset {
  readonly name: string;
  readonly url: string;
  readonly size: number;
}

export interface HudRelease {
  readonly version: string;
  readonly publishedAt: string;
  readonly mac: ReleaseAsset | null;
  readonly win: ReleaseAsset | null;
  readonly htmlUrl: string;
}

const REPO = 'charlesikeng-tech/poker-coach';
const API = `https://api.github.com/repos/${REPO}/releases`;

@Injectable({ providedIn: 'root' })
export class GitHubReleaseService {
  private readonly http = inject(HttpClient);

  /** Cached latest HUD release (fetched once per app session). */
  readonly latest$: Observable<HudRelease | null> = this.http
    .get<GitHubRelease[]>(API, {
      params: { per_page: '20' },
      headers: { Accept: 'application/vnd.github+json' },
    })
    .pipe(
      map((releases) => {
        const hudRelease = releases.find((r) => !r.draft && r.tag_name.startsWith('hud-v'));
        if (!hudRelease) return null;
        return toHudRelease(hudRelease);
      }),
      shareReplay({ bufferSize: 1, refCount: false }),
    );
}

function toHudRelease(r: GitHubRelease): HudRelease {
  const mac = r.assets.find((a) => a.name.endsWith('.dmg')) ?? null;
  const win =
    r.assets.find((a) => a.name.endsWith('.exe') && !a.name.includes('uninstaller')) ?? null;

  return {
    version: r.tag_name.replace('hud-v', ''),
    publishedAt: r.published_at,
    mac: mac ? { name: mac.name, url: mac.browser_download_url, size: mac.size } : null,
    win: win ? { name: win.name, url: win.browser_download_url, size: win.size } : null,
    htmlUrl: r.html_url,
  };
}

/** Minimal subset of the GitHub Release API response. */
interface GitHubRelease {
  readonly tag_name: string;
  readonly draft: boolean;
  readonly prerelease: boolean;
  readonly published_at: string;
  readonly html_url: string;
  readonly assets: readonly GitHubAsset[];
}

interface GitHubAsset {
  readonly name: string;
  readonly browser_download_url: string;
  readonly size: number;
}
