import { provideHttpClient, withFetch } from '@angular/common/http';
import {
  ApplicationConfig,
  ErrorHandler,
  inject,
  isDevMode,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import {
  PreloadAllModules,
  TitleStrategy,
  provideRouter,
  withComponentInputBinding,
  withPreloading,
} from '@angular/router';
import { provideServiceWorker } from '@angular/service-worker';
import { provideTransloco } from '@jsverse/transloco';

import { routes } from './app.routes';
import { SessionService } from './core/auth/session.service';
import { LanguageService } from './core/i18n/language.service';
import { FALLBACK_LANGUAGE, SUPPORTED_LANGUAGES } from './core/i18n/languages';
import { TranslatedTitleStrategy } from './core/i18n/translated-title-strategy';
import { TranslocoHttpLoader } from './core/i18n/transloco-http-loader';
import { DeferredErrorHandler } from './core/error/deferred-error-handler';
import { GhostModeService } from './core/ghost-mode/ghost-mode.service';
import { ThemeService } from './core/theme/theme.service';
import { AchievementService } from './core/achievements/achievement.service';
import { AudioService } from './core/audio/audio.service';
import { GameTypeService } from './core/game-type/game-type.service';
import { OnboardingService } from './core/onboarding/onboarding.service';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    { provide: ErrorHandler, useClass: DeferredErrorHandler },
    provideRouter(routes, withComponentInputBinding(), withPreloading(PreloadAllModules)),
    provideHttpClient(withFetch()),
    provideTransloco({
      config: {
        availableLangs: [...SUPPORTED_LANGUAGES],
        defaultLang: FALLBACK_LANGUAGE,
        fallbackLang: FALLBACK_LANGUAGE,
        missingHandler: { useFallbackTranslation: true, logMissingKey: isDevMode() },
        reRenderOnLangChange: true,
        prodMode: !isDevMode(),
      },
      loader: TranslocoHttpLoader,
    }),
    { provide: TitleStrategy, useClass: TranslatedTitleStrategy },
    provideServiceWorker('ngsw-worker.js', {
      enabled: !isDevMode(),
      registrationStrategy: 'registerWhenStable:30000',
    }),
    provideAppInitializer(async () => {
      inject(ThemeService).initialize();
      inject(GhostModeService).initialize();
      inject(GameTypeService).initialize();
      inject(AudioService).initialize();
      inject(AchievementService).initialize();
      const session = inject(SessionService);
      const language = inject(LanguageService);
      const onboarding = inject(OnboardingService);
      // Load session and translations in parallel: language resolves from localStorage/browser
      // (correct 99% of the time), then corrects if the server preference differs.
      await Promise.all([session.load(), language.initialize()]);
      onboarding.sync();
      const serverPref = session.user()?.preferredLanguage;
      if (serverPref && language.current() !== serverPref) {
        await language.initialize(serverPref);
      }
    }),
  ],
};
