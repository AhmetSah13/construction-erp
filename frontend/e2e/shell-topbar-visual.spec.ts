/**
 * Read-only visual audit of the shell topbar after the ShellBackNav restyle.
 * Asserts one-row chrome: either title or back, never both stacked.
 */
import { expect, test, type Page } from '@playwright/test';

const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const DEEP = [
  { path: '/parties/new', back: 'Carilere dön', pageTitle: 'Yeni Cari' },
  { path: '/inventory/warehouses/new', back: 'Depolara dön', pageTitle: 'Yeni Depo' },
  { path: '/inventory/opening-stock/new', back: 'Açılış Stoklarına dön', pageTitle: 'Yeni Açılış Stoku' },
  { path: '/inventory/goods-receipts/new', back: 'Mal Girişlerine dön', pageTitle: 'Yeni Mal Girişi' },
] as const;

const LISTS = [
  { path: '/parties', title: 'Cariler' },
  { path: '/projects', title: 'Projeler' },
  { path: '/inventory/goods-receipts', title: 'Mal Girişleri' },
  { path: '/inventory/warehouses', title: 'Depolar' },
] as const;

test.describe('shell topbar visual hierarchy', () => {
  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD (or BOOTSTRAP_* via playwright.config).',
  );

  test('keeps one compact topbar row on lists and deep pages', async ({ page }) => {
    test.setTimeout(120_000);
    await signIn(page, email!, password!);

    for (const list of LISTS) {
      await page.goto(list.path);
      await expect(page.getByRole('heading', { level: 1, name: list.title })).toBeVisible();
      await expect(page.getByRole('link', { name: /dön$/u })).toHaveCount(0);
      await assertSingleRowTopbar(page);
    }

    for (const deep of DEEP) {
      await page.goto(deep.path);
      const back = page.locator('header.sticky').getByRole('link', { name: deep.back, exact: true });
      await expect(back).toBeVisible();
      await expect(page.locator('header.sticky h1')).toHaveCount(0);
      await expect(page.getByRole('main').getByRole('heading', { level: 2, name: deep.pageTitle })).toBeVisible();

      const backBox = await back.boundingBox();
      const headerBox = await page.locator('header.sticky').first().boundingBox();
      expect(backBox, deep.path).not.toBeNull();
      expect(headerBox, deep.path).not.toBeNull();

      // Not a full-width banner: occupy only the text width.
      expect(backBox!.width, deep.path).toBeLessThan(headerBox!.width * 0.55);
      expect(headerBox!.height, deep.path).toBeLessThanOrEqual(64);
      expect(backBox!.height, deep.path).toBeGreaterThanOrEqual(32);

      const className = (await back.getAttribute('class')) ?? '';
      expect(className, deep.path).toContain('inline-flex');
      expect(className, deep.path).toContain('bg-transparent');
      expect(className, deep.path).toContain('font-medium');
      expect(className, deep.path).not.toContain('font-semibold');
      // Content-sized control — not a stretched banner (`max-w-full` is fine for truncate).
      expect(/(?:^|\s)w-full(?:\s|$)/u.test(className), deep.path).toBe(false);

      await assertSingleRowTopbar(page);
    }

    // Error state: chrome back, no chrome title, no duplicate body back.
    const fake = '00000000-0000-4000-8000-000000000099';
    await page.goto(`/parties/${fake}`);
    await expect(page.locator('header.sticky').getByRole('link', { name: 'Carilere dön' })).toBeVisible();
    await expect(page.locator('header.sticky h1')).toHaveCount(0);
    await expect(page.getByRole('main').getByRole('link', { name: /dön$/u })).toHaveCount(0);
    await assertSingleRowTopbar(page);

    // Project detail from demo list.
    await page.goto('/projects');
    const first = page.locator('main a[href^="/projects/"]').filter({ hasNotText: 'Yeni' }).first();
    if ((await first.count()) > 0) {
      await first.click();
      await expect(page.locator('header.sticky').getByRole('link', { name: 'Projelere dön' })).toBeVisible();
      await expect(page.locator('header.sticky h1')).toHaveCount(0);
      await assertSingleRowTopbar(page);
    }
  });
});

async function assertSingleRowTopbar(page: Page): Promise<void> {
  const header = page.locator('header.sticky').first();
  const box = await header.boundingBox();
  expect(box).not.toBeNull();
  // h-header is 3.5rem / 56px — allow a small buffer, never a second text row.
  expect(box!.height).toBeLessThanOrEqual(60);
}

async function signIn(page: Page, administratorEmail: string, administratorPassword: string) {
  await page.goto('/');
  await page.getByLabel('E-posta').fill(administratorEmail);
  await page.getByLabel('Parola').fill(administratorPassword);
  await page.getByRole('button', { name: 'Oturum aç' }).click();
  await expect(page.getByRole('navigation', { name: 'Ana menü' })).toBeVisible({
    timeout: 20_000,
  });
}
