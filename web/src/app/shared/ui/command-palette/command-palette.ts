import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { Search } from 'lucide';

import { Icon, IconNode } from '../icon/icon';

export interface PaletteEntry {
  readonly path: string;
  readonly labelKey: string;
  readonly icon: IconNode;
  readonly sectionKey?: string;
}

interface ResolvedEntry extends PaletteEntry {
  readonly label: string;
  readonly section?: string;
}

@Component({
  selector: 'app-command-palette',
  standalone: true,
  imports: [TranslocoDirective, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(keydown)': 'onKeydown($event)',
  },
  template: `
    <ng-container *transloco="let t; prefix: 'shared.palette'">
      <!-- eslint-disable-next-line @angular-eslint/template/click-events-have-key-events, @angular-eslint/template/interactive-supports-focus -->
      <div class="backdrop" (click)="closed.emit()"></div>
      <div class="palette glass" role="dialog" aria-modal="true" [attr.aria-label]="t('title')">
        <div class="palette__search">
          <app-icon [icon]="icons.Search" />
          <input
            #searchInput
            type="text"
            class="palette__input"
            [placeholder]="t('placeholder')"
            [value]="query()"
            (input)="onInput($event)"
            autocomplete="off"
            spellcheck="false"
          />
          <kbd class="palette__kbd">esc</kbd>
        </div>

        @if (filtered().length > 0) {
          <ul class="palette__results" role="listbox" #resultsList>
            @for (entry of filtered(); track entry.path; let i = $index) {
              <!-- eslint-disable-next-line @angular-eslint/template/click-events-have-key-events, @angular-eslint/template/interactive-supports-focus -->
              <li
                class="palette__item"
                [class.palette__item--active]="i === selectedIndex()"
                role="option"
                [attr.aria-selected]="i === selectedIndex()"
                (mouseenter)="selectedIndex.set(i)"
                (click)="select(entry)"
              >
                <app-icon [icon]="entry.icon" />
                <span class="palette__label">{{ entry.label }}</span>
                @if (entry.section) {
                  <span class="palette__section">{{ entry.section }}</span>
                }
                <span class="palette__path">{{ entry.path }}</span>
              </li>
            }
          </ul>
        } @else {
          <p class="palette__empty">{{ t('noResults') }}</p>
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
      place-items: start center;
      padding-top: min(20vh, 8rem);
    }

    .backdrop {
      position: fixed;
      inset: 0;
      background: rgb(0 0 0 / 0.5);
      backdrop-filter: blur(4px);
    }

    .palette {
      position: relative;
      width: min(32rem, calc(100vw - 2rem));
      max-height: min(24rem, calc(100dvh - 10rem));
      display: flex;
      flex-direction: column;
      border-radius: var(--radius-lg);
      box-shadow: var(--shadow-elevated);
      overflow: hidden;
      animation: palette-in 120ms var(--easing-emphasized);
    }

    @keyframes palette-in {
      from {
        opacity: 0;
        transform: translateY(-8px) scale(0.98);
      }
    }

    @media (prefers-reduced-motion: reduce) {
      .palette {
        animation: none;
      }
    }

    .palette__search {
      display: flex;
      align-items: center;
      gap: var(--space-2);
      padding: var(--space-3) var(--space-4);
      border-bottom: 1px solid var(--border-subtle);

      app-icon {
        --icon-size: 1rem;
        color: var(--text-muted);
        flex-shrink: 0;
      }
    }

    .palette__input {
      flex: 1;
      border: 0;
      background: transparent;
      color: var(--text-primary);
      font: inherit;
      font-size: var(--font-size-md);
      outline: none;

      &::placeholder {
        color: var(--text-muted);
      }
    }

    .palette__kbd {
      flex-shrink: 0;
      padding: 1px var(--space-2);
      border: 1px solid var(--border-default);
      border-radius: var(--radius-sm);
      background: var(--surface-secondary);
      color: var(--text-muted);
      font-family: inherit;
      font-size: var(--font-size-xs);
      line-height: 1.5;
    }

    .palette__results {
      flex: 1;
      overflow-y: auto;
      margin: 0;
      padding: var(--space-2);
      list-style: none;
    }

    .palette__item {
      display: flex;
      align-items: center;
      gap: var(--space-2);
      padding: var(--space-2) var(--space-3);
      border-radius: var(--radius-md);
      cursor: pointer;
      color: var(--text-secondary);
      font-size: var(--font-size-sm);
      transition: background-color var(--motion-fast);

      app-icon {
        --icon-size: 1rem;
        flex-shrink: 0;
      }
    }

    .palette__item--active {
      background: var(--surface-selected);
      color: var(--text-primary);

      app-icon {
        color: var(--accent-primary);
      }
    }

    .palette__label {
      font-weight: var(--font-weight-medium);
      white-space: nowrap;
    }

    .palette__section {
      color: var(--text-muted);
      font-size: var(--font-size-xs);
      white-space: nowrap;

      &::before {
        content: '·';
        margin-right: var(--space-1);
      }
    }

    .palette__path {
      margin-left: auto;
      color: var(--text-muted);
      font-size: var(--font-size-xs);
      font-family: var(--font-mono, monospace);
      white-space: nowrap;
      opacity: 0.6;
    }

    .palette__empty {
      padding: var(--space-6);
      color: var(--text-muted);
      font-size: var(--font-size-sm);
      text-align: center;
    }
  `,
})
export class CommandPalette {
  readonly entries = input.required<readonly PaletteEntry[]>();
  readonly closed = output();
  readonly navigate = output<string>();

  private readonly transloco = inject(TranslocoService);
  private readonly searchRef = viewChild<ElementRef<HTMLInputElement>>('searchInput');
  private readonly resultsRef = viewChild<ElementRef<HTMLUListElement>>('resultsList');

  protected readonly icons = { Search };
  protected readonly query = signal('');
  protected readonly selectedIndex = signal(0);

  private readonly resolved = computed<readonly ResolvedEntry[]>(() =>
    this.entries().map((e) => ({
      ...e,
      label: this.transloco.translate(e.labelKey),
      section: e.sectionKey ? this.transloco.translate(e.sectionKey) : undefined,
    })),
  );

  protected readonly filtered = computed(() => {
    const q = this.query().toLowerCase().trim();
    const all = this.resolved();
    if (!q) return all;
    const words = q.split(/\s+/);
    return all.filter((entry) => {
      const haystack = `${entry.label} ${entry.section ?? ''} ${entry.path}`.toLowerCase();
      return words.every((w) => haystack.includes(w));
    });
  });

  constructor() {
    // Auto-focus the search input on mount.
    effect(() => {
      const input = this.searchRef()?.nativeElement;
      if (input) input.focus();
    });

    // Reset selection when the filtered list changes.
    effect(() => {
      this.filtered(); // subscribe
      this.selectedIndex.set(0);
    });
  }

  protected onInput(event: Event): void {
    this.query.set((event.target as HTMLInputElement).value);
  }

  protected onKeydown(event: KeyboardEvent): void {
    const list = this.filtered();

    switch (event.key) {
      case 'ArrowDown':
        event.preventDefault();
        this.selectedIndex.update((i) => (i + 1) % Math.max(1, list.length));
        this.scrollToActive();
        break;
      case 'ArrowUp':
        event.preventDefault();
        this.selectedIndex.update((i) => (i - 1 + list.length) % Math.max(1, list.length));
        this.scrollToActive();
        break;
      case 'Enter':
        event.preventDefault();
        if (list.length > 0) {
          this.select(list[this.selectedIndex()]);
        }
        break;
      case 'Escape':
        event.preventDefault();
        event.stopPropagation();
        this.closed.emit();
        break;
      case 'Tab':
        // Trap focus inside the palette.
        event.preventDefault();
        break;
    }
  }

  protected select(entry: ResolvedEntry): void {
    this.navigate.emit(entry.path);
  }

  private scrollToActive(): void {
    requestAnimationFrame(() => {
      const ul = this.resultsRef()?.nativeElement;
      const active = ul?.querySelector('[aria-selected="true"]') as HTMLElement | null;
      active?.scrollIntoView({ block: 'nearest' });
    });
  }
}
