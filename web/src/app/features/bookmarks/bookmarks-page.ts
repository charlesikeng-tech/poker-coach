import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import {
  Bookmark,
  Check,
  ChevronLeft,
  ChevronRight,
  CircleAlert,
  Copy,
  Download,
  ExternalLink,
  Pencil,
  Tag,
  X,
} from 'lucide';

import { LanguageService } from '../../core/i18n/language.service';
import { formatDateTime } from '../../shared/format/format';
import { Button } from '../../shared/ui/button/button';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { Icon } from '../../shared/ui/icon/icon';
import { PageHeader } from '../../shared/ui/page-header/page-header';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { BookmarkListResponse, BookmarkSummary, HandsApi } from '../hands/hands-api';

type LoadState = 'loading' | 'ready' | 'error';

const PAGE_SIZE = 20;

@Component({
  selector: 'app-bookmarks-page',
  imports: [TranslocoDirective, RouterLink, Button, EmptyState, Icon, PageHeader, Spotlight],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'page-enter' },
  templateUrl: './bookmarks-page.html',
  styleUrl: './bookmarks-page.scss',
})
export class BookmarksPage {
  private readonly api = inject(HandsApi);
  private readonly language = inject(LanguageService);

  protected readonly state = signal<LoadState>('loading');
  protected readonly data = signal<BookmarkListResponse | null>(null);
  protected readonly page = signal(1);
  protected readonly editingId = signal<string | null>(null);
  protected readonly editText = signal('');
  protected readonly savingNote = signal(false);
  protected readonly activeFilter = signal<string | null>(null);

  protected readonly TAGS = ['bluff', 'hero-call', 'leak', 'spot-study'] as const;

  protected readonly icons = {
    Bookmark,
    Check,
    ChevronLeft,
    ChevronRight,
    CircleAlert,
    Copy,
    Download,
    ExternalLink,
    Pencil,
    Tag,
    X,
  };

  protected readonly copied = signal(false);

  private readonly locale = computed(() => this.language.current());

  protected readonly items = computed(() => this.data()?.items ?? []);
  protected readonly totalCount = computed(() => this.data()?.totalCount ?? 0);
  protected readonly totalPages = computed(() =>
    Math.max(1, Math.ceil(this.totalCount() / PAGE_SIZE)),
  );
  protected readonly hasPrev = computed(() => this.page() > 1);
  protected readonly hasNext = computed(() => this.page() < this.totalPages());

  constructor() {
    void this.load(1);
  }

  protected goTo(p: number): void {
    const clamped = Math.min(Math.max(1, p), this.totalPages());
    if (clamped === this.page() && this.state() === 'ready') return;
    void this.load(clamped);
  }

  protected retry(): void {
    void this.load(this.page());
  }

  protected formatDate(iso: string): string {
    return formatDateTime(iso, this.locale());
  }

  protected stakes(item: BookmarkSummary): string {
    return `${item.smallBlind}/${item.bigBlind}`;
  }

  protected startEdit(item: BookmarkSummary): void {
    this.editingId.set(item.handId);
    this.editText.set(item.note ?? '');
  }

  protected cancelEdit(): void {
    this.editingId.set(null);
    this.editText.set('');
  }

  protected async saveNote(item: BookmarkSummary): Promise<void> {
    this.savingNote.set(true);
    try {
      const note = this.editText().trim() || null;
      await this.api.addBookmark(item.handId, note ?? undefined, item.tags ?? undefined);
      this.data.update((d) =>
        d
          ? {
              ...d,
              items: d.items.map((i) => (i.handId === item.handId ? { ...i, note } : i)),
            }
          : d,
      );
      this.editingId.set(null);
    } catch {
      // Keep editing state on error so the user can retry
    } finally {
      this.savingNote.set(false);
    }
  }

  protected async toggleTag(item: BookmarkSummary, tag: string): Promise<void> {
    const current = item.tags ?? [];
    const updated = current.includes(tag) ? current.filter((t) => t !== tag) : [...current, tag];
    const tags = updated.length > 0 ? updated : undefined;
    await this.api.addBookmark(item.handId, item.note ?? undefined, tags);
    this.data.update((d) =>
      d
        ? {
            ...d,
            items: d.items.map((i) =>
              i.handId === item.handId ? { ...i, tags: tags ?? null } : i,
            ),
          }
        : d,
    );
  }

  protected filterByTag(tag: string | null): void {
    this.activeFilter.set(tag);
    void this.load(1);
  }

  protected exportCsv(): void {
    const url = this.api.getExportUrl(this.activeFilter() ?? undefined);
    window.open(url, '_blank');
  }

  protected async copyToClipboard(): Promise<void> {
    const items = this.items();
    if (items.length === 0) return;

    const lines = items.map((i) => {
      const cards = i.heroCards ?? '??';
      const event = i.tournamentName ?? 'Cash';
      const stakes = `${i.smallBlind}/${i.bigBlind}`;
      const tags = i.tags?.join(', ') ?? '';
      const note = i.note ?? '';
      return `${cards} | ${event} | ${stakes} | ${tags} | ${note}`;
    });

    const header = 'Hand | Event | Stakes | Tags | Note';
    const separator = '---|---|---|---|---';
    const text = [header, separator, ...lines].join('\n');

    try {
      await navigator.clipboard.writeText(text);
      this.copied.set(true);
      setTimeout(() => this.copied.set(false), 2000);
    } catch {
      // Fallback: ignore silently
    }
  }

  private async load(p: number): Promise<void> {
    this.state.set('loading');
    try {
      const result = await this.api.listBookmarks(p, PAGE_SIZE, this.activeFilter() ?? undefined);
      this.page.set(result.page);
      this.data.set(result);
      this.state.set('ready');
    } catch {
      this.state.set('error');
    }
  }
}
