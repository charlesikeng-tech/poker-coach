import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { LoaderCircle, MessageCircle, Send } from 'lucide';

import { LanguageService } from '../../../core/i18n/language.service';
import { CoachingApi, coachErrorCode } from '../../../features/coaching/coaching-api';
import { Button } from '../button/button';
import { Icon } from '../icon/icon';

/**
 * Follow-up Q&A panel for coaching reports. The player asks a question and the AI answers in the
 * context of the report. Stateless v1: each question is independent — no conversation history.
 *
 * Usage: `<app-coaching-qa [reportKind]="'tournament-debrief'" [reportContext]="debrief.story" />`
 */
@Component({
  selector: 'app-coaching-qa',
  imports: [TranslocoDirective, Button, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './coaching-qa.html',
  styleUrl: './coaching-qa.scss',
})
export class CoachingQa {
  private readonly api = inject(CoachingApi);
  private readonly language = inject(LanguageService);

  /** The full text of the coaching report, sent as context to the AI. */
  readonly reportContext = input.required<string>();
  /** The report kind, matching backend's ValidReportKinds (e.g. "tournament-debrief"). */
  readonly reportKind = input.required<string>();
  /** Optional table format ("sixMax", "threeMax", "headsUp", "fullRing"). */
  readonly format = input<string>();
  /** Optional suggested questions relevant to the report type (max 3). */
  readonly suggestions = input<readonly string[]>([]);

  protected readonly question = signal('');
  protected readonly asking = signal(false);
  protected readonly answer = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly expanded = signal(false);
  protected readonly maxLength = 500;

  protected readonly canAsk = computed(
    () =>
      this.question().trim().length > 0 &&
      this.question().length <= this.maxLength &&
      !this.asking(),
  );

  protected readonly icons = { MessageCircle, Send, LoaderCircle };

  protected toggle(): void {
    this.expanded.update((v) => !v);
  }

  protected onInput(event: Event): void {
    const target = event.target as HTMLTextAreaElement;
    this.question.set(target.value);
    // Auto-resize
    target.style.height = 'auto';
    target.style.height = target.scrollHeight + 'px';
  }

  protected useSuggestion(text: string): void {
    this.question.set(text);
    this.answer.set(null);
    this.error.set(null);
  }

  protected async ask(): Promise<void> {
    if (!this.canAsk()) return;
    this.asking.set(true);
    this.answer.set(null);
    this.error.set(null);
    try {
      const response = await this.api.askQuestion(
        this.reportContext(),
        this.reportKind(),
        this.question().trim(),
        this.language.current(),
        this.format(),
      );
      this.answer.set(response.answer);
    } catch (err) {
      this.error.set(coachErrorCode(err));
    } finally {
      this.asking.set(false);
    }
  }
}
