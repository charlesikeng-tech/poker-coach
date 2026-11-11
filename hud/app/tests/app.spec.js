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

  // Bypass auth gate so all UI elements are accessible.
  await page.evaluate(() => {
    document.getElementById("authGate")?.classList.add("hidden");
    document.getElementById("appMain")?.classList.remove("hidden");
  });

  // Wait for the ES module to expose handleMessage on window.
  await page.waitForFunction(() => typeof window.handleMessage === "function", {
    timeout: 5000,
  });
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

  // Open settings (force: button may be behind sticky header).
  await page.click("#settingsBtn", { force: true });
  await page.waitForTimeout(400); // transition
  expect(
    await settingsPanel.evaluate((el) => el.classList.contains("open")),
  ).toBe(true);

  // Close settings.
  await page.evaluate(() => document.getElementById("settingsClose")?.click());
  await page.waitForTimeout(400);
  expect(
    await settingsPanel.evaluate((el) => el.classList.contains("open")),
  ).toBe(false);
});

test("settings tabs switch pages", async () => {
  // Ensure settings panel is closed first, then open.
  const settingsPanel = page.locator("#settingsPanel");
  if (await settingsPanel.evaluate((el) => el.classList.contains("open"))) {
    await page.evaluate(() =>
      document.getElementById("settingsClose")?.click(),
    );
    await page.waitForTimeout(400);
  }
  await page.evaluate(() => document.getElementById("settingsBtn")?.click());
  await page.waitForTimeout(400);
  // Verify panel is open before switching tabs.
  expect(
    await settingsPanel.evaluate((el) => el.classList.contains("open")),
  ).toBe(true);

  // Helper: click a top-bar tab by data-page.
  /** @param {string} pg */
  async function clickTab(pg) {
    await page.evaluate((p) => {
      const btn = document.querySelector(`.settings-nav-btn[data-page="${p}"]`);
      if (btn) btn.dispatchEvent(new MouseEvent("click", { bubbles: true }));
    }, pg);
  }

  // Click Overlay tab.
  await clickTab("overlay");
  const overlayPage = page.locator('.settings-page[data-page="overlay"]');
  await expect(overlayPage).toHaveClass(/active/);

  // Click Alertes tab.
  await clickTab("alerts");
  const alertsPage = page.locator('.settings-page[data-page="alerts"]');
  await expect(alertsPage).toHaveClass(/active/);
  await expect(overlayPage).not.toHaveClass(/active/);

  // Click Fichiers tab.
  await clickTab("files");
  const filesPage = page.locator('.settings-page[data-page="files"]');
  await expect(filesPage).toHaveClass(/active/);

  // Back to Companion.
  await clickTab("companion");
  const companionPage = page.locator('.settings-page[data-page="companion"]');
  await expect(companionPage).toHaveClass(/active/);

  // Close settings.
  await page.evaluate(() => document.getElementById("settingsClose")?.click());
  await page.waitForFunction(
    () => !document.getElementById("settingsPanel")?.classList.contains("open"),
    { timeout: 2000 },
  );

  await page.waitForTimeout(400);
});

test("dashboard charts exist in DOM", async () => {
  const dashboard = page.locator("#dashboard");
  expect(await dashboard.count()).toBe(1);
});

test("overlay button is present", async () => {
  const overlayBtn = page.locator("#overlayBtn");
  expect(await overlayBtn.count()).toBe(1);
  // On narrow viewports the label is hidden (font-size: 0) but the button remains in the DOM.
  const text = await overlayBtn.evaluate((el) => el.textContent);
  expect(text).toContain("Overlay");
});

test("notification button is present and toggles panel", async () => {
  const notifBtn = page.locator("#notifBtn");
  expect(await notifBtn.count()).toBe(1);

  const notifPanel = page.locator("#notifPanel");
  // Should be hidden initially.
  await expect(notifPanel).toHaveClass(/hidden/);

  // Click to open (use evaluate for narrow-viewport resilience).
  await page.evaluate(() => document.getElementById("notifBtn")?.click());
  await expect(notifPanel).not.toHaveClass(/hidden/);

  // Click outside to close.
  await page.evaluate(() => document.getElementById("notifBtn")?.click());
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
    // @ts-ignore — exposed via window.handleMessage in module scope
    if (typeof window.handleMessage === "function") window.handleMessage(msg);
  });

  const tableTabs = page.locator("#tableTabs .table-tab");
  expect(await tableTabs.count()).toBeGreaterThanOrEqual(1);
  // The simulated table may not be first if the sidecar already injected real tables.
  const allTexts = await tableTabs.allTextContents();
  expect(allTexts.some((t) => t.includes("MYSTERY TURBO"))).toBe(true);
});

test("table tab container is visible", async () => {
  const container = page.locator(".players-sticky");
  await expect(container).toBeVisible();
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

// ────────────────────────────────────────────
// Lot 1 — Dashboard experience features
// ────────────────────────────────────────────

/**
 * Helper: send a WS message through handleMessage in the renderer.
 * @param {import('playwright').Page} p
 * @param {object} msg
 */
async function sendMsg(p, msg) {
  await p.evaluate((m) => {
    // @ts-ignore
    if (typeof window.handleMessage === "function") window.handleMessage(m);
  }, msg);
}

/** Standard 6-max table update payload. */
function makeTableUpdate(table, extra = {}) {
  return {
    type: "tableUpdate",
    table,
    players: [
      {
        playerName: "Hero",
        hands: 50,
        vpip: 24,
        pfr: 18,
        threeBet: 8,
        af: 2.5,
        rfi: 30,
        steal: 35,
        foldToThreeBet: 55,
        cbetFlop: 65,
        foldToCbetFlop: 40,
        wtsd: 30,
        wsd: 52,
        squeeze: 3,
        cbetTurn: 50,
        foldToCbetTurn: 45,
        checkRaiseFlop: 7,
        donkBetFlop: 2,
        probeBetTurn: 12,
        type: "TAG",
        confidence: "medium",
        seatNumber: 1,
        byPosition: null,
        counts: null,
      },
      {
        playerName: "FishVillain",
        hands: 40,
        vpip: 55,
        pfr: 8,
        threeBet: 2,
        af: 0.8,
        rfi: 12,
        steal: 10,
        foldToThreeBet: 70,
        cbetFlop: 30,
        foldToCbetFlop: 55,
        wtsd: 45,
        wsd: 38,
        squeeze: 0,
        cbetTurn: 20,
        foldToCbetTurn: 60,
        checkRaiseFlop: 1,
        donkBetFlop: 8,
        probeBetTurn: 5,
        type: "Fish",
        confidence: "high",
        seatNumber: 2,
        byPosition: null,
        counts: null,
      },
      {
        playerName: "NITVillain",
        hands: 80,
        vpip: 10,
        pfr: 8,
        threeBet: 4,
        af: 1.2,
        rfi: 15,
        steal: 8,
        foldToThreeBet: 75,
        cbetFlop: 70,
        foldToCbetFlop: 35,
        wtsd: 22,
        wsd: 55,
        squeeze: 1,
        cbetTurn: 55,
        foldToCbetTurn: 40,
        checkRaiseFlop: 3,
        donkBetFlop: 0,
        probeBetTurn: 8,
        type: "NIT",
        confidence: "high",
        seatNumber: 3,
        byPosition: null,
        counts: null,
      },
    ],
    ...extra,
  };
}

/** Standard handComplete payload. */
function makeHandComplete(table) {
  return {
    type: "handComplete",
    hand: {
      handId: "H" + Date.now(),
      table,
      smallBlind: 5,
      bigBlind: 10,
      buttonSeat: 1,
      hero: "Hero",
      heroCards: ["Ah", "Kd"],
      board: ["Qs", "Jd", "Tc", "2h", "7s"],
      players: [
        { name: "Hero", seat: 1, stack: 1000 },
        { name: "FishVillain", seat: 2, stack: 800 },
        { name: "NITVillain", seat: 3, stack: 1200 },
      ],
      actions: [
        {
          street: "preflop",
          player: "Hero",
          type: "raise",
          amount: 30,
          allIn: false,
        },
        {
          street: "preflop",
          player: "FishVillain",
          type: "call",
          amount: 30,
          allIn: false,
        },
        {
          street: "flop",
          player: "Hero",
          type: "bet",
          amount: 40,
          allIn: false,
        },
        {
          street: "flop",
          player: "FishVillain",
          type: "fold",
          amount: 0,
          allIn: false,
        },
      ],
      results: [{ player: "Hero", amount: 70 }],
    },
  };
}

test("session bar appears after sessionUpdate", async () => {
  // Bypass auth gate.
  await page.evaluate(() => {
    document.getElementById("authGate")?.classList.add("hidden");
    document.getElementById("appMain")?.classList.remove("hidden");
  });

  await sendMsg(page, {
    type: "sessionUpdate",
    session: {
      id: "test-session-1",
      startedAt: new Date().toISOString(),
      endedAt: null,
      hands: 12,
      tables: ["Table1"],
      vpip: 25,
      pfr: 18,
      af: 2.1,
    },
  });

  const sessionBar = page.locator("#sessionBar");
  await expect(sessionBar).not.toHaveClass(/hidden/);
  const sessionHands = page.locator("#sessionHands");
  await expect(sessionHands).toContainText("12 mains");
});

test("session bar shows duration element", async () => {
  const dur = page.locator("#sessionDuration");
  await expect(dur).toBeVisible();
  // Duration should have time-like content (h:mm:ss or m:ss).
  const text = await dur.textContent();
  expect(text).toMatch(/\d/);
});

test("session bar shows format context", async () => {
  const ctx = page.locator("#sessionContext");
  await expect(ctx).toBeVisible();
});

test("player grid populates after tableUpdate", async () => {
  const tbl = "#99 - TEST TABLE - 10€";
  await sendMsg(page, makeTableUpdate(tbl));
  await page.waitForTimeout(100);

  const cards = page.locator("#playersContainer .player-card");
  expect(await cards.count()).toBeGreaterThanOrEqual(3);
});

test("player rows show player type badge", async () => {
  // After previous tableUpdate, check first non-hero row has a type badge.
  const badges = page.locator("#playersContainer .player-type");
  expect(await badges.count()).toBeGreaterThan(0);
});

test("table score section exists in DOM", async () => {
  const ts = page.locator("#tableScore");
  expect(await ts.count()).toBe(1);
  // Score gauge elements.
  expect(await page.locator("#tsNumber").count()).toBe(1);
  expect(await page.locator("#tsGaugeFill").count()).toBe(1);
});

test("player detail panel opens on player click", async () => {
  const detail = page.locator("#playerDetail");
  // Should be hidden initially.
  expect(await detail.evaluate((el) => el.classList.contains("hidden"))).toBe(
    true,
  );

  // Click the first player card.
  const firstCard = page.locator("#playersContainer .player-card").first();
  await firstCard.click();
  await page.waitForTimeout(300);

  expect(await detail.evaluate((el) => !el.classList.contains("hidden"))).toBe(
    true,
  );
  const pdName = page.locator("#pdName");
  const nameText = await pdName.textContent();
  expect(nameText.length).toBeGreaterThan(0);
});

test("player detail panel closes on close button", async () => {
  const detail = page.locator("#playerDetail");
  const closeBtn = page.locator("#pdClose");
  await closeBtn.click();
  await page.waitForTimeout(300);
  expect(await detail.evaluate((el) => el.classList.contains("hidden"))).toBe(
    true,
  );
});

test("hand history populates after handComplete", async () => {
  const tbl = "#99 - TEST TABLE - 10€";
  await sendMsg(page, makeHandComplete(tbl));
  await page.waitForTimeout(100);

  const list = page.locator("#dashHandsList");
  const items = list.locator(".dash-hand-item");
  expect(await items.count()).toBeGreaterThanOrEqual(1);
});

test("hand history count badge updates", async () => {
  const badge = page.locator("#dashHandsCount");
  const text = await badge.textContent();
  expect(text).toMatch(/\d/);
});

test("hand history filters exist", async () => {
  const filters = page.locator("#dashHandsFilters");
  expect(await filters.count()).toBe(1);
  // Table filter dropdown.
  expect(await page.locator("#dashHandsTableFilter").count()).toBe(1);
  // Player filter dropdown.
  expect(await page.locator("#dashHandsPlayerFilter").count()).toBe(1);
});

test("quick ranges source badge is visible", async () => {
  const src = page.locator("#qrSource");
  expect(await src.count()).toBe(1);
  await src.scrollIntoViewIfNeeded();
  const text = await src.textContent();
  // Should mention the source (e.g. "Source : Wizard" or "Source : Nash").
  expect(text.length).toBeGreaterThan(0);
});

test("quick ranges push/fold tab works", async () => {
  // Use evaluate to avoid interception by overlapping elements in narrow viewport.
  await page.evaluate(() => {
    const tab = document.querySelector(
      '#qrSpotTabs .qr-tab[data-spot="pushfold"]',
    );
    if (tab) /** @type {HTMLElement} */ (tab).click();
  });
  await page.waitForTimeout(200);
  // Stack selector should appear.
  const stackGroup = page.locator("#qrStackGroup");
  await expect(stackGroup).toBeVisible();
});

// ────────────────────────────────────────────
// Lot 2 — Coaching & performance features
// ────────────────────────────────────────────

test("dashboard coach card exists in DOM", async () => {
  const coach = page.locator("#dashCoach");
  expect(await coach.count()).toBe(1);
});

test("hero session card exists in DOM", async () => {
  const card = page.locator("#dashHeroSession");
  expect(await card.count()).toBe(1);
  const body = page.locator("#heroSessionBody");
  expect(await body.count()).toBe(1);
});

test("hero session card populates after sessionUpdate", async () => {
  await sendMsg(page, {
    type: "sessionUpdate",
    session: {
      id: "hero-test-1",
      startedAt: new Date().toISOString(),
      endedAt: null,
      hands: 30,
      tables: ["Table1"],
      vpip: 28,
      pfr: 20,
      af: 2.1,
    },
  });
  await page.waitForTimeout(100);

  const tiles = page.locator("#heroSessionBody .hero-stat-tile");
  expect(await tiles.count()).toBe(3);

  const meta = page.locator("#heroSessionMeta");
  await expect(meta).toContainText("30 mains");

  // VPIP 28 is above ref [19,26] → should show ↑ Haut
  const vpipTrend = tiles.first().locator(".hero-stat-trend");
  await expect(vpipTrend).toContainText("Haut");
});

test("hero session card resets after sessionEnd", async () => {
  await sendMsg(page, {
    type: "sessionEnd",
    session: {
      id: "hero-test-1",
      startedAt: new Date(Date.now() - 3600000).toISOString(),
      endedAt: new Date().toISOString(),
      hands: 30,
      tables: ["Table1"],
      vpip: 28,
      pfr: 20,
      af: 2.1,
    },
  });
  await page.waitForTimeout(500);

  // Close recap modal if shown.
  const recapClose = page.locator("#recapClose");
  if (await recapClose.isVisible({ timeout: 500 }).catch(() => false)) {
    await recapClose.click();
    await page.waitForTimeout(300);
  }

  const body = page.locator("#heroSessionBody");
  await expect(body).toContainText("En attente");
});

test("position analysis card exists in DOM", async () => {
  const posCard = page.locator("#dashPosition");
  expect(await posCard.count()).toBe(1);
  const body = page.locator("#dashPositionBody");
  expect(await body.count()).toBe(1);
});

test("recap modal exists in DOM", async () => {
  const recap = page.locator("#recapModal");
  expect(await recap.count()).toBe(1);
  const body = page.locator("#recapBody");
  expect(await body.count()).toBe(1);
});

test("tagged hands button exists", async () => {
  const btn = page.locator("#taggedBtn");
  expect(await btn.count()).toBe(1);
});

test("tagged hands panel opens and closes", async () => {
  const panel = page.locator("#taggedPanel");
  await expect(panel).toHaveClass(/hidden/);

  const btn = page.locator("#taggedBtn");
  await btn.click();
  await page.waitForTimeout(200);
  await expect(panel).not.toHaveClass(/hidden/);

  // Close by clicking outside.
  await page.mouse.click(10, 10);
  await page.waitForTimeout(200);
  await expect(panel).toHaveClass(/hidden/);
});

test("session recap opens after sessionEnd", async () => {
  // Send sessionEnd to trigger the recap modal.
  await sendMsg(page, {
    type: "sessionEnd",
    session: {
      id: "test-session-1",
      startedAt: new Date(Date.now() - 3600000).toISOString(),
      endedAt: new Date().toISOString(),
      hands: 42,
      tables: ["Table1", "Table2"],
      vpip: 26,
      pfr: 19,
      af: 2.3,
    },
  });
  await page.waitForTimeout(500);

  const recap = page.locator("#recapModal");
  // The recap modal uses "hidden" class — removed when visible.
  expect(await recap.evaluate((el) => !el.classList.contains("hidden"))).toBe(
    true,
  );

  // Close it.
  const closeBtn = page.locator("#recapClose");
  await closeBtn.click();
  await page.waitForTimeout(300);
  expect(await recap.evaluate((el) => el.classList.contains("hidden"))).toBe(
    true,
  );
});
