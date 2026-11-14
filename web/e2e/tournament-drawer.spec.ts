/**
 * E2E tests for the hand replay drawer on the tournament detail page.
 * Verifies that the poker table is vertically centered inside the drawer
 * and the action log sits on the right side.
 */
import { test, expect } from '@playwright/test';
import { mockAuthenticated, stubApiCalls } from './fixtures';

// ---------- mock data ----------

const TOURNAMENT_ID = 'tour-e2e';
const HAND_ID = 'hand-e2e-1';

const tournamentDetail = {
  tournament: {
    id: TOURNAMENT_ID,
    name: 'MTT 50€ Turbo',
    startedAt: '2026-11-10T20:00:00Z',
    currency: 'EUR',
    buyIn: 50,
    registeredPlayers: 200,
    finishPosition: 15,
    handCount: 150,
    result: {
      status: 'known',
      entries: 1,
      totalBuyIn: 50,
      prizeWinnings: 120,
      bountyWinnings: 0,
      profit: 70,
    },
    room: 'winamax',
    coverage: {
      status: 'complete',
      handCount: 150,
      firstLevel: 1,
      lastLevel: 20,
      missingHands: 0,
      stackBreaks: 0,
      entriesSeen: 1,
      startMissing: false,
      endSeen: true,
    },
  },
  type: "NL Hold'em",
  speed: 'Turbo',
  mode: 'MTT',
  handsDurationMinutes: 90,
  stack: [
    {
      index: 1,
      startedAt: '2026-11-10T20:00:00Z',
      level: 1,
      stack: 5000,
      stackInBigBlinds: 100,
      entryNumber: 1,
    },
    {
      index: 2,
      startedAt: '2026-11-10T20:01:00Z',
      level: 1,
      stack: 6000,
      stackInBigBlinds: 120,
      entryNumber: 1,
    },
  ],
  keyMoments: [
    {
      index: 2,
      handId: HAND_ID,
      startedAt: '2026-11-10T20:01:00Z',
      level: 1,
      position: 'button',
      heroCards: 'AhKd',
      stackInBigBlinds: 100,
      netChips: 1000,
      netBigBlinds: 20,
      stackShare: 0.2,
      stage: 'showdown',
    },
  ],
  stats: {
    vpip: { rate: 0.25, made: 37, opportunities: 150 },
    pfr: { rate: 0.18, made: 27, opportunities: 150 },
    threeBet: { rate: 0.08, made: 4, opportunities: 50 },
    steal: { rate: 0.3, made: 12, opportunities: 40 },
    cbetFlop: { rate: 0.6, made: 9, opportunities: 15 },
    wentToShowdown: { rate: 0.22, made: 8, opportunities: 37 },
  },
  pendingHands: 0,
  firstHandId: HAND_ID,
};

const handReplay = {
  handId: HAND_ID,
  tournamentId: TOURNAMENT_ID,
  tournamentName: 'MTT 50€ Turbo',
  startedAt: '2026-11-10T20:01:00Z',
  level: 1,
  smallBlind: 25,
  bigBlind: 50,
  ante: 5,
  maxSeats: 6,
  buttonSeat: 3,
  seats: [
    {
      seatNumber: 1,
      position: 'smallBlind',
      isHero: false,
      isDealt: true,
      stack: 5000,
      cards: null,
      collected: 0,
      opponentName: 'Villain1',
      opponentType: 'tag',
      opponentHands: 120,
      opponentId: null,
    },
    {
      seatNumber: 2,
      position: 'bigBlind',
      isHero: false,
      isDealt: true,
      stack: 4500,
      cards: null,
      collected: 0,
      opponentName: 'Villain2',
      opponentType: 'callingStation',
      opponentHands: 80,
      opponentId: null,
    },
    {
      seatNumber: 3,
      position: 'button',
      isHero: true,
      isDealt: true,
      stack: 5000,
      cards: ['Ah', 'Kd'],
      collected: 1150,
      opponentName: null,
      opponentType: null,
      opponentHands: null,
      opponentId: null,
    },
    {
      seatNumber: 4,
      position: 'cutoff',
      isHero: false,
      isDealt: true,
      stack: 6000,
      cards: null,
      collected: 0,
      opponentName: 'Villain3',
      opponentType: null,
      opponentHands: null,
      opponentId: null,
    },
  ],
  actions: [
    { street: 'preflop', seatNumber: 1, kind: 'postSmallBlind', amount: 25, isAllIn: false },
    { street: 'preflop', seatNumber: 2, kind: 'postBigBlind', amount: 50, isAllIn: false },
    { street: 'preflop', seatNumber: 4, kind: 'fold', amount: 0, isAllIn: false },
    { street: 'preflop', seatNumber: 3, kind: 'raise', amount: 125, isAllIn: false },
    { street: 'preflop', seatNumber: 1, kind: 'fold', amount: 0, isAllIn: false },
    { street: 'preflop', seatNumber: 2, kind: 'call', amount: 75, isAllIn: false },
    { street: 'flop', seatNumber: 2, kind: 'check', amount: 0, isAllIn: false },
    { street: 'flop', seatNumber: 3, kind: 'bet', amount: 175, isAllIn: false },
    { street: 'flop', seatNumber: 2, kind: 'fold', amount: 0, isAllIn: false },
  ],
  board: ['Ks', '7h', '2d'],
  index: 2,
  handCount: 150,
  previousHandId: null,
  nextHandId: null,
};

// ---------- helpers ----------

async function setupMocks(page: import('@playwright/test').Page) {
  await stubApiCalls(page);
  await mockAuthenticated(page);

  // Tournament list (parent page needs a valid TournamentPage with ≥1 item so the
  // workspace + router-outlet renders instead of the "No tournaments" empty state)
  await page.route('**/api/tournaments?*', (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        items: [
          {
            id: TOURNAMENT_ID,
            name: 'MTT 50€ Turbo',
            startedAt: '2026-11-10T20:00:00Z',
            currency: 'EUR',
            buyIn: 50,
            registeredPlayers: 200,
            finishPosition: 15,
            handCount: 150,
            result: {
              status: 'known',
              entries: 1,
              totalBuyIn: 50,
              prizeWinnings: 120,
              bountyWinnings: 0,
              profit: 70,
            },
            room: 'winamax',
            coverage: null,
          },
        ],
        page: 1,
        pageSize: 20,
        totalCount: 1,
        totals: {
          profit: 70,
          roi: 1.4,
          buyIns: 50,
          winnings: 120,
          tournaments: 1,
          tournamentsWithResult: 1,
          entries: 1,
          bountyWinnings: 0,
          bountyBuyIns: 0,
        },
      }),
    }),
  );

  // Tournament detail
  await page.route(`**/api/tournaments/${TOURNAMENT_ID}`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(tournamentDetail),
    }),
  );

  await page.route(`**/api/hands/${HAND_ID}`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(handReplay),
    }),
  );

  // Debrief not written yet
  await page.route(`**/api/coaching/debriefs/${TOURNAMENT_ID}*`, (route) =>
    route.fulfill({ status: 404 }),
  );
}

// ---------- tests ----------

test.describe('Tournament detail drawer', () => {
  test.beforeEach(async ({ page }) => {
    await setupMocks(page);
    await page.goto(`/tournaments/${TOURNAMENT_ID}`);
    await expect(page.locator('.moment').first()).toBeVisible({ timeout: 5000 });
  });

  test('opens drawer on key moment click', async ({ page }) => {
    await page.locator('.moment').first().click();

    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });
    await expect(panel.locator('app-hand-replay-page')).toBeVisible();
  });

  test('poker table is vertically centered in the drawer', async ({ page }) => {
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });

    const tableCard = panel.locator('.table-card');
    await expect(tableCard).toBeVisible({ timeout: 3000 });

    const panelBox = await panel.boundingBox();
    const tableBox = await tableCard.boundingBox();

    expect(panelBox).not.toBeNull();
    expect(tableBox).not.toBeNull();

    // The panel must use position:fixed covering the viewport (height ≈ 720).
    expect(panelBox!.y).toBeCloseTo(0, 0);
    expect(panelBox!.height).toBeGreaterThan(600);

    // The table-card center should be roughly in the vertical middle of the drawer.
    const panelCenterY = panelBox!.y + panelBox!.height / 2;
    const tableCenterY = tableBox!.y + tableBox!.height / 2;
    const tolerance = panelBox!.height * 0.15;
    expect(Math.abs(tableCenterY - panelCenterY)).toBeLessThan(tolerance);
  });

  test('action log is on the right side of the table', async ({ page }) => {
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });

    const tableCard = panel.locator('.table-card');
    const log = panel.locator('.log');
    await expect(tableCard).toBeVisible({ timeout: 3000 });
    await expect(log).toBeVisible({ timeout: 3000 });

    const tableBox = await tableCard.boundingBox();
    const logBox = await log.boundingBox();

    expect(tableBox).not.toBeNull();
    expect(logBox).not.toBeNull();

    // The log should be to the right of the table card
    expect(logBox!.x).toBeGreaterThan(tableBox!.x + tableBox!.width * 0.5);
  });

  test('drawer layout screenshot', async ({ page }) => {
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });
    await expect(panel.locator('.table-card')).toBeVisible({ timeout: 3000 });

    await page.waitForTimeout(500);
    await page.screenshot({
      path: 'e2e/screenshots/tournament-drawer.png',
      fullPage: false,
    });
  });

  test('closes drawer with Escape', async ({ page }) => {
    await page.locator('.moment').first().click();
    await expect(page.locator('.hand-drawer-panel--open')).toBeVisible();

    await page.keyboard.press('Escape');
    await expect(page.locator('.hand-drawer-panel')).not.toHaveClass(/hand-drawer-panel--open/, {
      timeout: 2000,
    });
  });
});
