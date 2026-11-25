import { ChangeDetectionStrategy, Component, output } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';

interface ShortcutGroup {
  readonly titleKey: string;
  readonly shortcuts: readonly { keys: string; labelKey: string }[];
}

const GROUPS: readonly ShortcutGroup[] = [
  {
    titleKey: 'navigation',
    shortcuts: [
      { keys: 'G → D', labelKey: 'gotoDashboard' },
      { keys: 'G → S', labelKey: 'gotoStatistics' },
      { keys: 'G → L', labelKey: 'gotoLeaks' },
      { keys: 'G → T', labelKey: 'gotoTournaments' },
      { keys: 'G → R', labelKey: 'gotoRanges' },
      { keys: 'G → I', labelKey: 'gotoImport' },
      { keys: 'G → O', labelKey: 'gotoOpponents' },
      { keys: 'G → P', labelKey: 'gotoProgress' },
    ],
  },
  {
    titleKey: 'general',
    shortcuts: [
      { keys: '⌘ K', labelKey: 'commandPalette' },
      { keys: '?', labelKey: 'showHelp' },
      { keys: 'Esc', labelKey: 'close' },
    ],
  },
];

@Component({
  selector: 'app-shortcut-help',
  standalone: true,
  imports: [TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t; prefix: 'shared.shortcuts'">
      <!-- eslint-disable-next-line @angular-eslint/template/click-events-have-key-events, @angular-eslint/template/interactive-supports-focus -->
      <div class="backdrop" (click)="closed.emit()"></div>
      <div class="dialog glass" role="dialog" aria-modal="true" [attr.aria-label]="t('title')">
        <h2 class="dialog__title">{{ t('title') }}</h2>

        @for (group of groups; track group.titleKey) {
          <section class="group">
            <h3 class="group__title">{{ t(group.titleKey) }}</h3>
            <dl class="group__list">
              @for (s of group.shortcuts; track s.keys) {
                <div class="shortcut">
                  <dt class="shortcut__label">{{ t(s.labelKey) }}</dt>
                  <dd class="shortcut__keys">
                    @for (part of splitKeys(s.keys); track $index) {
                      <kbd>{{ part }}</kbd>
                    }
                  </dd>
                </div>
              }
            </dl>
          </section>
        }
      </div>
    </ng-container>
  `,
  styles: `
    :host {
      position: fixed;
      inset: 0;
      z-index: 50;
      display: grid;
      place-items: center;
    }

    .backdrop {
      position: fixed;
      inset: 0;
      background: rgb(0 0 0 / 0.5);
      backdrop-filter: blur(4px);
    }

    .dialog {
      position: relative;
      width: min(28rem, calc(100vw - 2rem));
      max-height: min(32rem, calc(100dvh - 4rem));
      overflow-y: auto;
      padding: var(--space-6);
      border-radius: var(--radius-lg);
      box-shadow: var(--shadow-elevated);
      animation: dialog-in 120ms var(--easing-emphasized);
    }

    @keyframes dialog-in {
      from {
        opacity: 0;
        transform: scale(0.97);
      }
    }

    @media (prefers-reduced-motion: reduce) {
      .dialog {
        animation: none;
      }
    }

    .dialog__title {
      font-size: var(--font-size-lg);
      font-weight: var(--font-weight-semibold);
      margin-bottom: var(--space-5);
    }

    .group + .group {
      margin-top: var(--space-5);
      padding-top: var(--space-4);
      border-top: 1px solid var(--border-subtle);
    }

    .group__title {
      font-size: var(--font-size-xs);
      font-weight: var(--font-weight-semibold);
      text-transform: uppercase;
      letter-spacing: 0.08em;
      color: var(--text-muted);
      margin-bottom: var(--space-3);
    }

    .group__list {
      display: flex;
      flex-direction: column;
      gap: var(--space-2);
      margin: 0;
    }

    .shortcut {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: var(--space-3);
    }

    .shortcut__label {
      color: var(--text-secondary);
      font-size: var(--font-size-sm);
    }

    .shortcut__keys {
      display: flex;
      align-items: center;
      gap: 4px;
      margin: 0;

      kbd {
        display: inline-flex;
        align-items: center;
        justify-content: center;
        min-width: 1.5rem;
        height: 1.5rem;
        padding: 0 var(--space-2);
        border: 1px solid var(--border-default);
        border-radius: var(--radius-sm);
        background: var(--surface-secondary);
        color: var(--text-primary);
        font-family: inherit;
        font-size: var(--font-size-xs);
        font-weight: var(--font-weight-medium);
      }
    }
  `,
})
export class ShortcutHelp {
  readonly closed = output();
  protected readonly groups = GROUPS;

  protected splitKeys(keys: string): string[] {
    return keys.split(' → ').map((k) => k.trim());
  }
}
