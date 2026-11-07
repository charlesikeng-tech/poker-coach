import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { CircleAlert, LoaderCircle, RotateCcw, Save, Undo2, Lock, Sliders } from 'lucide';

import { LanguageService } from '../../core/i18n/language.service';
import { SessionService, StakesLevel } from '../../core/auth/session.service';
import { BillingService, Feature } from '../../core/billing/billing.service';
import { GameTypeService } from '../../core/game-type/game-type.service';
import { Button } from '../../shared/ui/button/button';
import { EmptyState } from '../../shared/ui/empty-state/empty-state';
import { FormatToggle, TableFormat } from '../../shared/ui/format-toggle/format-toggle';
import { Icon } from '../../shared/ui/icon/icon';
import { PageHeader } from '../../shared/ui/page-header/page-header';
import { PlanLock } from '../../shared/ui/plan-lock/plan-lock';
import { Spotlight } from '../../shared/ui/effects/spotlight.directive';
import { GameType } from '../statistics/statistics-api';
import { ReferenceRangeDetail, ReferencesApi } from './references-api';
import { LeakStat } from './leaks-api';

type LoadState = 'loading' | 'ready' | 'error';

interface EditableRow extends ReferenceRangeDetail {
  /** Edited min (string for input binding). */
  editMin: string;
  /** Edited max (string for input binding). */
  editMax: string;
  /** Whether the row has unsaved changes. */
  dirty: boolean;
  /** Whether a save is in progress. */
  saving: boolean;
}

const FEATURE: Feature = 'customReferences';

@Component({
  selector: 'app-references-page',
  imports: [
    TranslocoDirective,
    FormsModule,
    RouterLink,
    PageHeader,
    EmptyState,
    FormatToggle,
    Button,
    Icon,
    PlanLock,
    Spotlight,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'page-enter' },
  templateUrl: './references-page.html',
  styleUrl: './references-page.scss',
})
export class ReferencesPage {
  private readonly api = inject(ReferencesApi);
  private readonly session = inject(SessionService);
  protected readonly billing = inject(BillingService);
  protected readonly gameTypeService = inject(GameTypeService);
  private readonly language = inject(LanguageService);

  protected readonly state = signal<LoadState>('loading');
  protected readonly rows = signal<EditableRow[]>([]);
  protected readonly resetting = signal(false);
  protected readonly format = signal<TableFormat>('sixMax');
  protected readonly icons = { CircleAlert, LoaderCircle, RotateCcw, Save, Undo2, Lock, Sliders };

  protected readonly canEdit = computed(() => this.billing.allows(FEATURE));
  protected readonly hasCustom = computed(() => this.rows().some((r) => r.isCustom));
  protected readonly hasDirty = computed(() => this.rows().some((r) => r.dirty));

  protected readonly locale = computed(() => this.language.current());

  /** Group rows by stat for display. */
  protected readonly groups = computed(() => {
    const rows = this.rows();
    const map = new Map<LeakStat, EditableRow[]>();
    for (const row of rows) {
      const list = map.get(row.stat) ?? [];
      list.push(row);
      map.set(row.stat, list);
    }
    return [...map.entries()].map(([stat, items]) => ({ stat, rows: items }));
  });

  constructor() {
    effect(() => {
      const gameType = this.gameTypeService.current();
      const format = this.format();
      untracked(() => void this.load(gameType, format));
    });
  }

  protected setFormat(value: TableFormat): void {
    this.format.set(value);
  }

  protected formatPercent(value: number): string {
    return new Intl.NumberFormat(this.locale(), {
      style: 'percent',
      minimumFractionDigits: 1,
      maximumFractionDigits: 1,
    }).format(value);
  }

  protected retry(): void {
    void this.load(this.gameTypeService.current(), this.format());
  }

  protected onMinChange(row: EditableRow, value: string): void {
    row.editMin = value;
    row.dirty = this.isDirty(row);
    this.rows.update((r) => [...r]);
  }

  protected onMaxChange(row: EditableRow, value: string): void {
    row.editMax = value;
    row.dirty = this.isDirty(row);
    this.rows.update((r) => [...r]);
  }

  protected async saveRow(row: EditableRow): Promise<void> {
    const min = parseFloat(row.editMin) / 100;
    const max = parseFloat(row.editMax) / 100;
    if (isNaN(min) || isNaN(max) || min < 0 || max > 1 || min >= max) return;

    row.saving = true;
    this.rows.update((r) => [...r]);

    try {
      await this.api.save({
        stat: row.stat,
        position: row.position,
        gameType: this.gameTypeService.current(),
        format: this.format(),
        min,
        max,
      });
      // Reload to get fresh state from server.
      await this.load(this.gameTypeService.current(), this.format());
    } catch {
      row.saving = false;
      this.rows.update((r) => [...r]);
    }
  }

  protected revertRow(row: EditableRow): void {
    row.editMin = this.toPercent(row.isCustom ? row.min : row.defaultMin);
    row.editMax = this.toPercent(row.isCustom ? row.max : row.defaultMax);
    row.dirty = false;
    this.rows.update((r) => [...r]);
  }

  protected async resetRow(row: EditableRow): Promise<void> {
    if (!row.isCustom) return;
    row.saving = true;
    this.rows.update((r) => [...r]);

    try {
      await this.api.delete(row.stat, row.position, this.gameTypeService.current(), this.format());
      await this.load(this.gameTypeService.current(), this.format());
    } catch {
      row.saving = false;
      this.rows.update((r) => [...r]);
    }
  }

  protected async resetAll(): Promise<void> {
    this.resetting.set(true);
    try {
      await this.api.resetAll(this.gameTypeService.current());
      await this.load(this.gameTypeService.current(), this.format());
    } finally {
      this.resetting.set(false);
    }
  }

  protected isValid(row: EditableRow): boolean {
    const min = parseFloat(row.editMin);
    const max = parseFloat(row.editMax);
    return !isNaN(min) && !isNaN(max) && min >= 0 && max <= 100 && min < max;
  }

  private isDirty(row: EditableRow): boolean {
    const currentMin = row.isCustom ? row.min : row.defaultMin;
    const currentMax = row.isCustom ? row.max : row.defaultMax;
    return row.editMin !== this.toPercent(currentMin) || row.editMax !== this.toPercent(currentMax);
  }

  private toPercent(rate: number): string {
    return (rate * 100).toFixed(1);
  }

  private async load(gameType: GameType, format: TableFormat): Promise<void> {
    const stakesLevel: StakesLevel = this.session.user()?.stakesLevel ?? 'low';
    this.state.set('loading');
    try {
      const data = await this.api.get(gameType, stakesLevel, format);
      const rows: EditableRow[] = data.map((d) => ({
        ...d,
        editMin: this.toPercent(d.min),
        editMax: this.toPercent(d.max),
        dirty: false,
        saving: false,
      }));
      this.rows.set(rows);
      this.state.set('ready');
    } catch {
      this.state.set('error');
    }
  }
}
