import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { Brain, LoaderCircle, MessageCircle, Send } from 'lucide';

import { LanguageService } from '../../../core/i18n/language.service';
import {
  CoachingApi,
  CoachingStreamEvent,
  coachErrorCode,
} from '../../../features/coaching/coaching-api';
import { Button } from '../button/button';
import { Icon } from '../icon/icon';

/**
 * Follow-up Q&A panel for coaching reports. The player asks a question and the AI answers in the
 * context of the report. v2: streaming response with thinking indicator.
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

  // Streaming state
  protected readonly thinking = signal<string | null>(null);
  protected readonly thinkingDone = signal(false);
  protected readonly thinkingDurationMs = signal<number | null>(null);
  protected readonly thinkingExpanded = signal(false);
  protected readonly streamedAnswer = signal('');

  protected readonly canAsk = computed(
    () =>
      this.question().trim().length > 0 &&
      this.question().length <= this.maxLength &&
      !this.asking(),
  );

  protected readonly hasThinking = computed(() => !!this.thinking());

  protected readonly icons = { MessageCircle, Send, LoaderCircle, Brain };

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
    this.resetStreamState();
  }

  protected toggleThinking(): void {
    this.thinkingExpanded.update((v) => !v);
  }

  protected formatDuration(ms: number): string {
    return ms >= 1000 ? `${(ms / 1000).toFixed(1)}s` : `${ms}ms`;
  }

  protected async ask(): Promise<void> {
    if (!this.canAsk()) return;
    this.asking.set(true);
    this.resetStreamState();

    try {
      let receivedContent = false;

      for await (const event of this.api.askQuestionStream(
        this.reportContext(),
        this.reportKind(),
        this.question().trim(),
        this.language.current(),
        this.format(),
      )) {
        this.handleStreamEvent(event);
        if (event.type === 'delta' && !receivedContent) {
          receivedContent = true;
        }
      }

      // Finalize: set the complete answer from the streamed text
      const finalAnswer = this.streamedAnswer();
      if (finalAnswer) {
        this.answer.set(finalAnswer);
      }
    } catch (err) {
      this.error.set(coachErrorCode(err));
    } finally {
      this.asking.set(false);
    }
  }

  private handleStreamEvent(event: CoachingStreamEvent): void {
    switch (event.type) {
      case 'thinking':
        this.thinking.update((t) => (t ?? '') + (event.text ?? ''));
        break;
      case 'thinking_done':
        this.thinkingDone.set(true);
        this.thinkingDurationMs.set(event.durationMs ?? null);
        // Auto-collapse thinking after a short delay
        setTimeout(() => this.thinkingExpanded.set(false), 600);
        break;
      case 'delta':
        this.streamedAnswer.update((a) => a + (event.text ?? ''));
        break;
      case 'done':
        if (event.answer) {
          this.streamedAnswer.set(event.answer);
        }
        break;
      case 'error':
        this.error.set(event.message ?? 'MODEL_FAILED');
        break;
    }
  }

  private resetStreamState(): void {
    this.answer.set(null);
    this.error.set(null);
    this.thinking.set(null);
    this.thinkingDone.set(false);
    this.thinkingDurationMs.set(null);
    this.thinkingExpanded.set(true);
    this.streamedAnswer.set('');
  }
}
