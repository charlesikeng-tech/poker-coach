import { Page } from '@playwright/test';

export const mockUser = {
  id: 'e2e-test-user',
  displayName: 'E2E User',
  email: 'e2e@example.com',
  preferredLanguage: 'en',
};

/**
 * Stub all /api/** calls with an empty array response.
 * Call this BEFORE mockAuthenticated / mockAnonymous so specific mocks take precedence (LIFO).
 */
export async function stubApiCalls(page: Page): Promise<void> {
  await page.route('**/api/**', (route) =>
    route.fulfill({ status: 200, contentType: 'application/json', body: '[]' }),
  );
}

/** Mock GET /api/me → authenticated user. Call AFTER stubApiCalls. */
export async function mockAuthenticated(page: Page): Promise<void> {
  await page.route('**/api/me', (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(mockUser),
    }),
  );
}

/** Mock GET /api/me → 401 anonymous. Call AFTER stubApiCalls. */
export async function mockAnonymous(page: Page): Promise<void> {
  await page.route('**/api/me', (route) => route.fulfill({ status: 401 }));
}

/** Mock GET /api/me → 503 (service unavailable). Call AFTER stubApiCalls. */
export async function mockUnavailable(page: Page): Promise<void> {
  await page.route('**/api/me', (route) => route.fulfill({ status: 503 }));
}

/**
 * Mock Cloudflare Turnstile so form submit buttons are enabled in E2E.
 * Blocks the real script and injects a window.turnstile stub that
 * calls the callback immediately with a fake token.
 * Call BEFORE page.goto().
 */
export async function mockTurnstile(page: Page): Promise<void> {
  // Block the real Turnstile script from loading.
  await page.route('**/challenges.cloudflare.com/**', (route) => route.abort());

  // Inject a fake window.turnstile before the app boots.
  await page.addInitScript(() => {
    let nextId = 0;
    (window as any).turnstile = {
      render(_container: HTMLElement, options: Record<string, unknown>): string {
        const id = `fake-turnstile-${nextId++}`;
        // Call the success callback asynchronously (like the real widget).
        const cb = options['callback'] as ((token: string) => void) | undefined;
        if (cb) setTimeout(() => cb('e2e-fake-turnstile-token'), 50);
        return id;
      },
      reset() {},
      remove() {},
    };
  });
}
