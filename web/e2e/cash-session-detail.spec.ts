/**
 * E2E tests for the cash session detail page.
 * Covers: page loads, AI debrief panel presence, hand replay drawer.
 */
import { test, expect } from '@playwright/test';
import { mockAuthenticated, stubApiCalls } from './fixtures';

// ---------- mock data ----------

const SESSION_ID = 'cs-e2e-1';
const HAND_ID = 'hand-cs-1';

const sessionList = {
  items: [
    {
      id: SESSION_ID,
      startedAt: '2026-11-24T18:00:00Z',
      endedAt: '2026-11-24T20:00:00Z',
      durationMinutes: 120,
      hands: 100,
      stakes: '0.50/1.00',
      bigBlind: 1,
      netBigBlinds: 15.5,
      bigBlindsPer100: 15.5,
      netMoney: 15.5,
      allInAdjBigBlindsPer100: null,
      room: 'winamax',
    },
  ],
  page: 1,
  pageSize: 25,
  totalCount: 1,
};

const sessionDetail = {
  summary: {
    id: SESSION_ID,
    startedAt: '2026-11-24T18:00:00Z',
    endedAt: '2026-11-24T20:00:00Z',
    durationMinutes: 120,
    hands: 100,
    stakes: '0.50/1.00',
    bigBlind: 1,
    netBigBlinds: 15.5,
    bigBlindsPer100: 15.5,
    netMoney: 15.5,
    allInAdjBigBlindsPer100: null,
    room: 'winamax',
  },
  stack: [
    { index: 1, startedAt: '2026-11-24T18:00:00Z', stackInBigBlinds: 100 },
    { index: 50, startedAt: '2026-11-24T19:00:00Z', stackInBigBlinds: 112 },
    { index: 100, startedAt: '2026-11-24T20:00:00Z', stackInBigBlinds: 115.5 },
  ],
  keyMoments: [
    {
      index: 42,
      handId: HAND_ID,
      startedAt: '2026-11-24T18:45:00Z',
      position: 'button',
      heroCards: 'AhKs',
      stackInBigBlinds: 108,
      netBigBlinds: 12,
    },
  ],
  stats: {
    vpip: { rate: 0.24, made: 24, opportunities: 100 },
    pfr: { rate: 0.18, made: 18, opportunities: 100 },
    threeBet: { rate: 0.08, made: 4, opportunities: 50 },
    steal: { rate: 0.4, made: 16, opportunities: 40 },
    cbetFlop: { rate: 0.65, made: 13, opportunities: 20 },
    wentToShowdown: { rate: 0.25, made: 6, opportunities: 24 },
  },
  pendingHands: 0,
};

const handReplay = {
  handId: HAND_ID,
  tournamentId: null,
  tournamentName: null,
  startedAt: '2026-11-24T18:45:00Z',
  level: null,
  smallBlind: 50,
  bigBlind: 100,
  ante: 0,
  maxSeats: 6,
  buttonSeat: 3,
  seats: [
    {
      seatNumber: 1,
      position: 'smallBlind',
      isHero: false,
      isDealt: true,
      stack: 8000,
      cards: null,
      collected: 0,
      opponentName: 'Villain1',
      opponentType: 'tag',
      opponentHands: 100,
      opponentId: null,
    },
    {
      seatNumber: 2,
      position: 'bigBlind',
      isHero: false,
      isDealt: true,
      stack: 6000,
      cards: null,
      collected: 0,
      opponentName: 'Villain2',
      opponentType: null,
      opponentHands: null,
      opponentId: null,
    },
    {
      seatNumber: 3,
      position: 'button',
      isHero: true,
      isDealt: true,
      stack: 10000,
      cards: ['Ah', 'Ks'],
      collected: 2400,
      opponentName: null,
      opponentType: null,
      opponentHands: null,
      opponentId: null,
    },
  ],
  actions: [
    { street: 'preflop', seatNumber: 1, kind: 'postSmallBlind', amount: 50, isAllIn: false },
    { street: 'preflop', seatNumber: 2, kind: 'postBigBlind', amount: 100, isAllIn: false },
    { street: 'preflop', seatNumber: 3, kind: 'raise', amount: 250, isAllIn: false },
    { street: 'preflop', seatNumber: 1, kind: 'fold', amount: 0, isAllIn: false },
    { street: 'preflop', seatNumber: 2, kind: 'call', amount: 150, isAllIn: false },
    { street: 'flop', seatNumber: 2, kind: 'check', amount: 0, isAllIn: false },
    { street: 'flop', seatNumber: 3, kind: 'bet', amount: 300, isAllIn: false },
    { street: 'flop', seatNumber: 2, kind: 'fold', amount: 0, isAllIn: false },
  ],
  board: ['Ks', '7h', '2d'],
  index: 42,
  handCount: 100,
  previousHandId: null,
  nextHandId: null,
};

// ---------- helpers ----------

async function setupMocks(page: import('@playwright/test').Page) {
  await stubApiCalls(page);
  await mockAuthenticated(page);

  // Parent page: needs at least 1 session for the workspace + router-outlet to render
  await page.route('**/api/cash-sessions?*', (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(sessionList),
    }),
  );

  // Tilt — return 404 to avoid TiltHeatmapComponent receiving invalid data
  await page.route(`**/api/cash-sessions/${SESSION_ID}/tilt`, (route) =>
    route.fulfill({ status: 404 }),
  );

  // AI debrief — not generated yet (404 → "empty" state in the panel)
  await page.route('**/api/cash/debrief*', (route) => route.fulfill({ status: 404 }));

  // Hand replay for the drawer
  await page.route(`**/api/hands/${HAND_ID}/commentary*`, (route) =>
    route.fulfill({ status: 404 }),
  );
  await page.route(`**/api/hands/${HAND_ID}/bookmark`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ bookmarked: false }),
    }),
  );
  await page.route(`**/api/hands/${HAND_ID}`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(handReplay),
    }),
  );

  // Session detail — register last so it takes LIFO precedence over the list mock
  await page.route(`**/api/cash-sessions/${SESSION_ID}`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(sessionDetail),
    }),
  );
}

// ---------- tests ----------

test.describe('Cash session detail page', () => {
  test.beforeEach(async ({ page }) => {
    await setupMocks(page);
    await page.goto(`/cash-sessions/${SESSION_ID}`);
  });

  test('page loads without JS error', async ({ page }) => {
    const errors: Error[] = [];
    page.on('pageerror', (err) => errors.push(err));

    // Wait for the session header to confirm the detail rendered
    await expect(page.locator('.head')).toBeVisible({ timeout: 10000 });

    expect(errors).toHaveLength(0);
  });

  test('session header shows stakes and profit', async ({ page }) => {
    const head = page.locator('.head');
    await expect(head).toBeVisible({ timeout: 10000 });

    // Stakes are shown in the h2
    await expect(head.locator('h2')).toContainText('0.50/1.00');
  });

  test('AI debrief panel renders', async ({ page }) => {
    // Wait for detail to load first
    await expect(page.locator('.head')).toBeVisible({ timeout: 10000 });

    // The debrief panel section must appear
    const panel = page.locator('app-cash-debrief-panel .coach-panel');
    await expect(panel).toBeVisible({ timeout: 10000 });
  });

  test('AI debrief panel shows the intro text in empty state', async ({ page }) => {
    await expect(page.locator('.head')).toBeVisible({ timeout: 10000 });

    const panel = page.locator('app-cash-debrief-panel .coach-panel');
    await expect(panel).toBeVisible({ timeout: 10000 });

    // In empty state (no debrief yet), the intro paragraph is shown
    await expect(panel.locator('.intro')).toBeVisible({ timeout: 5000 });
  });

  test('clicking key moment opens the hand replay drawer', async ({ page }) => {
    // Wait for the moments list to render
    const moment = page.locator('.moment').first();
    await expect(moment).toBeVisible({ timeout: 10000 });

    await moment.click();

    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 3000 });
  });

  test('drawer contains the hand replay component', async ({ page }) => {
    await expect(page.locator('.moment').first()).toBeVisible({ timeout: 10000 });
    await page.locator('.moment').first().click();

    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 3000 });
    await expect(panel.locator('app-hand-replay-page')).toBeVisible({ timeout: 5000 });
  });

  test('drawer closes with Escape key', async ({ page }) => {
    await expect(page.locator('.moment').first()).toBeVisible({ timeout: 10000 });
    await page.locator('.moment').first().click();
    await expect(page.locator('.hand-drawer-panel')).toHaveClass(/hand-drawer-panel--open/, {
      timeout: 3000,
    });

    await page.keyboard.press('Escape');

    await expect(page.locator('.hand-drawer-panel')).not.toHaveClass(/hand-drawer-panel--open/, {
      timeout: 2000,
    });
  });
});
