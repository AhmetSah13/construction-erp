import { expect, test } from '@playwright/test';

// Runs against the frontend only. Signing in needs the API and a migrated database, so the
// full authenticated journey is added with the first vertical slice
// (docs/workflows/first-vertical-slice.md).
test('an anonymous visitor is shown the sign-in form', async ({ page }) => {
  await page.goto('/');

  await expect(page.getByRole('heading', { level: 1, name: 'Construction ERP' })).toBeVisible();
  await expect(page.getByLabel('Email')).toBeVisible();
  await expect(page.getByLabel('Password')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible();
});

test('the sign-in form validates before calling the API', async ({ page }) => {
  await page.goto('/');

  await page.getByRole('button', { name: 'Sign in' }).click();

  await expect(page.getByText('Email is required.')).toBeVisible();
  await expect(page.getByText('Password is required.')).toBeVisible();
});
