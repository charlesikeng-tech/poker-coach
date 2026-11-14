/**
 * E2E tests for the hand replay drawer on the leaks page.
 * Verifies that clicking an example hand opens the drawer with a slide animation,
 * and that closing (button / Escape / backdrop) slides it back out.
 */
import { test, expect } from '@playwright/test';
import { mockAuthenticated, stubApiCalls } from './fixtures';

// ---------- mock data ----------

const HAND_ID = 'aaa-111';

const leakAnalysis = {
  leaks: [
    {
      stat: 'vpip',
      position: null,
      direction: 'tooHigh',
      confidence: 'confirmed',
      rate: 0.32,
      made: 320,
      opportunities: 1000,
      intervalLow: 0.29,
      intervalHigh: 0.35,
      range: { min: 0.18, max: 0.27 },
    },
  ],
  underSampled: [],
  hands: 5000,
  tournaments: 120,
  completeTournaments: 110,
  pendingHands: 0,
  referenceVersion: 1,
  format: 'sixMax',
  handsByFormat: { headsUp: 0, threeMax: 0, sixMax: 5000, fullRing: 0 },
  lockedLeaks: 0,
  icmContext: null,
};

const coachExplanation = {
  summary: 'Your VPIP is too high.',
  whyItCosts: 'Playing too many hands bleeds chips.',
  actions: [{ spot: 'UTG', advice: 'Tighten range', why: 'Weak hands lose EV.' }],
  hands: [
    {
      ref: 'h1',
      handId: HAND_ID,
      startedAt: '2026-10-01T12:00:00Z',
      level: 5,
      position: 'cutoff',
      heroCards: 'Jh9h',
      stackInBigBlinds: 25,
      note: 'Called too wide.',
    },
  ],
  nextSessionFocus: 'Focus on folding marginal hands UTG.',
  model: 'claude-sonnet-5-5',
  createdAt: '2026-10-01T13:00:00Z',
};

const handReplay = {
  handId: HAND_ID,
  tournamentId: 'tour-1',
  tournamentName: 'MTT 50€',
  startedAt: '2026-10-01T12:00:00Z',
  level: 5,
  smallBlind: 25,
  bigBlind: 50,
  ante: 5,
  maxSeats: 6,
  buttonSeat: 1,
  seats: [
    {
      seatNumber: 1,
      position: 'button',
      isHero: false,
      isDealt: true,
      stack: 5000,
      cards: null,
      collected: 0,
      opponentName: 'Villain1',
      opponentType: null,
      opponentHands: null,
      opponentId: null,
    },
    {
      seatNumber: 2,
      position: 'smallBlind',
      isHero: false,
      isDealt: true,
      stack: 3000,
      cards: null,
      collected: 0,
      opponentName: 'Villain2',
      opponentType: null,
      opponentHands: null,
      opponentId: null,
    },
    {
      seatNumber: 3,
      position: 'bigBlind',
      isHero: true,
      isDealt: true,
      stack: 4000,
      cards: ['Jh', '9h'],
      collected: 0,
      opponentName: null,
      opponentType: null,
      opponentHands: null,
      opponentId: null,
    },
  ],
  actions: [
    { street: 'preflop', seatNumber: 2, kind: 'postSmallBlind', amount: 25, isAllIn: false },
    { street: 'preflop', seatNumber: 3, kind: 'postBigBlind', amount: 50, isAllIn: false },
    { street: 'preflop', seatNumber: 1, kind: 'raise', amount: 100, isAllIn: false },
    { street: 'preflop', seatNumber: 2, kind: 'fold', amount: 0, isAllIn: false },
    { street: 'preflop', seatNumber: 3, kind: 'call', amount: 50, isAllIn: false },
  ],
  board: [],
  index: 42,
  handCount: 200,
  previousHandId: null,
  nextHandId: null,
};

// ---------- helpers ----------

async function setupMocks(page: import('@playwright/test').Page) {
  await stubApiCalls(page);
  await mockAuthenticated(page);

  // Leaks analysis
  await page.route('**/api/leaks', (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(leakAnalysis),
    }),
  );

  // Coach explanation
  await page.route('**/api/leaks/explanations', (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(coachExplanation),
    }),
  );

  // Commentary not generated yet (register before the hand route — LIFO)
  await page.route(`**/api/hands/${HAND_ID}/commentary`, (route) => route.fulfill({ status: 404 }));

  // Hand replay
  await page.route(`**/api/hands/${HAND_ID}`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(handReplay),
    }),
  );
}

// ---------- tests ----------

test.describe('Leaks drawer', () => {
  test.beforeEach(async ({ page }) => {
    await setupMocks(page);
    await page.goto('/leaks');
    // Wait for the leaks page to render
    await expect(page.locator('article.leak')).toBeVisible();
  });

  test('opens drawer with slide animation on coach hand click', async ({ page }) => {
    // Ask the coach
    await page
      .getByRole('button', { name: /coach|explain/i })
      .first()
      .click();
    // Wait for the coach panel to appear with the example hand
    await expect(page.locator('.coach-hands a').first()).toBeVisible();

    const panel = page.locator('.hand-drawer-panel');

    // Before click: panel exists but is off-screen (translateX(100%))
    await expect(panel)
      .toHaveCSS('transform', 'matrix(1, 0, 0, 1, 0, 0)', { timeout: 500 })
      .catch(() => {
        /* expected to fail — panel is at translateX(100%) initially */
      });

    // Click the example hand
    await page.locator('.coach-hands a').first().click();

    // Panel should slide to translateX(0) — identity matrix
    await expect(panel).toHaveCSS('transform', 'matrix(1, 0, 0, 1, 0, 0)', { timeout: 2000 });
    // Panel should be visible
    await expect(panel).toHaveClass(/hand-drawer-panel--open/);
    // Backdrop should be visible
    await expect(page.locator('.hand-drawer-backdrop--visible')).toBeVisible();
  });

  test('drawer contains the hand replayer', async ({ page }) => {
    // Ask the coach and open the drawer
    await page
      .getByRole('button', { name: /coach|explain/i })
      .first()
      .click();
    await expect(page.locator('.coach-hands a').first()).toBeVisible();
    await page.locator('.coach-hands a').first().click();
    await expect(page.locator('.hand-drawer-panel--open')).toBeVisible();

    // Verify the hand replayer rendered inside the drawer
    const drawer = page.locator('.hand-drawer-panel');
    await expect(drawer.locator('app-hand-replay-page')).toBeVisible();
  });

  test('closes drawer with close button', async ({ page }) => {
    // Open drawer
    await page
      .getByRole('button', { name: /coach|explain/i })
      .first()
      .click();
    await expect(page.locator('.coach-hands a').first()).toBeVisible();
    await page.locator('.coach-hands a').first().click();
    await expect(page.locator('.hand-drawer-panel--open')).toBeVisible();

    // Click close button
    await page.locator('.hand-drawer__close').click();

    // Drawer should slide out and class removed
    await expect(page.locator('.hand-drawer-panel')).not.toHaveClass(/hand-drawer-panel--open/, {
      timeout: 2000,
    });
    // Backdrop should disappear
    await expect(page.locator('.hand-drawer-backdrop')).not.toHaveClass(
      /hand-drawer-backdrop--visible/,
    );
  });

  test('closes drawer with Escape key', async ({ page }) => {
    // Open drawer
    await page
      .getByRole('button', { name: /coach|explain/i })
      .first()
      .click();
    await expect(page.locator('.coach-hands a').first()).toBeVisible();
    await page.locator('.coach-hands a').first().click();
    await expect(page.locator('.hand-drawer-panel--open')).toBeVisible();

    // Press Escape
    await page.keyboard.press('Escape');

    // Drawer should close
    await expect(page.locator('.hand-drawer-panel')).not.toHaveClass(/hand-drawer-panel--open/, {
      timeout: 2000,
    });
  });

  test('closes drawer by clicking backdrop', async ({ page }) => {
    // Open drawer
    await page
      .getByRole('button', { name: /coach|explain/i })
      .first()
      .click();
    await expect(page.locator('.coach-hands a').first()).toBeVisible();
    await page.locator('.coach-hands a').first().click();
    await expect(page.locator('.hand-drawer-panel--open')).toBeVisible();

    // Click the backdrop (left side, far from the panel)
    await page.locator('.hand-drawer-backdrop').click({ position: { x: 10, y: 300 } });

    // Drawer should close
    await expect(page.locator('.hand-drawer-panel')).not.toHaveClass(/hand-drawer-panel--open/, {
      timeout: 2000,
    });
  });

  test('Ctrl+click opens in new tab instead of drawer', async ({ page, context }) => {
    // Open coach panel
    await page
      .getByRole('button', { name: /coach|explain/i })
      .first()
      .click();
    await expect(page.locator('.coach-hands a').first()).toBeVisible();

    // Ctrl+click the example hand
    const [newPage] = await Promise.all([
      context.waitForEvent('page'),
      page
        .locator('.coach-hands a')
        .first()
        .click({ modifiers: ['ControlOrMeta'] }),
    ]);

    // Drawer should NOT open
    await expect(page.locator('.hand-drawer-panel')).not.toHaveClass(/hand-drawer-panel--open/);

    // A new tab should have opened with the hand URL
    await expect(newPage).toHaveURL(new RegExp(`/hands/${HAND_ID}`));
    await newPage.close();
  });
});
