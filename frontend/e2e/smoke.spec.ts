import { expect, test } from '@playwright/test';

// Bootstrap scope: this exercises the frontend shell only. The full-stack scenario in
// docs/workflows/first-vertical-slice.md arrives with the first business module.
test('application shell loads', async ({ page }) => {
  await page.goto('/');

  await expect(page.getByRole('heading', { level: 1, name: 'Construction ERP' })).toBeVisible();
});
