// @ts-check
const { test, expect } = require("@playwright/test");
const { _electron: electron } = require("playwright");
const path = require("path");

/**
 * Real scenario: 5 simultaneous tables with similar names ("MYSTERY", "SPACE KO").
 * Each overlay must only accept data from its own table.
 *
 * Window title format: "[#EVENT - SERIES - ] TOURNAMENT #TABLE - STAKE - GAME"
 * HH table name format: "TOURNAMENT(ID)#TABLE"
 */
const TABLES = [
  {
    windowTitle: "CRYSTAL MYSTERY #0015 - 5 € - No Limit Holdem",
    hhName: "CRYSTAL MYSTERY(1161415330)#0015",
    players: [
      mkPlayer("Silent River", 1),
      mkPlayer("PolenSeuro", 2),
      mkPlayer("Labouletta", 3),
    ],
  },
  {
    windowTitle:
      "#161 - W POKUS - ALCHEMIST - MYSTERY #0125 - 5 € - No Limit Holdem",
    hhName: "ALCHEMIST - MYSTERY(1161415331)#0125",
    players: [
      mkPlayer("Silent River", 1),
      mkPlayer("brahimik2", 2),
      mkPlayer("Knifespicu5", 3),
    ],
  },
  {
    windowTitle:
      "#163 - W POKUS - ABRACADABRA - SPACE KO #0135 - 10 € - No Limit Holdem",
    hhName: "ABRACADABRA - SPACE KO(1161415332)#0135",
    players: [
      mkPlayer("Silent River", 1),
      mkPlayer("spiritfox87", 2),
      mkPlayer("kikicoushi", 3),
    ],
  },
  {
    windowTitle:
      "#166 - W POKUS - MANA - MYSTERY #0147 - 10 € - No Limit Holdem",
    hhName: "MANA - MYSTERY(1161415333)#0147",
    players: [
      mkPlayer("Silent River", 1),
      mkPlayer("flashbong84", 2),
      mkPlayer("OudiLon", 3),
    ],
  },
  {
    windowTitle:
      "#165 - W POKUS - TALISMAN - SPACE KO #0176 - 5 € - No Limit Holdem",
    hhName: "TALISMAN - SPACE KO(1161415334)#0176",
    players: [
      mkPlayer("Silent River", 1),
      mkPlayer("Letsgofish", 2),
      mkPlayer("IDS66", 3),
    ],
  },
];

/** @returns {any} */
function mkPlayer(name, seat) {
  return {
    playerName: name,
    hands: 50 + seat * 10,
    vpip: 20 + seat,
    pfr: 15 + seat,
    threeBet: 8 + seat,
    af: 0.4,
    rfi: null,
    steal: null,
    foldToThreeBet: null,
    cbetFlop: null,
    foldToCbetFlop: null,
    wtsd: null,
    wsd: null,
    squeeze: null,
    cbetTurn: null,
    foldToCbetTurn: null,
    checkRaiseFlop: null,
    donkBetFlop: null,
    probeBetTurn: null,
    seatNumber: seat,
    byPosition: null,
  };
}

/** @type {import('playwright').ElectronApplication} */
let app;

test.beforeAll(async () => {
  app = await electron.launch({
    args: [path.join(__dirname, "..")],
    env: { ...process.env, NODE_ENV: "test" },
  });
  // Wait for main window to be ready.
  const mainPage = await app.firstWindow();
  await mainPage.waitForLoadState("domcontentloaded");
  // Dismiss onboarding if present.
  const skipBtn = mainPage.locator("#onboardingSkipBtn");
  if (await skipBtn.isVisible({ timeout: 2000 }).catch(() => false)) {
    await skipBtn.click();
  }
});

test.afterAll(async () => {
  if (app) await app.close();
});

// ──────────────────────────────────────────────────────
// Test: matchesThisOverlay — pure matching logic
// ──────────────────────────────────────────────────────

for (const table of TABLES) {
  test(`matchesThisOverlay: "${shorten(table.windowTitle)}" matches only its own HH name`, async () => {
    const page = await openOverlay(table.windowTitle);

    // Should match its own HH name.
    const matchesSelf = await page.evaluate(
      (hhName) => {
        // @ts-ignore — global function from overlay.js
        return matchesThisOverlay(hhName);
      },
      table.hhName,
    );
    expect(matchesSelf).toBe(true);

    // Should NOT match any other table's HH name.
    for (const other of TABLES) {
      if (other.hhName === table.hhName) continue;
      const matchesOther = await page.evaluate(
        (hhName) => {
          // @ts-ignore
          return matchesThisOverlay(hhName);
        },
        other.hhName,
      );
      expect(
        matchesOther,
        `"${shorten(table.windowTitle)}" should NOT match "${other.hhName}"`,
      ).toBe(false);
    }

    await page.close();
  });
}

// ──────────────────────────────────────────────────────
// Test: init message — only matching table's data kept
// ──────────────────────────────────────────────────────

for (const table of TABLES) {
  test(`init routing: "${shorten(table.windowTitle)}" keeps only its table`, async () => {
    const page = await openOverlay(table.windowTitle);

    const initMsg = {
      type: "init",
      hero: "Silent River",
      tables: TABLES.map((t) => ({ table: t.hhName, players: t.players })),
      session: null,
    };

    const result = await page.evaluate((msg) => {
      // @ts-ignore
      handleMessage(msg);
      // @ts-ignore — tables is the Map<string, PlayerStats[]> in overlay.js
      return {
        tableCount: tables.size,
        tableNames: [...tables.keys()],
        // @ts-ignore
        activeTable,
      };
    }, initMsg);

    expect(result.tableCount).toBe(1);
    expect(result.tableNames).toEqual([table.hhName]);
    expect(result.activeTable).toBe(table.hhName);

    await page.close();
  });
}

// ──────────────────────────────────────────────────────
// Test: tableUpdate routing — only matching updates accepted
// ──────────────────────────────────────────────────────

test("tableUpdate: each overlay only processes its own table", async () => {
  // Pick one overlay (ALCHEMIST - MYSTERY — a name that's a substring risk).
  const target = TABLES[1]; // ALCHEMIST - MYSTERY
  const page = await openOverlay(target.windowTitle);

  // Init with all tables.
  await page.evaluate((msg) => {
    // @ts-ignore
    handleMessage(msg);
  }, {
    type: "init",
    hero: "Silent River",
    tables: TABLES.map((t) => ({ table: t.hhName, players: t.players })),
    session: null,
  });

  // Send tableUpdate for a DIFFERENT table (MANA - MYSTERY — shares "MYSTERY").
  const otherTable = TABLES[3]; // MANA - MYSTERY
  const updatedPlayer = mkPlayer("NEW_PLAYER", 4);
  await page.evaluate(
    ({ tableName, players }) => {
      // @ts-ignore
      handleMessage({ type: "tableUpdate", table: tableName, players });
    },
    { tableName: otherTable.hhName, players: [...otherTable.players, updatedPlayer] },
  );

  // The overlay should NOT have the new player.
  const hasNewPlayer = await page.evaluate(() => {
    // @ts-ignore
    for (const [, players] of tables) {
      if (players.some((/** @type {any} */ p) => p.playerName === "NEW_PLAYER"))
        return true;
    }
    return false;
  });
  expect(hasNewPlayer).toBe(false);

  // Send tableUpdate for THIS overlay's table.
  const ownUpdated = mkPlayer("OWN_NEW_PLAYER", 5);
  await page.evaluate(
    ({ tableName, players }) => {
      // @ts-ignore
      handleMessage({ type: "tableUpdate", table: tableName, players });
    },
    { tableName: target.hhName, players: [...target.players, ownUpdated] },
  );

  const hasOwnPlayer = await page.evaluate(() => {
    // @ts-ignore
    for (const [, players] of tables) {
      if (players.some((/** @type {any} */ p) => p.playerName === "OWN_NEW_PLAYER"))
        return true;
    }
    return false;
  });
  expect(hasOwnPlayer).toBe(true);

  await page.close();
});

// ──────────────────────────────────────────────────────
// Test: stat boxes rendered only for the matching table
// ──────────────────────────────────────────────────────

test("render: overlay shows stat boxes only for matching table players", async () => {
  const target = TABLES[0]; // CRYSTAL MYSTERY
  const page = await openOverlay(target.windowTitle);

  await page.evaluate((msg) => {
    // @ts-ignore
    handleMessage(msg);
  }, {
    type: "init",
    hero: "Silent River",
    tables: TABLES.map((t) => ({ table: t.hhName, players: t.players })),
    session: null,
  });

  // Wait for render.
  await page.waitForTimeout(200);

  // Get player names from rendered stat boxes.
  const renderedNames = await page.evaluate(() => {
    const boxes = document.querySelectorAll(".sb-name");
    return [...boxes].map((el) => el.textContent?.trim());
  });

  // Should contain ONLY players from CRYSTAL MYSTERY table.
  const expectedNames = target.players.map((p) => p.playerName);
  expect(renderedNames.sort()).toEqual(expectedNames.sort());

  // Should NOT contain players unique to other tables.
  const otherOnlyPlayers = ["brahimik2", "flashbong84", "Letsgofish", "IDS66"];
  for (const name of otherOnlyPlayers) {
    expect(renderedNames).not.toContain(name);
  }

  await page.close();
});

// ──────────────────────────────────────────────────────
// Helpers
// ──────────────────────────────────────────────────────

/**
 * Open an overlay window with the given window title.
 * @param {string} windowTitle
 * @returns {Promise<import('playwright').Page>}
 */
async function openOverlay(windowTitle) {
  const preloadPath = path.join(__dirname, "..", "preload.js");
  const overlayPath = path.join(__dirname, "..", "renderer", "overlay.html");

  await app.evaluate(
    async ({ BrowserWindow }, { title, preload, overlay }) => {
      const win = new BrowserWindow({
        width: 800,
        height: 600,
        show: false,
        webPreferences: {
          nodeIntegration: false,
          contextIsolation: true,
          preload,
        },
      });
      await win.loadFile(overlay, {
        query: { windowTitle: title, tableIndex: "0" },
      });
    },
    { title: windowTitle, preload: preloadPath, overlay: overlayPath },
  );

  // Wait for the new window to register in Playwright.
  await new Promise((r) => setTimeout(r, 1500));
  const allPages = app.windows();
  const encoded = encodeURIComponent(windowTitle);
  const page = allPages.find(
    (p) => p.url().includes("overlay.html") && p.url().includes(encoded),
  );
  if (!page) {
    throw new Error(
      `Overlay page not found for "${windowTitle}". Pages: ${allPages.map((p) => p.url()).join(", ")}`,
    );
  }
  await page.waitForLoadState("domcontentloaded");
  // Give overlay.js time to initialize (loadConfig + connect attempt).
  await page.waitForTimeout(500);
  return page;
}

/** Shorten a window title for test names. */
function shorten(title) {
  return title.length > 40 ? title.substring(0, 37) + "…" : title;
}
