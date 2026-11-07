import { Injectable } from '@angular/core';

import { LeakExplanation } from './leaks-api';

/**
 * Survives navigation: keeps the coach explanations the user already loaded so that
 * pressing back from a hand-replay page restores the leaks page with its coach panels open.
 * Scoped to one filter combination; cleared when the filters change.
 */
@Injectable({ providedIn: 'root' })
export class LeakCoachCache {
  private fingerprint = '';
  private entries = new Map<string, LeakExplanation>();

  /** Stores a successful coach explanation. Clears prior entries if the fingerprint changed. */
  save(fingerprint: string, key: string, explanation: LeakExplanation): void {
    if (this.fingerprint !== fingerprint) {
      this.entries.clear();
      this.fingerprint = fingerprint;
    }
    this.entries.set(key, explanation);
  }

  /** Returns cached explanations when the fingerprint matches, or null. */
  restore(fingerprint: string): ReadonlyMap<string, LeakExplanation> | null {
    return this.fingerprint === fingerprint && this.entries.size > 0 ? this.entries : null;
  }
}
