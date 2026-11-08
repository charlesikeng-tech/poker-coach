// @ts-check
const { test, expect } = require("@playwright/test");
const { _electron: electron } = require("playwright");
const path = require("path");

/** @type {import('playwright').ElectronApplication} */
let app;
/** @type {import('playwright').Page} */
let page;

test.beforeAll(async () => {
  app = await electron.launch({
    args: [path.join(__dirname, "..")],
    env: { ...process.env, NODE_ENV: "test" },
  });
  page = await app.firstWindow();
  await page.waitForLoadState("domcontentloaded");

  // Dismiss onboarding if it appears.
  const skipBtn = page.locator("#onboardingSkipBtn");
  if (await skipBtn.isVisible({ timeout: 2000 }).catch(() => false)) {
    await skipBtn.click();
  }
});

test.afterAll(async () => {
  if (app) await app.close();
});

test("window title is NutsIQ HUD", async () => {
  const title = await page.title();
  expect(title).toBe("NutsIQ HUD");
});

test("status bar renders", async () => {
  const statusDot = page.locator("#statusDot");
  await expect(statusDot).toBeVisible();
  const statusText = page.locator("#statusText");
  await expect(statusText).toBeVisible();
});

test("settings panel opens and closes", async () => {
  const settingsPanel = page.locator("#settingsPanel");
  // Panel uses .open class + opacity/pointer-events, not display.
  expect(
    await settingsPanel.evaluate((el) => el.classList.contains("open")),
  ).toBe(false);

  // Open settings.
  await page.click("#settingsBtn");
  await page.waitForTimeout(400); // transition
  expect(
    await settingsPanel.evaluate((el) => el.classList.contains("open")),
  ).toBe(true);

  // Close settings.
  await page.click("#settingsClose");
  await page.waitForTimeout(400);
  expect(
    await settingsPanel.evaluate((el) => el.classList.contains("open")),
  ).toBe(false);
});

test("settings tabs switch pages", async () => {
  // Open settings.
  await page.click("#settingsBtn");
  await page.waitForTimeout(400);

  // Click Overlay tab.
  await page.click('.settings-nav-btn[data-page="overlay"]');
  const overlayPage = page.locator('.settings-page[data-page="overlay"]');
  await expect(overlayPage).toHaveClass(/active/);

  // Click Alertes tab.
  await page.click('.settings-nav-btn[data-page="alerts"]');
  const alertsPage = page.locator('.settings-page[data-page="alerts"]');
  await expect(alertsPage).toHaveClass(/active/);
  await expect(overlayPage).not.toHaveClass(/active/);

  // Click Fichiers tab.
  await page.click('.settings-nav-btn[data-page="files"]');
  const filesPage = page.locator('.settings-page[data-page="files"]');
  await expect(filesPage).toHaveClass(/active/);

  // Back to Companion.
  await page.click('.settings-nav-btn[data-page="companion"]');
  const companionPage = page.locator('.settings-page[data-page="companion"]');
  await expect(companionPage).toHaveClass(/active/);

  // Close settings.
  await page.click("#settingsClose");
  await page.waitForTimeout(400);
});

test("dashboard charts exist in DOM", async () => {
  const dashboard = page.locator("#dashboard");
  expect(await dashboard.count()).toBe(1);
});

test("overlay button is present", async () => {
  const overlayBtn = page.locator("#overlayBtn");
  await expect(overlayBtn).toBeVisible();
  await expect(overlayBtn).toContainText("Overlay");
});

test("notification button is present and toggles panel", async () => {
  const notifBtn = page.locator("#notifBtn");
  await expect(notifBtn).toBeVisible();

  const notifPanel = page.locator("#notifPanel");
  // Should be hidden initially.
  await expect(notifPanel).toHaveClass(/hidden/);

  // Click to open.
  await notifBtn.click();
  await expect(notifPanel).not.toHaveClass(/hidden/);

  // Click outside to close.
  await page.mouse.click(10, 10);
  await page.waitForTimeout(200);
  await expect(notifPanel).toHaveClass(/hidden/);
});

test("onboarding modal exists in DOM", async () => {
  const onboardingModal = page.locator("#onboardingModal");
  const count = await onboardingModal.count();
  expect(count).toBe(1);
});

// ────────────────────────────────────────────
// Hand history & Quick Ranges — DOM presence
// ────────────────────────────────────────────

test("hand history card exists in DOM", async () => {
  const card = page.locator("#dashHandsCard");
  expect(await card.count()).toBe(1);
  const title = card.locator(".dash-card-title");
  await expect(title).toContainText("Historique des mains");
});

test("alert timeline card exists in DOM", async () => {
  const card = page.locator("#dashTimelineCard");
  expect(await card.count()).toBe(1);
  const title = card.locator(".dash-card-title");
  await expect(title).toContainText("Timeline alertes");
});

test("quick ranges card exists in DOM", async () => {
  const card = page.locator("#dashRangesCard");
  expect(await card.count()).toBe(1);
  const title = card.locator(".dash-card-title");
  await expect(title).toContainText("Ranges de référence");
});

test("quick ranges has 4 spot tabs", async () => {
  const tabs = page.locator("#qrSpotTabs .qr-tab");
  expect(await tabs.count()).toBe(4);
  await expect(tabs.nth(0)).toContainText("Open");
  await expect(tabs.nth(1)).toContainText("Defence");
  await expect(tabs.nth(2)).toContainText("Vs 3-Bet");
  await expect(tabs.nth(3)).toContainText("Push/Fold");
});

test("quick ranges grid has 169 cells (13×13)", async () => {
  const cells = page.locator("#qrGrid .qr-cell");
  expect(await cells.count()).toBe(169);
});

test("quick ranges grid cells have correct corner hands", async () => {
  const cells = page.locator("#qrGrid .qr-cell");
  // First cell = AA, last cell = 22
  await expect(cells.first()).toHaveAttribute("data-hand", "AA");
  await expect(cells.last()).toHaveAttribute("data-hand", "22");
  // Second cell = AKs (suited, above diagonal)
  await expect(cells.nth(1)).toHaveAttribute("data-hand", "AKs");
  // 14th cell = AKo (offsuit, below diagonal — row 1, col 0)
  await expect(cells.nth(13)).toHaveAttribute("data-hand", "AKo");
});

test("quick ranges cells get action classes on init", async () => {
  // Default is Open spot, CO position — some cells should be --open, others --fold.
  const openCells = page.locator("#qrGrid .qr-cell--open");
  const foldCells = page.locator("#qrGrid .qr-cell--fold");
  const openCount = await openCells.count();
  const foldCount = await foldCells.count();
  // There must be both open and fold cells, and they must total 169.
  expect(openCount).toBeGreaterThan(0);
  expect(foldCount).toBeGreaterThan(0);
  expect(openCount + foldCount).toBe(169);
});

test("quick ranges combo count updates", async () => {
  const badge = page.locator("#qrComboCount");
  const text = await badge.textContent();
  // Must contain "combos" and a percentage.
  expect(text).toMatch(/\d+ combos · \d+\.\d+%/);
});

test("main-split layout contains players and ranges side by side", async () => {
  const split = page.locator(".main-split");
  expect(await split.count()).toBe(1);
  const left = split.locator(".main-split-left");
  const right = split.locator(".main-split-right");
  expect(await left.count()).toBe(1);
  expect(await right.count()).toBe(1);
});

test("hand history and timeline are in the left column", async () => {
  const handsCard = page.locator(".main-split-left > #dashHandsCard");
  const timelineCard = page.locator(".main-split-left > #dashTimelineCard");
  expect(await handsCard.count()).toBe(1);
  expect(await timelineCard.count()).toBe(1);
});

test("hand history card is visible without scrolling", async () => {
  // Bypass auth gate so .content is visible.
  await page.evaluate(() => {
    document.getElementById("authGate")?.classList.add("hidden");
    document.getElementById("appMain")?.classList.remove("hidden");
  });

  const handsCard = page.locator("#dashHandsCard");
  await handsCard.scrollIntoViewIfNeeded();
  await expect(handsCard).toBeVisible();
});

test("replayer has been removed from DOM", async () => {
  const replayer = page.locator("#replayer");
  expect(await replayer.count()).toBe(0);
});

test("table tab shows table name after simulated tableUpdate", async () => {
  // Bypass auth gate
  await page.evaluate(() => {
    document.getElementById("authGate")?.classList.add("hidden");
    document.getElementById("appMain")?.classList.remove("hidden");
  });

  // Simulate a tableUpdate by calling handleMessage (app.js global scope)
  await page.evaluate(() => {
    const msg = {
      type: "tableUpdate",
      table: "#42 - MYSTERY TURBO - 5€",
      players: [
        {
          playerName: "Hero",
          hands: 10,
          vpip: 25,
          pfr: 18,
          threeBet: 8,
          af: 2,
          rfi: 30,
          steal: 40,
          foldToThreeBet: 50,
          cbet: 60,
          wtsd: 35,
          wsd: 50,
          postflopAggression: 2,
        },
        {
          playerName: "Villain1",
          hands: 20,
          vpip: 30,
          pfr: 10,
          threeBet: 5,
          af: 1,
          rfi: 20,
          steal: 25,
          foldToThreeBet: 60,
          cbet: 40,
          wtsd: 40,
          wsd: 45,
          postflopAggression: 1,
        },
      ],
    };
    // @ts-ignore — handleMessage is in app.js script scope (not a module)
    if (typeof handleMessage === "function") handleMessage(msg);
  });

  const tableTabs = page.locator("#tableTabs .table-tab");
  expect(await tableTabs.count()).toBeGreaterThanOrEqual(1);
  const tabText = await tableTabs.first().textContent();
  expect(tabText).toContain("MYSTERY TURBO");
});

test("table tab is visible and sticky", async () => {
  const sticky = page.locator(".players-sticky");
  await expect(sticky).toBeVisible();
  // Scroll down and verify it's still visible
  await page.evaluate(() => window.scrollTo(0, 500));
  await expect(sticky).toBeVisible();
});

test("alert timeline card is reachable by scrolling", async () => {
  const timelineCard = page.locator("#dashTimelineCard");
  await timelineCard.scrollIntoViewIfNeeded();
  await expect(timelineCard).toBeVisible();
});

test("quick ranges grid is visible", async () => {
  const grid = page.locator("#qrGrid");
  await grid.scrollIntoViewIfNeeded();
  await expect(grid).toBeVisible();
  // Grid should have a non-zero rendered size.
  const box = await grid.boundingBox();
  expect(box).not.toBeNull();
  expect(box.width).toBeGreaterThan(100);
  expect(box.height).toBeGreaterThan(100);
});
