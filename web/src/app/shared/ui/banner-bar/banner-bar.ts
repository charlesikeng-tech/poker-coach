import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { X } from 'lucide';

import { BannerService, ActiveBanner } from '../../../core/banners/banner.service';
import { Icon } from '../icon/icon';

@Component({
  selector: 'app-banner-bar',
  standalone: true,
  imports: [TranslocoDirective, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t; prefix: 'banners'">
      @for (banner of bannerService.banners(); track banner.id) {
        <div class="banner" [attr.data-variant]="banner.variant" role="status">
          <strong class="banner__title">{{ banner.title }}</strong>
          <span class="banner__message">{{ banner.message }}</span>
          @if (banner.isDismissable) {
            <button
              type="button"
              class="banner__close"
              [attr.aria-label]="t('dismiss')"
              (click)="dismiss(banner)"
            >
              <app-icon [icon]="icons.X" />
            </button>
          }
        </div>
      }
    </ng-container>
  `,
  styles: `
    :host {
      display: contents;
    }

    .banner {
      display: flex;
      align-items: center;
      gap: var(--space-3);
      padding: var(--space-2) var(--space-6);
      font-size: var(--font-size-sm);
      animation: banner-in 0.3s ease-out;

      &[data-variant='info'] {
        background: var(--accent-subtle);
        color: var(--accent-primary);
      }

      &[data-variant='warning'] {
        background: var(--warning);
        color: var(--surface-primary);
      }

      &[data-variant='maintenance'] {
        background: var(--danger);
        color: #fff;
      }

      &[data-variant='changelog'] {
        background: linear-gradient(90deg, var(--accent-subtle), transparent);
        color: var(--accent-primary);
      }
    }

    .banner__title {
      font-weight: var(--font-weight-semibold);
      white-space: nowrap;
    }

    .banner__message {
      flex: 1;
    }

    .banner__close {
      display: inline-grid;
      place-items: center;
      width: 1.5rem;
      height: 1.5rem;
      padding: 0;
      border: 0;
      border-radius: var(--radius-sm);
      background: transparent;
      color: inherit;
      cursor: pointer;
      opacity: 0.7;
      --icon-size: 0.875rem;

      &:hover {
        opacity: 1;
      }
    }

    @keyframes banner-in {
      from {
        opacity: 0;
        transform: translateY(-100%);
      }
      to {
        opacity: 1;
        transform: translateY(0);
      }
    }

    @media (prefers-reduced-motion: reduce) {
      .banner {
        animation: none;
      }
    }
  `,
})
export class BannerBar {
  protected readonly bannerService = inject(BannerService);
  protected readonly icons = { X };

  protected dismiss(banner: ActiveBanner): void {
    void this.bannerService.dismiss(banner.id);
  }
}
