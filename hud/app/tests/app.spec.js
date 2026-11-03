// @ts-check
const { test, expect } = require('@playwright/test');
const { _electron: electron } = require('playwright');
const path = require('path');

/** @type {import('playwright').ElectronApplication} */
let app;
/** @type {import('playwright').Page} */
let page;

test.beforeAll(async () => {
  app = await electron.launch({
    args: [path.join(__dirname, '..')],
    env: { ...process.env, NODE_ENV: 'test' },
  });
  page = await app.firstWindow();
  await page.waitForLoadState('domcontentloaded');

  // Dismiss onboarding if it appears.
  const skipBtn = page.locator('#onboardingSkipBtn');
  if (await skipBtn.isVisible({ timeout: 2000 }).catch(() => false)) {
    await skipBtn.click();
  }
});

test.afterAll(async () => {
  if (app) await app.close();
});

test('window title is NutsIQ HUD', async () => {
  const title = await page.title();
  expect(title).toBe('NutsIQ HUD');
});

test('status bar renders', async () => {
  const statusDot = page.locator('#statusDot');
  await expect(statusDot).toBeVisible();
  const statusText = page.locator('#statusText');
  await expect(statusText).toBeVisible();
});

test('settings panel opens and closes', async () => {
  const settingsPanel = page.locator('#settingsPanel');
  // Panel uses .open class + opacity/pointer-events, not display.
  expect(await settingsPanel.evaluate((el) => el.classList.contains('open'))).toBe(false);

  // Open settings.
  await page.click('#settingsBtn');
  await page.waitForTimeout(400); // transition
  expect(await settingsPanel.evaluate((el) => el.classList.contains('open'))).toBe(true);

  // Close settings.
  await page.click('#settingsClose');
  await page.waitForTimeout(400);
  expect(await settingsPanel.evaluate((el) => el.classList.contains('open'))).toBe(false);
});

test('settings tabs switch pages', async () => {
  // Open settings.
  await page.click('#settingsBtn');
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
  await page.click('#settingsClose');
  await page.waitForTimeout(400);
});

test('empty state shows when no tables', async () => {
  const emptyState = page.locator('#emptyState');
  await expect(emptyState).toBeVisible();
  const emptyTitle = page.locator('.empty-title');
  await expect(emptyTitle).toContainText('En attente de mains');
});

test('overlay button is present', async () => {
  const overlayBtn = page.locator('#overlayBtn');
  await expect(overlayBtn).toBeVisible();
  await expect(overlayBtn).toContainText('Overlay');
});

test('notification button is present and toggles panel', async () => {
  const notifBtn = page.locator('#notifBtn');
  await expect(notifBtn).toBeVisible();

  const notifPanel = page.locator('#notifPanel');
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

test('onboarding modal exists in DOM', async () => {
  const onboardingModal = page.locator('#onboardingModal');
  const count = await onboardingModal.count();
  expect(count).toBe(1);
});
