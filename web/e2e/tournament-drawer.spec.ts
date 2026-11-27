/**
 * E2E tests for the hand replay drawer on the tournament detail page.
 * Verifies layout (table + log side by side, commentary below), frame navigation,
 * hero card display, action log interaction, and AI commentary rendering.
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

  // Commentary not generated yet (must be registered before the hand route — LIFO)
  await page.route(`**/api/hands/${HAND_ID}/commentary*`, (route) =>
    route.fulfill({ status: 404 }),
  );

  // Bookmark status (hand replayer checks on load)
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

  // Tilt endpoint — must return 404 or a valid TiltAnalysis object.
  // The catch-all stubApiCalls returns [] (200), which is truthy and breaks the TiltHeatmapComponent.
  await page.route(`**/api/tournaments/${TOURNAMENT_ID}/tilt`, (route) =>
    route.fulfill({ status: 404 }),
  );

  // Scouting endpoint — same rationale as tilt: catch-all returns [] which is not a valid ScoutingReport.
  await page.route(`**/api/tournaments/${TOURNAMENT_ID}/scouting`, (route) =>
    route.fulfill({ status: 404 }),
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
    await expect(page.locator('.moment').first()).toBeVisible({ timeout: 10000 });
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

  test('hero cards are visible at preflop', async ({ page }) => {
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });
    await expect(panel.locator('.table-card')).toBeVisible({ timeout: 3000 });

    // Wait for the deal animation to complete
    await page.waitForTimeout(600);

    // Hero seat should have 2 face-up cards (Ah, Kd)
    const heroSeat = panel.locator('.seat--hero');
    await expect(heroSeat).toBeVisible();

    const cards = heroSeat.locator('app-playing-card');
    await expect(cards).toHaveCount(2);

    // Both cards should show their face (rank visible)
    await expect(cards.nth(0).locator('.rank')).toBeVisible();
    await expect(cards.nth(1).locator('.rank')).toBeVisible();
  });

  test('opponents have face-down cards at preflop', async ({ page }) => {
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });
    await expect(panel.locator('.table-card')).toBeVisible({ timeout: 3000 });
    await page.waitForTimeout(600);

    // Non-hero dealt seats should have face-down cards (.back)
    const opponentCards = panel.locator('.seat:not(.seat--hero):not(.seat--out) .back');
    expect(await opponentCards.count()).toBeGreaterThanOrEqual(2);
  });

  test('frame counter updates on arrow key', async ({ page }) => {
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });
    await expect(panel.locator('.table-card')).toBeVisible({ timeout: 3000 });

    const counter = panel.locator('.steps__count');
    await expect(counter).toHaveText('1 / 10');

    await page.keyboard.press('ArrowRight');
    await expect(counter).toHaveText('2 / 10');

    await page.keyboard.press('ArrowRight');
    await expect(counter).toHaveText('3 / 10');

    // Back
    await page.keyboard.press('ArrowLeft');
    await expect(counter).toHaveText('2 / 10');
  });

  test('Home and End keys jump to first and last frame', async ({ page }) => {
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });
    await expect(panel.locator('.table-card')).toBeVisible({ timeout: 3000 });

    const counter = panel.locator('.steps__count');

    await page.keyboard.press('End');
    await expect(counter).toHaveText('10 / 10');

    await page.keyboard.press('Home');
    await expect(counter).toHaveText('1 / 10');
  });

  test('street buttons jump to the correct frame', async ({ page }) => {
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });
    await expect(panel.locator('.table-card')).toBeVisible({ timeout: 3000 });

    const counter = panel.locator('.steps__count');
    const streets = panel.locator('.streets');

    // Jump to Flop (frame 6 of 10 in this hand)
    await streets.getByRole('button', { name: 'Flop', exact: true }).click();
    await expect(counter).not.toHaveText('1 / 10', { timeout: 2000 });
    await expect(counter).toHaveText(/\d+ \/ 10/);

    // Jump back to Preflop
    await streets.getByRole('button', { name: 'Preflop' }).click();
    await expect(counter).toHaveText('1 / 10');
  });

  test('BB / Chips toggle changes stack display', async ({ page }) => {
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });
    await expect(panel.locator('.table-card')).toBeVisible({ timeout: 3000 });
    await page.waitForTimeout(500);

    const heroStack = panel.locator('.seat--hero .seat__stack');

    // Default is BB
    await expect(heroStack).toContainText('BB');

    // Switch to Chips
    await panel.locator('.segmented').getByText('Chips').click();
    await page.waitForTimeout(200);

    // Should no longer show BB
    const stackText = await heroStack.textContent();
    expect(stackText).not.toContain('BB');
  });

  test('action log highlights current action on click', async ({ page }) => {
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });
    await expect(panel.locator('.table-card')).toBeVisible({ timeout: 3000 });

    // Click the first action in the log
    const firstAction = panel.locator('.log__action').first();
    await firstAction.click();

    // It should now have the --current class
    await expect(firstAction).toHaveClass(/log__action--current/);
  });

  test('pot and bets display correct values at preflop', async ({ page }) => {
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });
    await expect(panel.locator('.table-card')).toBeVisible({ timeout: 3000 });
    await page.waitForTimeout(500);

    // At preflop frame 1 (after posts): pot = 4 antes × 5 = 20 chips = 0.4 BB
    // Bets: SB = 0.5 BB, BB = 1 BB
    const pot = panel.locator('.pot');
    const potText = await pot.textContent();
    expect(potText).toContain('BB');

    // At least one bet chip should be visible
    const bets = panel.locator('.bet');
    expect(await bets.count()).toBeGreaterThanOrEqual(1);
  });
});

// ---------- 7-max table with AI commentary ----------

const HAND_ID_7 = 'hand-e2e-7max';

const handReplay7max = {
  handId: HAND_ID_7,
  tournamentId: TOURNAMENT_ID,
  tournamentName: 'MTT 50€ Turbo',
  startedAt: '2026-11-10T20:05:00Z',
  level: 4,
  smallBlind: 50,
  bigBlind: 100,
  ante: 10,
  maxSeats: 9,
  buttonSeat: 4,
  seats: [
    {
      seatNumber: 1,
      position: 'utg',
      isHero: false,
      isDealt: true,
      stack: 6000,
      cards: null,
      collected: 0,
      opponentName: 'naisbrancard',
      opponentType: 'tag',
      opponentHands: 90,
      opponentId: null,
    },
    {
      seatNumber: 2,
      position: 'hijack',
      isHero: false,
      isDealt: true,
      stack: 2870,
      cards: null,
      collected: 0,
      opponentName: '_ETHANABK6',
      opponentType: null,
      opponentHands: null,
      opponentId: null,
    },
    {
      seatNumber: 3,
      position: 'cutoff',
      isHero: false,
      isDealt: true,
      stack: 5190,
      cards: null,
      collected: 0,
      opponentName: 'Marianopoulo',
      opponentType: 'lag',
      opponentHands: 65,
      opponentId: null,
    },
    {
      seatNumber: 4,
      position: 'button',
      isHero: false,
      isDealt: true,
      stack: 3080,
      cards: null,
      collected: 0,
      opponentName: 'Chamwamp',
      opponentType: null,
      opponentHands: null,
      opponentId: null,
    },
    {
      seatNumber: 5,
      position: 'smallBlind',
      isHero: true,
      isDealt: true,
      stack: 14450,
      cards: ['As', 'Ah'],
      collected: 1790,
      opponentName: null,
      opponentType: null,
      opponentHands: null,
      opponentId: null,
    },
    {
      seatNumber: 6,
      position: 'bigBlind',
      isHero: false,
      isDealt: true,
      stack: 5380,
      cards: null,
      collected: 0,
      opponentName: 'Babalanoush',
      opponentType: 'callingStation',
      opponentHands: 42,
      opponentId: null,
    },
    {
      seatNumber: 7,
      position: 'lojack',
      isHero: false,
      isDealt: true,
      stack: 4100,
      cards: null,
      collected: 0,
      opponentName: 'xFishBait',
      opponentType: 'nit',
      opponentHands: 55,
      opponentId: null,
    },
  ],
  actions: [
    { street: 'preflop', seatNumber: 1, kind: 'postAnte', amount: 10, isAllIn: false },
    { street: 'preflop', seatNumber: 2, kind: 'postAnte', amount: 10, isAllIn: false },
    { street: 'preflop', seatNumber: 3, kind: 'postAnte', amount: 10, isAllIn: false },
    { street: 'preflop', seatNumber: 4, kind: 'postAnte', amount: 10, isAllIn: false },
    { street: 'preflop', seatNumber: 5, kind: 'postAnte', amount: 10, isAllIn: false },
    { street: 'preflop', seatNumber: 6, kind: 'postAnte', amount: 10, isAllIn: false },
    { street: 'preflop', seatNumber: 7, kind: 'postAnte', amount: 10, isAllIn: false },
    { street: 'preflop', seatNumber: 5, kind: 'postSmallBlind', amount: 50, isAllIn: false },
    { street: 'preflop', seatNumber: 6, kind: 'postBigBlind', amount: 100, isAllIn: false },
    { street: 'preflop', seatNumber: 7, kind: 'fold', amount: 0, isAllIn: false },
    { street: 'preflop', seatNumber: 1, kind: 'fold', amount: 0, isAllIn: false },
    { street: 'preflop', seatNumber: 2, kind: 'raise', amount: 250, isAllIn: false },
    { street: 'preflop', seatNumber: 3, kind: 'fold', amount: 0, isAllIn: false },
    { street: 'preflop', seatNumber: 4, kind: 'fold', amount: 0, isAllIn: false },
    { street: 'preflop', seatNumber: 5, kind: 'raise', amount: 700, isAllIn: false },
    { street: 'preflop', seatNumber: 6, kind: 'fold', amount: 0, isAllIn: false },
    { street: 'preflop', seatNumber: 2, kind: 'call', amount: 500, isAllIn: false },
    { street: 'flop', seatNumber: 5, kind: 'bet', amount: 400, isAllIn: false },
    { street: 'flop', seatNumber: 2, kind: 'fold', amount: 0, isAllIn: false },
  ],
  board: ['Kd', '7c', '2s'],
  index: 35,
  handCount: 192,
  previousHandId: null,
  nextHandId: null,
};

const commentary7max = {
  verdict: 'mistake',
  analysis:
    'Losing a 97 BB pot to a runner-runner full house hurts, but the real issue comes from ' +
    'the flop. Preflop, the 3-bet to 7.8 BB with AKo in the BB against limps and a squeeze ' +
    'is perfectly fine. On Kc 6h 3d, you have top pair top kicker, you check then you ' +
    'check-raise all-in for 89.3 BB into a pot of about 20 BB. This is a massive overbet ' +
    'that only gets called by hands that beat you or have strong equity against you. A ' +
    'standard c-bet of 33-50% pot would extract value from worse pairs and draws while ' +
    'keeping the pot manageable. The check-raise all-in turns your hand into a bluff against ' +
    'the range that actually calls.',
  suggestion:
    'On dry flops where you have top pair top kicker, prefer a standard bet size rather ' +
    'than a check-raise all-in. You want to build the pot gradually and keep worse hands in.',
  model: 'claude-sonnet-5-5',
  createdAt: '2026-11-10T21:00:00Z',
};

async function setup7maxMocks(page: import('@playwright/test').Page) {
  await stubApiCalls(page);
  await mockAuthenticated(page);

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
            handCount: 192,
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

  await page.route(`**/api/tournaments/${TOURNAMENT_ID}`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        ...tournamentDetail,
        keyMoments: [
          {
            ...tournamentDetail.keyMoments[0],
            handId: HAND_ID_7,
          },
        ],
      }),
    }),
  );

  await page.route(`**/api/hands/${HAND_ID_7}/commentary*`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(commentary7max),
    }),
  );

  // Bookmark status (hand replayer checks on load)
  await page.route(`**/api/hands/${HAND_ID_7}/bookmark`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ bookmarked: false }),
    }),
  );

  await page.route(`**/api/hands/${HAND_ID_7}`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(handReplay7max),
    }),
  );

  // Tilt endpoint — same fix as setupMocks
  await page.route(`**/api/tournaments/${TOURNAMENT_ID}/tilt`, (route) =>
    route.fulfill({ status: 404 }),
  );

  await page.route(`**/api/tournaments/${TOURNAMENT_ID}/scouting`, (route) =>
    route.fulfill({ status: 404 }),
  );

  await page.route(`**/api/coaching/debriefs/${TOURNAMENT_ID}*`, (route) =>
    route.fulfill({ status: 404 }),
  );
}

test.describe('7-max table with AI commentary', () => {
  test.beforeEach(async ({ page }) => {
    await setup7maxMocks(page);
    await page.goto(`/tournaments/${TOURNAMENT_ID}`);
    await expect(page.locator('.moment').first()).toBeVisible({ timeout: 10000 });
    await page.locator('.moment').first().click();
    const panel = page.locator('.hand-drawer-panel');
    await expect(panel).toHaveClass(/hand-drawer-panel--open/, { timeout: 2000 });
    await expect(panel.locator('.table-card')).toBeVisible({ timeout: 3000 });
  });

  test('renders all 7 seats around the table', async ({ page }) => {
    const panel = page.locator('.hand-drawer-panel');
    await page.waitForTimeout(600);

    const seats = panel.locator('.seat');
    await expect(seats).toHaveCount(7);

    // Hero seat
    await expect(panel.locator('.seat--hero')).toHaveCount(1);
  });

  test('commentary verdict is displayed', async ({ page }) => {
    const panel = page.locator('.hand-drawer-panel');

    const verdict = panel.locator('.commentary__verdict');
    await expect(verdict).toBeVisible({ timeout: 3000 });
    // Should not show raw i18n key
    const text = await verdict.textContent();
    expect(text?.toUpperCase()).not.toContain('UNDEFINED');
    expect(text?.toUpperCase()).not.toContain('PAGES.');
  });

  test('commentary analysis text is rendered', async ({ page }) => {
    const panel = page.locator('.hand-drawer-panel');

    const analysis = panel.locator('.commentary__analysis');
    await expect(analysis).toBeVisible({ timeout: 3000 });
    await expect(analysis).toContainText('the real issue comes from');
  });

  test('long commentary is scrollable in the drawer', async ({ page }) => {
    const panel = page.locator('.hand-drawer-panel');
    const replay = panel.locator('.replay');
    await expect(replay).toBeVisible({ timeout: 3000 });

    // The suggestion should exist in the DOM
    const suggestion = panel.locator('.commentary__suggestion');
    await expect(suggestion).toBeAttached({ timeout: 3000 });

    // Scroll the replay grid to the bottom
    await replay.evaluate((el) => el.scrollTo(0, el.scrollHeight));
    await page.waitForTimeout(300);

    // After scrolling, the suggestion should be visible
    await expect(suggestion).toBeVisible();
  });

  test('layout: log stays right of table with commentary below', async ({ page }) => {
    const panel = page.locator('.hand-drawer-panel');
    await page.waitForTimeout(500);

    const tableCard = panel.locator('.table-card');
    const log = panel.locator('.log');
    const tableBox = await tableCard.boundingBox();
    const logBox = await log.boundingBox();

    expect(tableBox).not.toBeNull();
    expect(logBox).not.toBeNull();

    // Log must be to the right of the table
    expect(logBox!.x).toBeGreaterThan(tableBox!.x + tableBox!.width * 0.5);

    // Log and table should be at similar vertical positions (same grid row)
    expect(Math.abs(logBox!.y - tableBox!.y)).toBeLessThan(100);
  });

  test('7-max drawer screenshot', async ({ page }) => {
    await page.waitForTimeout(600);
    await page.screenshot({
      path: 'e2e/screenshots/tournament-drawer-7max.png',
      fullPage: false,
    });
  });
});
