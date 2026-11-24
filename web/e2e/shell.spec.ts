import { test, expect } from '@playwright/test';
import { mockAuthenticated, stubApiCalls } from './fixtures';

test.describe('Shell navigation', () => {
  test.beforeEach(async ({ page }) => {
    await stubApiCalls(page);
    await mockAuthenticated(page);
    await page.goto('/dashboard');
  });

  // Scope assertions to the sidebar <nav> to avoid collisions with the onboarding checklist.
  const sidebarNav = (page: import('@playwright/test').Page) =>
    page.getByRole('navigation', { name: 'Main navigation' });

  test('shows NutsIQ brand name', async ({ page }) => {
    await expect(page.getByText('NutsIQ').first()).toBeVisible();
  });

  test('shows Dashboard nav link', async ({ page }) => {
    await expect(sidebarNav(page).getByRole('link', { name: 'Dashboard' })).toBeVisible();
  });

  test('shows Results section nav links', async ({ page }) => {
    const nav = sidebarNav(page);
    // Default game type is "tournament" — Cash Sessions is only visible in cashGame mode.
    await expect(nav.getByRole('link', { name: 'Tournaments' })).toBeVisible();
    await expect(nav.getByRole('link', { name: 'Performance' })).toBeVisible();
    await expect(nav.getByRole('link', { name: 'Bankroll' })).toBeVisible();
  });

  test('shows Analysis section nav links', async ({ page }) => {
    const nav = sidebarNav(page);
    await expect(nav.getByRole('link', { name: 'Statistics' })).toBeVisible();
    await expect(nav.getByRole('link', { name: 'Leaks' })).toBeVisible();
    await expect(nav.getByRole('link', { name: 'Ranges' })).toBeVisible();
  });

  test('shows Improve section nav links', async ({ page }) => {
    const nav = sidebarNav(page);
    await expect(nav.getByRole('link', { name: 'Weekly plan' })).toBeVisible();
    await expect(nav.getByRole('link', { name: 'Training', exact: true })).toBeVisible();
  });

  test('shows footer nav links', async ({ page }) => {
    await expect(
      page.locator('.sidebar').getByRole('link', { name: 'Import', exact: true }),
    ).toBeVisible();
    await expect(
      page.locator('.sidebar').getByRole('link', { name: 'Subscription' }),
    ).toBeVisible();
  });

  test('navigates to tournaments page', async ({ page }) => {
    await sidebarNav(page).getByRole('link', { name: 'Tournaments' }).click();
    await expect(page).toHaveURL(/\/tournaments/);
  });

  test('navigates to bankroll page', async ({ page }) => {
    await sidebarNav(page).getByRole('link', { name: 'Bankroll' }).click();
    await expect(page).toHaveURL(/\/bankroll/);
  });

  test('navigates to statistics page', async ({ page }) => {
    await sidebarNav(page).getByRole('link', { name: 'Statistics' }).click();
    await expect(page).toHaveURL(/\/statistics/);
  });

  test('navigates to progress page', async ({ page }) => {
    await sidebarNav(page).getByRole('link', { name: 'Weekly plan' }).click();
    await expect(page).toHaveURL(/\/progress/);
  });

  test('navigates to import page', async ({ page }) => {
    await page.locator('.sidebar').getByRole('link', { name: 'Import', exact: true }).click();
    await expect(page).toHaveURL(/\/import/);
  });
});
