import { expect, test, type Page } from '@playwright/test';

import { clickNavLink } from './menu';

/**
 * Browser-history behaviour for the redesigned shell (UX-01).
 *
 * A single-page application only feels like a website if Back and Forward mean
 * what they mean everywhere else. This walks the path a reader actually takes —
 * list → detail → back → forward — and checks a deep link survives a refresh,
 * which is the other half of the same promise.
 *
 * Read-only: it creates nothing and posts nothing, so it is safe to run against
 * any populated environment.
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

test.describe('shell navigation', () => {
  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('carries the reader between list and detail with Back, Forward and refresh', async ({
    page,
  }) => {
    test.setTimeout(120_000);

    await signIn(page, email!, password!);

    const main = page.getByRole('main');

    await clickNavLink(page, 'Projeler');
    await expect(main.getByRole('heading', { level: 2, name: 'Projeler' })).toBeVisible();
    await expect(page).toHaveURL(/\/projects$/u);

    const firstProject = main.getByRole('table').getByRole('link').first();

    test.skip((await firstProject.count()) === 0, 'No project exists in this environment to open.');

    const projectCode = (await firstProject.innerText()).trim();

    await firstProject.click();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(projectCode) }),
    ).toBeVisible({ timeout: 15_000 });

    const detailUrl = page.url();
    expect(detailUrl).toMatch(/\/projects\/[0-9a-f-]+$/u);

    // Back returns to the list rather than skipping past it, which is what a
    // navigation that replaced its history entry would do.
    await page.goBack();
    await expect(main.getByRole('heading', { level: 2, name: 'Projeler' })).toBeVisible();
    await expect(page).toHaveURL(/\/projects$/u);

    await page.goForward();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(projectCode) }),
    ).toBeVisible({ timeout: 15_000 });

    // A detail page is a real address: pasting it, or reloading it, works.
    await page.reload();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(projectCode) }),
    ).toBeVisible({ timeout: 15_000 });

    // The plain-language way back, for readers who never use the browser's.
    await page.getByRole('link', { name: 'Projelere dön' }).click();
    await expect(main.getByRole('heading', { level: 2, name: 'Projeler' })).toBeVisible();
    await expect(page).toHaveURL(/\/projects$/u);
  });

  /**
   * One list per module, opened the way a reader opens it, then the create page
   * it leads to. Read-only: opening a form writes nothing.
   */
  const CREATE_PAGES = [
    {
      module: 'Projeler',
      menu: 'Projeler',
      list: '/projects',
      create: 'Yeni Proje',
      back: 'Projelere dön',
    },
    {
      module: 'Cariler',
      menu: 'Cariler',
      list: '/parties',
      create: 'Yeni Cari',
      back: 'Carilere dön',
    },
    {
      module: 'Satın Alma',
      menu: 'Mal Girişleri',
      list: '/inventory/goods-receipts',
      create: 'Yeni Mal Girişi',
      back: 'Mal Girişlerine dön',
    },
    {
      module: 'Stok & Depo',
      menu: 'Depolar',
      list: '/inventory/warehouses',
      create: 'Yeni Depo',
      back: 'Depolara dön',
    },
    {
      module: 'Stok & Depo (Kurulum)',
      menu: 'Açılış Stoku',
      list: '/inventory/opening-stock',
      create: 'Yeni Belge',
      back: 'Açılış Stoklarına dön',
    },
    {
      module: 'Finans',
      menu: 'Giderler',
      list: '/expenses',
      create: 'Yeni Gider',
      back: 'Giderlere dön',
    },
    {
      module: 'Satış',
      menu: 'Malzeme Satışları',
      list: '/inventory/material-sales',
      create: 'Yeni Malzeme Satışı',
      back: 'Malzeme Satışlarına dön',
    },
  ] as const;

  test("gives every module's create page a back link that returns to its list", async ({
    page,
  }) => {
    test.setTimeout(180_000);

    await signIn(page, email!, password!);

    const main = page.getByRole('main');

    for (const family of CREATE_PAGES) {
      await clickNavLink(page, family.menu);
      await expect(page, family.module).toHaveURL(new RegExp(`${family.list}(\\?|$)`, 'u'));

      // Exactly one way to start a new record from the list: the header's. An
      // empty state that repeated it would make this ambiguous.
      const start = main.getByRole('link', { name: family.create, exact: true });
      await expect(start, family.module).toHaveCount(1);
      await start.click();

      await expect(page, family.module).toHaveURL(new RegExp(`${family.list}/new$`, 'u'));

      // The escape lives in the sticky chrome above <main>, not inside the page
      // body — that is the contract that keeps early error returns safe too.
      const back = page.getByRole('link', { name: family.back, exact: true });
      await expect(back, family.module).toBeVisible();
      await expect(back, family.module).toHaveAttribute('href', family.list);
      await back.click();

      await expect(page, family.module).toHaveURL(new RegExp(`${family.list}(\\?|$)`, 'u'));
    }
  });

  test('opens the module the reader deep-links into', async ({ page }) => {
    await signIn(page, email!, password!);

    await page.goto('/payments');

    const menu = page.getByRole('navigation', { name: 'Ana menü' });

    // Landing straight on a screen must not leave it hidden behind a closed row.
    await expect(
      menu.getByRole('button', { name: 'Satın Alma alt menüsü', exact: true }),
    ).toHaveAttribute('aria-expanded', 'true');
    await expect(menu.getByRole('link', { name: 'Tedarikçi Ödemeleri' })).toHaveAttribute(
      'aria-current',
      'page',
    );

    // The module's own name is the way into its workspace, and the chevron
    // beside it is a separate control that never changes the page (UX-02).
    const module = menu.getByRole('link', { name: 'Satın Alma', exact: true });
    await expect(module).toHaveAttribute('href', '/purchasing');
    await module.click();
    await expect(page).toHaveURL(/\/purchasing$/u);
    await expect(
      page.getByRole('main').getByRole('heading', { level: 2, name: 'Satın Alma' }),
    ).toBeVisible();

    const chevron = menu.getByRole('button', { name: 'Satın Alma alt menüsü', exact: true });
    await chevron.click();
    await expect(chevron).toHaveAttribute('aria-expanded', 'false');
    await expect(page).toHaveURL(/\/purchasing$/u);
    await expect(menu.getByRole('link', { name: 'Mal Girişleri' })).toBeHidden();
  });

  /**
   * Stok & Depo is the module whose workspace address is also the prefix of its
   * screens (`/inventory` and `/inventory/products`). A route matcher that got
   * that wrong would look correct in isolation and mark the module as the
   * current page from every screen inside it, so it is checked here against the
   * real router rather than only in a unit test (UX-03A).
   *
   * Read-only: it opens the workspace and reads what is already in the warehouse.
   */
  test('keeps the stock workspace apart from the screens under its address', async ({ page }) => {
    await signIn(page, email!, password!);

    await page.goto('/inventory/products');

    const menu = page.getByRole('navigation', { name: 'Ana menü' });
    const module = menu.getByRole('link', { name: 'Stok & Depo', exact: true });

    await expect(module).toHaveAttribute('href', '/inventory');
    await expect(module).not.toHaveAttribute('aria-current', 'page');
    await expect(menu.getByRole('link', { name: 'Ürünler', exact: true })).toHaveAttribute(
      'aria-current',
      'page',
    );

    await module.click();

    await expect(page).toHaveURL(/\/inventory$/u);
    await expect(module).toHaveAttribute('aria-current', 'page');

    // The workspace opens on what is in the warehouse, not on a definitions table.
    const main = page.getByRole('main');
    await expect(main.getByRole('heading', { level: 2, name: 'Stok & Depo' })).toBeVisible();
    await expect(main.getByRole('link', { name: /Projeye Malzeme Çıkışı/u })).toHaveAttribute(
      'href',
      '/inventory/project-material-issues/new',
    );
    await expect(main.getByRole('heading', { name: 'Depodaki mevcut stok' })).toBeVisible();

    // A top-level destination has nowhere to go back to.
    await expect(page.getByRole('link', { name: /dön$/u })).toHaveCount(0);
  });
});

async function signIn(page: Page, administratorEmail: string, administratorPassword: string) {
  await page.goto('/');

  await page.getByLabel('E-posta').fill(administratorEmail);
  await page.getByLabel('Parola').fill(administratorPassword);
  await page.getByRole('button', { name: 'Oturum aç' }).click();

  await expect(page.getByRole('navigation', { name: 'Ana menü' })).toBeVisible({
    timeout: 15_000,
  });
}
