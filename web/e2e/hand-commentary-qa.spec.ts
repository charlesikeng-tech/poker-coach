/**
 * E2E tests for the hand commentary Q&A section.
 * Verifies that the coaching Q&A panel appears below the AI commentary
 * in the hand replayer and that suggestion buttons are accessible.
 */
import { test, expect } from '@playwright/test';
import { mockAuthenticated, stubApiCalls } from './fixtures';

// ---------- mock data ----------

const HAND_ID = 'hand-qa-1';
const TOURNAMENT_ID = 'tour-qa-1';

const handReplay = {
  handId: HAND_ID,
  tournamentId: TOURNAMENT_ID,
  tournamentName: 'MTT 50€',
  startedAt: '2026-11-24T20:00:00Z',
  level: 5,
  smallBlind: 50,
  bigBlind: 100,
  ante: 10,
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
      opponentHands: 100,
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
      opponentType: null,
      opponentHands: null,
      opponentId: null,
    },
    {
      seatNumber: 3,
      position: 'button',
      isHero: true,
      isDealt: true,
      stack: 8000,
      cards: ['Ah', 'Kd'],
      collected: 1550,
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
  index: 10,
  handCount: 150,
  previousHandId: null,
  nextHandId: null,
};

const commentary = {
  verdict: 'mistake',
  analysis:
    'Raising AKo from the button is correct. On K-high flop you have top pair top kicker. ' +
    'A standard c-bet would have extracted value from worse pairs and draws.',
  suggestion: 'On dry boards with TPTK, prefer a 33-50% pot c-bet to build the pot gradually.',
  model: 'claude-sonnet-5-5',
  createdAt: '2026-11-24T20:30:00Z',
};

// ---------- helpers ----------

async function setupMocks(page: import('@playwright/test').Page) {
  await stubApiCalls(page);
  await mockAuthenticated(page);

  // Commentary for this hand — return valid data so the Q&A section renders
  await page.route(`**/api/hands/${HAND_ID}/commentary*`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(commentary),
    }),
  );

  // Bookmark status
  await page.route(`**/api/hands/${HAND_ID}/bookmark`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ bookmarked: false }),
    }),
  );

  // Hand replay data
  await page.route(`**/api/hands/${HAND_ID}`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(handReplay),
    }),
  );

  // Tournament detail (key moments) — return a minimal valid structure
  await page.route(`**/api/tournaments/${TOURNAMENT_ID}`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ tournament: {}, keyMoments: [], stats: {} }),
    }),
  );
}

// ---------- tests ----------

test.describe('Hand commentary Q&A', () => {
  test.beforeEach(async ({ page }) => {
    await setupMocks(page);
    await page.goto(`/hands/${HAND_ID}`);

    // Wait for the commentary to load — confirms the Q&A section is present
    await expect(page.locator('.commentary__analysis')).toBeVisible({ timeout: 8000 });
  });

  test('Q&A toggle button appears below the commentary', async ({ page }) => {
    const qaToggle = page.locator('.qa__toggle');
    await expect(qaToggle).toBeVisible();
    // Should show the "Ask the coach" label
    await expect(qaToggle).toContainText('Ask the coach');
  });

  test('Q&A toggle shows credit cost', async ({ page }) => {
    const qaToggle = page.locator('.qa__toggle');
    await expect(qaToggle).toBeVisible();
    // Credit cost label is rendered as a separate span inside the toggle
    await expect(qaToggle.locator('.qa__credits')).toBeVisible();
  });

  test('expanding Q&A reveals suggestion chips', async ({ page }) => {
    // Expand the Q&A
    await page.locator('.qa__toggle').click();

    // Suggestion chips should appear
    const suggestions = page.locator('.qa__suggestions');
    await expect(suggestions).toBeVisible({ timeout: 2000 });

    const chips = suggestions.locator('.qa__chip');
    await expect(chips).toHaveCount(3);

    await expect(chips.nth(0)).toContainText('Was there a better line here?');
    await expect(chips.nth(1)).toContainText('What range should I have in this spot?');
    await expect(chips.nth(2)).toContainText('How should I adjust against this opponent type?');
  });

  test('expanding Q&A reveals the question textarea', async ({ page }) => {
    await page.locator('.qa__toggle').click();

    const textarea = page.locator('.qa__textarea');
    await expect(textarea).toBeVisible({ timeout: 2000 });
  });

  test('clicking a suggestion fills the textarea', async ({ page }) => {
    await page.locator('.qa__toggle').click();
    await expect(page.locator('.qa__suggestions')).toBeVisible({ timeout: 2000 });

    // Click the first suggestion chip
    await page.locator('.qa__chip').first().click();

    const textarea = page.locator('.qa__textarea');
    await expect(textarea).toHaveValue('Was there a better line here?');
  });

  test('commentary stays in the left column, action log on the right', async ({ page }) => {
    // Ensure we're at desktop width
    await page.setViewportSize({ width: 1280, height: 900 });

    const commentary = page.locator('.commentary');
    const log = page.locator('.log');

    await expect(commentary).toBeVisible();
    await expect(log).toBeVisible();

    const commentaryBox = await commentary.boundingBox();
    const logBox = await log.boundingBox();

    // Commentary must be to the LEFT of the action log (not spanning full width underneath)
    expect(commentaryBox!.x + commentaryBox!.width).toBeLessThanOrEqual(logBox!.x + 2);

    // Commentary must NOT extend to the right edge of the log
    expect(commentaryBox!.x + commentaryBox!.width).toBeLessThan(logBox!.x + logBox!.width);
  });
});
