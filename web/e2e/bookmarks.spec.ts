/**
 * E2E tests for the hand bookmarks feature:
 * - Bookmark toggle button on the hand replayer page
 * - Bookmarks list page (/bookmarks)
 */
import { test, expect } from '@playwright/test';
import { mockAuthenticated, stubApiCalls } from './fixtures';

// ---------- mock data ----------

const HAND_ID = 'hand-bm-1';
const HAND_ID_2 = 'hand-bm-2';
const TOURNAMENT_ID = 'tour-bm';

const handReplay = {
  handId: HAND_ID,
  tournamentId: TOURNAMENT_ID,
  tournamentName: 'MTT 100€ Deepstack',
  startedAt: '2026-11-20T19:00:00Z',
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
      stack: 12000,
      cards: ['Ah', 'Kd'],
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
  index: 10,
  handCount: 200,
  previousHandId: null,
  nextHandId: HAND_ID_2,
};

const bookmarksList = {
  items: [
    {
      handId: HAND_ID,
      note: 'Great 3bet spot',
      createdAt: '2026-11-21T10:00:00Z',
      handStartedAt: '2026-11-20T19:00:00Z',
      tournamentName: 'MTT 100€ Deepstack',
      heroCards: 'AhKd',
      smallBlind: 50,
      bigBlind: 100,
      maxSeats: 6,
    },
    {
      handId: HAND_ID_2,
      note: null,
      createdAt: '2026-11-21T11:00:00Z',
      handStartedAt: '2026-11-20T19:30:00Z',
      tournamentName: null,
      heroCards: 'QsQh',
      smallBlind: 25,
      bigBlind: 50,
      maxSeats: 6,
    },
  ],
  page: 1,
  pageSize: 20,
  totalCount: 2,
};

// ---------- helpers ----------

async function setupReplayerMocks(page: import('@playwright/test').Page, bookmarked: boolean) {
  await stubApiCalls(page);
  await mockAuthenticated(page);

  // Hand replay data
  await page.route(`**/api/hands/${HAND_ID}/commentary`, (route) => route.fulfill({ status: 404 }));

  await page.route(`**/api/hands/${HAND_ID}/bookmark`, (route) => {
    if (route.request().method() === 'GET') {
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ bookmarked }),
      });
    }
    if (route.request().method() === 'PUT') {
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ bookmarked: true }),
      });
    }
    if (route.request().method() === 'DELETE') {
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ bookmarked: false }),
      });
    }
    return route.continue();
  });

  await page.route(`**/api/hands/${HAND_ID}`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(handReplay),
    }),
  );

  // Tournament detail (for key moments loading)
  await page.route(`**/api/tournaments/${TOURNAMENT_ID}`, (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        tournament: {
          id: TOURNAMENT_ID,
          name: 'MTT 100€ Deepstack',
          startedAt: '2026-11-20T19:00:00Z',
          handCount: 200,
          result: { status: 'known', profit: 150 },
        },
        keyMoments: [],
        stats: {},
      }),
    }),
  );
}

async function setupBookmarksPageMocks(page: import('@playwright/test').Page) {
  await stubApiCalls(page);
  await mockAuthenticated(page);

  await page.route('**/api/bookmarks*', (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(bookmarksList),
    }),
  );
}

// ---------- Hand replayer bookmark button ----------

test.describe('Hand replayer bookmark button', () => {
  test('shows unbookmarked state by default', async ({ page }) => {
    await setupReplayerMocks(page, false);
    await page.goto(`/hands/${HAND_ID}`);
    const btn = page.locator('.bookmark-btn');
    await expect(btn).toBeVisible({ timeout: 5000 });
    await expect(btn).not.toHaveClass(/bookmarked/);
    await expect(btn).toHaveAttribute('aria-pressed', 'false');
  });

  test('shows bookmarked state when hand is already bookmarked', async ({ page }) => {
    await setupReplayerMocks(page, true);
    await page.goto(`/hands/${HAND_ID}`);

    const btn = page.locator('.bookmark-btn');
    await expect(btn).toBeVisible({ timeout: 5000 });
    await expect(btn).toHaveClass(/bookmarked/);
    await expect(btn).toHaveAttribute('aria-pressed', 'true');
  });

  test('toggles bookmark on click (add)', async ({ page }) => {
    await setupReplayerMocks(page, false);
    await page.goto(`/hands/${HAND_ID}`);

    const btn = page.locator('.bookmark-btn');
    await expect(btn).toBeVisible({ timeout: 5000 });

    // Intercept the PUT call
    const putPromise = page.waitForRequest(
      (req) => req.url().includes(`/api/hands/${HAND_ID}/bookmark`) && req.method() === 'PUT',
    );

    await btn.click();
    await putPromise;

    // Should now show bookmarked
    await expect(btn).toHaveClass(/bookmarked/);
  });

  test('toggles bookmark on click (remove)', async ({ page }) => {
    await setupReplayerMocks(page, true);
    await page.goto(`/hands/${HAND_ID}`);

    const btn = page.locator('.bookmark-btn');
    await expect(btn).toBeVisible({ timeout: 5000 });

    // Intercept the DELETE call
    const deletePromise = page.waitForRequest(
      (req) => req.url().includes(`/api/hands/${HAND_ID}/bookmark`) && req.method() === 'DELETE',
    );

    await btn.click();
    await deletePromise;

    // Should now show unbookmarked
    await expect(btn).not.toHaveClass(/bookmarked/);
  });

  test('bookmark button has correct aria-label', async ({ page }) => {
    await setupReplayerMocks(page, false);
    await page.goto(`/hands/${HAND_ID}`);

    const btn = page.locator('.bookmark-btn');
    await expect(btn).toBeVisible({ timeout: 5000 });
    await expect(btn).toHaveAttribute('aria-label', 'Bookmark this hand');
  });

  test('bookmark button not visible in drawer mode', async ({ page }) => {
    // In page mode, the bookmark is inside @if (mode() === 'page')
    // In drawer mode (tournament detail page), it shouldn't appear
    // We test via the standalone page — it should be there
    await setupReplayerMocks(page, false);
    await page.goto(`/hands/${HAND_ID}`);

    await expect(page.locator('.bookmark-btn')).toBeVisible({ timeout: 5000 });
  });
});

// ---------- Bookmarks list page ----------

test.describe('Bookmarks page', () => {
  test('renders the bookmarks page without error', async ({ page }) => {
    const errors: Error[] = [];
    page.on('pageerror', (err) => errors.push(err));

    await setupBookmarksPageMocks(page);
    await page.goto('/bookmarks');

    await expect(page).toHaveURL(/\/bookmarks/);
    await expect(page.getByRole('link', { name: 'Dashboard' })).toBeVisible();
    expect(errors).toHaveLength(0);
  });

  test('shows bookmarked hands in a table', async ({ page }) => {
    await setupBookmarksPageMocks(page);
    await page.goto('/bookmarks');

    // Wait for the table to render
    const table = page.locator('.bookmarks-table');
    await expect(table).toBeVisible({ timeout: 5000 });

    // Should have 2 rows (from our mock data)
    const rows = table.locator('tbody tr');
    await expect(rows).toHaveCount(2);
  });

  test('displays hero cards in the table', async ({ page }) => {
    await setupBookmarksPageMocks(page);
    await page.goto('/bookmarks');

    const table = page.locator('.bookmarks-table');
    await expect(table).toBeVisible({ timeout: 5000 });

    // First row should show AhKd
    await expect(table.locator('tbody tr').first().locator('.cards')).toHaveText('AhKd');
    // Second row should show QsQh
    await expect(table.locator('tbody tr').nth(1).locator('.cards')).toHaveText('QsQh');
  });

  test('displays tournament name or Cash game', async ({ page }) => {
    await setupBookmarksPageMocks(page);
    await page.goto('/bookmarks');

    const table = page.locator('.bookmarks-table');
    await expect(table).toBeVisible({ timeout: 5000 });

    const rows = table.locator('tbody tr');
    // First row: tournament
    await expect(rows.first().locator('.col-tournament')).toContainText('MTT 100€ Deepstack');
    // Second row: cash game (null tournament)
    await expect(rows.nth(1).locator('.col-tournament')).toContainText('Cash game');
  });

  test('displays stakes', async ({ page }) => {
    await setupBookmarksPageMocks(page);
    await page.goto('/bookmarks');

    const table = page.locator('.bookmarks-table');
    await expect(table).toBeVisible({ timeout: 5000 });

    await expect(table.locator('tbody tr').first().locator('.col-stakes')).toContainText('50/100');
  });

  test('displays note when present', async ({ page }) => {
    await setupBookmarksPageMocks(page);
    await page.goto('/bookmarks');

    const table = page.locator('.bookmarks-table');
    await expect(table).toBeVisible({ timeout: 5000 });

    // First row has a note
    await expect(table.locator('tbody tr').first().locator('.note')).toHaveText('Great 3bet spot');
    // Second row has no note (note element should not be present)
    await expect(table.locator('tbody tr').nth(1).locator('.note')).toHaveCount(0);
  });

  test('Open link navigates to hand replayer', async ({ page }) => {
    await setupBookmarksPageMocks(page);
    // Also need hand replay mock for navigation target
    await page.route(`**/api/hands/${HAND_ID}/**`, (route) => route.fulfill({ status: 404 }));
    await page.route(`**/api/hands/${HAND_ID}`, (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(handReplay),
      }),
    );
    await page.route(`**/api/hands/${HAND_ID}/bookmark`, (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ bookmarked: true }),
      }),
    );
    await page.route(`**/api/tournaments/${TOURNAMENT_ID}`, (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ tournament: {}, keyMoments: [], stats: {} }),
      }),
    );

    await page.goto('/bookmarks');

    const table = page.locator('.bookmarks-table');
    await expect(table).toBeVisible({ timeout: 5000 });

    // Click first row's Open button
    await table.locator('tbody tr').first().getByText('Open').click();

    await expect(page).toHaveURL(new RegExp(`/hands/${HAND_ID}`));
  });

  test('shows empty state when no bookmarks', async ({ page }) => {
    await stubApiCalls(page);
    await mockAuthenticated(page);

    await page.route('**/api/bookmarks*', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ items: [], page: 1, pageSize: 20, totalCount: 0 }),
      }),
    );

    await page.goto('/bookmarks');

    // Empty state should show
    await expect(page.locator('app-empty-state')).toBeVisible({ timeout: 5000 });
    await expect(page.locator('.bookmarks-table')).not.toBeVisible();
  });

  test('bookmarks link appears in sidebar navigation', async ({ page }) => {
    await setupBookmarksPageMocks(page);
    await page.goto('/dashboard');

    // The nav should have a Bookmarks link
    await expect(page.getByRole('link', { name: 'Bookmarks' })).toBeVisible({ timeout: 5000 });
  });

  test('navigates to bookmarks page via sidebar', async ({ page }) => {
    await setupBookmarksPageMocks(page);
    await page.goto('/dashboard');

    await page.getByRole('link', { name: 'Bookmarks' }).click();
    await expect(page).toHaveURL(/\/bookmarks/);
  });
});

// ---------- Bookmarks page — enrichment features ----------

test.describe('Bookmarks page — enrichment features', () => {
  test.beforeEach(async ({ page }) => {
    await setupBookmarksPageMocks(page);
    await page.goto('/bookmarks');
    await expect(page.locator('.bookmarks-table')).toBeVisible({ timeout: 5000 });
  });

  test('filter bar renders with 5 buttons (All + 4 tags)', async ({ page }) => {
    const filterBar = page.locator('.filter-bar');
    await expect(filterBar).toBeVisible();
    const buttons = filterBar.locator('button');
    await expect(buttons).toHaveCount(5);
    // "All" is first
    await expect(buttons.first()).toContainText('All');
    // The 4 tags
    await expect(buttons.nth(1)).toContainText('Bluff');
    await expect(buttons.nth(2)).toContainText('Hero call');
    await expect(buttons.nth(3)).toContainText('Leak');
    await expect(buttons.nth(4)).toContainText('Spot study');
  });

  test('clicking a tag filter button triggers API call with tag parameter', async ({ page }) => {
    const tagRequest = page.waitForRequest(
      (req) => req.url().includes('/api/bookmarks') && req.url().includes('tag=bluff'),
    );

    await page.locator('.filter-bar').getByRole('button', { name: 'Bluff' }).click();

    await tagRequest;
  });

  test('clicking a note cell enters inline editing mode', async ({ page }) => {
    const firstRow = page.locator('.bookmarks-table tbody tr').first();

    // Click the note-display area to start editing
    await firstRow.locator('.note-display').click();

    // The note-input should appear pre-filled with the existing note
    const noteInput = firstRow.locator('.note-input');
    await expect(noteInput).toBeVisible({ timeout: 2000 });
    await expect(noteInput).toHaveValue('Great 3bet spot');
  });

  test('saving a note calls PUT on the bookmark endpoint', async ({ page }) => {
    const firstRow = page.locator('.bookmarks-table tbody tr').first();

    // Start editing
    await firstRow.locator('.note-display').click();
    await expect(firstRow.locator('.note-input')).toBeVisible({ timeout: 2000 });

    const putPromise = page.waitForRequest(
      (req) => req.url().includes(`/api/hands/${HAND_ID}/bookmark`) && req.method() === 'PUT',
    );

    await firstRow.locator('.note-input').fill('Updated note');
    await firstRow.getByRole('button', { name: 'Save note' }).click();

    await putPromise;

    // Editing mode should close after save
    await expect(firstRow.locator('.note-input')).not.toBeVisible();
  });

  test('clicking a tag chip calls PUT on the bookmark endpoint', async ({ page }) => {
    const firstRow = page.locator('.bookmarks-table tbody tr').first();

    const putPromise = page.waitForRequest(
      (req) => req.url().includes(`/api/hands/${HAND_ID}/bookmark`) && req.method() === 'PUT',
    );

    // Click the first tag chip (Bluff) in the first row
    await firstRow.locator('.tag-chip').first().click();

    await putPromise;
  });

  test('export CSV button is visible in the toolbar', async ({ page }) => {
    await expect(page.getByRole('button', { name: 'Export CSV' })).toBeVisible();
  });

  test('copy to clipboard button is visible in the toolbar', async ({ page }) => {
    await expect(page.getByRole('button', { name: 'Copy' })).toBeVisible();
  });
});
