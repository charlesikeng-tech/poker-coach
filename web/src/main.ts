import { ErrorHandler, isDevMode } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';
import { DeferredErrorHandler } from './app/core/error/deferred-error-handler';

bootstrapApplication(App, appConfig)
  .then(async (appRef) => {
    const Sentry = await import('@sentry/angular');
    Sentry.init({
      dsn: isDevMode()
        ? 'https://8a3271308a05e4d75fd750015931914e@o4512249532841984.ingest.de.sentry.io/4512249615482960'
        : 'https://cbad532c5ce4e91f2677188b8a31b113@o4512249532841984.ingest.de.sentry.io/4512249552830544',
      environment: isDevMode() ? 'development' : 'production',
      integrations: [Sentry.browserTracingIntegration()],
      tracesSampleRate: 0.1,
    });
    const handler = appRef.injector.get(ErrorHandler);
    if (handler instanceof DeferredErrorHandler) {
      handler.activate(Sentry.createErrorHandler());
    }
  })
  .catch((err) => console.error(err));
