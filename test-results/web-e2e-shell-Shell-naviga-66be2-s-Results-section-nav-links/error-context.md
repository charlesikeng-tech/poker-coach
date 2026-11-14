# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: web/e2e/shell.spec.ts >> Shell navigation >> shows Results section nav links
- Location: web/e2e/shell.spec.ts:19:7

# Error details

```
Error: page.goto: Protocol error (Page.navigate): Cannot navigate to invalid URL
Call log:
  - navigating to "/dashboard", waiting until "load"

```

# Test source

```ts
  1  | import { test, expect } from '@playwright/test';
  2  | import { mockAuthenticated, stubApiCalls } from './fixtures';
  3  | 
  4  | test.describe('Shell navigation', () => {
  5  |   test.beforeEach(async ({ page }) => {
  6  |     await stubApiCalls(page);
  7  |     await mockAuthenticated(page);
> 8  |     await page.goto('/dashboard');
     |                ^ Error: page.goto: Protocol error (Page.navigate): Cannot navigate to invalid URL
  9  |   });
  10 | 
  11 |   test('shows NutsIQ brand name', async ({ page }) => {
  12 |     await expect(page.getByText('NutsIQ').first()).toBeVisible();
  13 |   });
  14 | 
  15 |   test('shows Dashboard nav link', async ({ page }) => {
  16 |     await expect(page.getByRole('link', { name: 'Dashboard' })).toBeVisible();
  17 |   });
  18 | 
  19 |   test('shows Results section nav links', async ({ page }) => {
  20 |     await expect(page.getByRole('link', { name: 'Tournaments' })).toBeVisible();
  21 |     await expect(page.getByRole('link', { name: 'Performance' })).toBeVisible();
  22 |     await expect(page.getByRole('link', { name: 'Bankroll' })).toBeVisible();
  23 |     await expect(page.getByRole('link', { name: 'Cash Sessions' })).toBeVisible();
  24 |   });
  25 | 
  26 |   test('shows Analysis section nav links', async ({ page }) => {
  27 |     await expect(page.getByRole('link', { name: 'Statistics' })).toBeVisible();
  28 |     await expect(page.getByRole('link', { name: 'Leaks' })).toBeVisible();
  29 |     await expect(page.getByRole('link', { name: 'Ranges' })).toBeVisible();
  30 |   });
  31 | 
  32 |   test('shows Improve section nav links', async ({ page }) => {
  33 |     await expect(page.getByRole('link', { name: 'Weekly plan' })).toBeVisible();
  34 |     await expect(page.getByRole('link', { name: 'Training' })).toBeVisible();
  35 |   });
  36 | 
  37 |   test('shows footer nav links', async ({ page }) => {
  38 |     await expect(page.getByRole('link', { name: 'Import' })).toBeVisible();
  39 |     await expect(page.getByRole('link', { name: 'Subscription' })).toBeVisible();
  40 |   });
  41 | 
  42 |   test('navigates to tournaments page', async ({ page }) => {
  43 |     await page.getByRole('link', { name: 'Tournaments' }).click();
  44 |     await expect(page).toHaveURL(/\/tournaments/);
  45 |   });
  46 | 
  47 |   test('navigates to bankroll page', async ({ page }) => {
  48 |     await page.getByRole('link', { name: 'Bankroll' }).click();
  49 |     await expect(page).toHaveURL(/\/bankroll/);
  50 |   });
  51 | 
  52 |   test('navigates to statistics page', async ({ page }) => {
  53 |     await page.getByRole('link', { name: 'Statistics' }).click();
  54 |     await expect(page).toHaveURL(/\/statistics/);
  55 |   });
  56 | 
  57 |   test('navigates to progress page', async ({ page }) => {
  58 |     await page.getByRole('link', { name: 'Weekly plan' }).click();
  59 |     await expect(page).toHaveURL(/\/progress/);
  60 |   });
  61 | 
  62 |   test('navigates to import page', async ({ page }) => {
  63 |     await page.getByRole('link', { name: 'Import' }).click();
  64 |     await expect(page).toHaveURL(/\/import/);
  65 |   });
  66 | });
  67 | 
```