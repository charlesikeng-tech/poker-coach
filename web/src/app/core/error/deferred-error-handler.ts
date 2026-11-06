import { ErrorHandler, Injectable } from '@angular/core';

/**
 * Buffers errors until Sentry is ready, then delegates every subsequent error to Sentry's handler.
 * This lets us load `@sentry/angular` via a dynamic import after the initial render, keeping
 * it out of the critical bundle.
 */
@Injectable()
export class DeferredErrorHandler implements ErrorHandler {
  private delegate: ErrorHandler | null = null;
  private readonly buffer: unknown[] = [];

  /** Called once from main.ts after the dynamic Sentry import and init. */
  activate(sentryHandler: ErrorHandler): void {
    this.delegate = sentryHandler;
    for (const error of this.buffer) {
      sentryHandler.handleError(error);
    }
    this.buffer.length = 0;
  }

  handleError(error: unknown): void {
    if (this.delegate) {
      this.delegate.handleError(error);
    } else {
      this.buffer.push(error);
      console.error(error);
    }
  }
}
