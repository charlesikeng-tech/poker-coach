import { HttpClient } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface ActiveBanner {
  readonly id: string;
  readonly title: string;
  readonly message: string;
  readonly variant: 'info' | 'warning' | 'maintenance' | 'changelog';
  readonly isDismissable: boolean;
}

@Injectable({ providedIn: 'root' })
export class BannerService {
  private readonly http = inject(HttpClient);

  readonly banners = signal<readonly ActiveBanner[]>([]);

  async load(): Promise<void> {
    try {
      const banners = await firstValueFrom(this.http.get<ActiveBanner[]>('/api/me/banners'));
      this.banners.set(banners);
    } catch {
      // Silent: banners are non-critical
    }
  }

  async dismiss(id: string): Promise<void> {
    try {
      await firstValueFrom(this.http.post(`/api/me/banners/${id}/dismiss`, {}));
      this.banners.update((list) => list.filter((b) => b.id !== id));
    } catch {
      // Silent: the banner stays visible if the dismiss fails
    }
  }
}
