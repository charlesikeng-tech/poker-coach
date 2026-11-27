import { Injectable, inject, signal } from '@angular/core';

import { AudioService } from '../audio/audio.service';
import { LocalPreferenceStore } from '../storage/local-preference-store';
import {
  ACHIEVEMENTS,
  AchievementDef,
  AchievementSnapshot,
  evaluateAchievements,
} from './achievements';

const STORAGE_KEY = 'achievements';

export interface UnlockedAchievement {
  readonly def: AchievementDef;
  readonly unlockedAt: string;
}

/**
 * Client-side achievement tracker.
 * Stores unlocked keys in localStorage. Evaluates conditions from a data snapshot
 * and fires the `achieve` sound + exposes newly unlocked achievements for toast display.
 */
@Injectable({ providedIn: 'root' })
export class AchievementService {
  private readonly store = inject(LocalPreferenceStore);
  private readonly audio = inject(AudioService);

  /** All achievement definitions. */
  readonly all = ACHIEVEMENTS;

  /** Set of unlocked achievement keys. */
  readonly unlocked = signal<ReadonlySet<string>>(new Set());

  /** Newly unlocked achievements (for toast display). Cleared after consumption. */
  readonly newlyUnlocked = signal<readonly AchievementDef[]>([]);

  /** Total count of unlocked achievements. */
  readonly count = signal(0);

  initialize(): void {
    const stored = this.store.read(STORAGE_KEY);
    if (stored) {
      try {
        const keys = JSON.parse(stored) as string[];
        this.unlocked.set(new Set(keys));
        this.count.set(keys.length);
      } catch {
        // Corrupted data: start fresh.
      }
    }
  }

  /**
   * Evaluate achievements against current data.
   * Any newly unlocked achievements trigger the sound and are exposed for toast display.
   */
  evaluate(snapshot: AchievementSnapshot): void {
    const current = this.unlocked();
    const earned = evaluateAchievements(snapshot);
    const newKeys: string[] = [];

    for (const key of earned) {
      if (!current.has(key)) {
        newKeys.push(key);
      }
    }

    if (newKeys.length === 0) return;

    // Merge with existing
    const merged = new Set([...current, ...earned]);
    this.unlocked.set(merged);
    this.count.set(merged.size);
    this.store.write(STORAGE_KEY, JSON.stringify([...merged]));

    // Fire sound and expose for toast
    this.audio.play('achieve');
    const newDefs = newKeys
      .map((key) => ACHIEVEMENTS.find((a) => a.key === key))
      .filter((d): d is AchievementDef => d !== undefined);
    this.newlyUnlocked.set(newDefs);
  }

  /** Clear the toast queue after displaying. */
  clearNew(): void {
    this.newlyUnlocked.set([]);
  }
}
