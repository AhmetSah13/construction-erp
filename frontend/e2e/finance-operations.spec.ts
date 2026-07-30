import { expect, test, type Page } from '@playwright/test';

/**
 * Finance vertical slice against the real API and PostgreSQL.
 *
 * Prerequisites match e2e/projects-and-parties.spec.ts: stack up, and
 * E2E_ADMIN_EMAIL / E2E_ADMIN_PASSWORD set. On Windows App Control hosts, set
 * PLAYWRIGHT_CHANNEL=msedge.
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();
const supplierName = `E2E Supplier ${suffix}`;
const projectCode = `FIN-${suffix}`.slice(0, 12);
const projectName = `E2E Finance ${suffix}`;
const accountCode = `BNK-${suffix}`.slice(0, 12);
const accountName = `E2E Bank ${suffix}`;

test.describe('finance operations', () => {
  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('administrator posts an expense, settles partially, then reverses', async ({ page }) => {
    await signIn(page, email!, password!);
    const main = page.getByRole('main');

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Cariler' })
      .click();
    await page.getByRole('link', { name: 'Yeni Cari' }).click();
    await page.getByLabel(/Cari Adı \/ Unvanı/).fill(supplierName);
    await page.getByLabel('Cari Türü').selectOption('Organization');
    await page.getByRole('checkbox', { name: 'Tedarikçi' }).check();
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(main.getByRole('heading', { level: 2, name: supplierName })).toBeVisible();
    await expect(main.getByText('Cari Detayı')).toBeVisible();
    await expect(main.getByRole('heading', { name: 'Cari Ekstresi' })).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Projeler' })
      .click();
    await page.getByRole('link', { name: 'Yeni Proje' }).click();
    await page.getByLabel(/Proje Kodu/).fill(projectCode);
    await page.getByLabel(/Proje Adı/).fill(projectName);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(projectCode) }),
    ).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Finansal Hesaplar' })
      .click();
    await page.getByRole('link', { name: 'New account' }).click();
    await page.getByLabel('Code').fill(accountCode);
    await page.getByLabel('Name').fill(accountName);
    await page.getByLabel('Type').selectOption('Bank');
    await page.getByRole('button', { name: 'Save account' }).click();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(accountCode) }),
    ).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Giderler' })
      .click();
    await page.getByRole('link', { name: 'New expense' }).click();
    await page.getByLabel('Supplier').selectOption({ label: supplierName });
    await page.getByLabel('Project').selectOption({ label: `${projectCode} · ${projectName}` });
    await page.getByLabel('Expense date').fill('2026-07-30');
    await page.getByLabel('Amount (TRY)').fill('100000');
    await page.getByLabel('Description').fill(`E2E cement ${suffix}`);
    await page.getByRole('button', { name: 'Save expense' }).click();

    await expect(page.getByRole('button', { name: 'Post' })).toBeVisible({ timeout: 15_000 });
    await page.getByRole('button', { name: 'Post' }).click();
    await page.getByRole('button', { name: 'Yes, post' }).click();
    await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    await page.getByRole('link', { name: 'Record payment' }).click();
    await expect(page.getByLabel('Posted expense')).not.toHaveValue('');
    await page
      .getByLabel('Financial account')
      .selectOption({ label: `${accountCode} · ${accountName} (Bank)` });
    await page.getByLabel('Payment date').fill('2026-07-30');
    await page.getByLabel('Amount (TRY)').fill('40000');
    await page.getByLabel('Description').fill(`E2E partial ${suffix}`);
    await page.getByRole('button', { name: 'Save payment' }).click();

    await expect(page.getByRole('button', { name: 'Post' })).toBeVisible({ timeout: 15_000 });
    await page.getByRole('button', { name: 'Post' }).click();
    await page.getByRole('button', { name: 'Yes, post' }).click();
    await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    const expenseLink = page.getByRole('link', { name: /EXP-/ }).first();
    await expenseLink.click();
    await expect(page.getByRole('heading', { name: 'Settlement' })).toBeVisible();
    await expect(page.locator('.settlement-panel').getByText('₺60.000,00')).toBeVisible();

    await page.getByRole('link', { name: /PAY-/ }).click();
    await page.getByRole('button', { name: 'Reverse' }).click();
    await page.getByRole('button', { name: 'Yes, reverse' }).click();
    await expect(page.getByText('Ters Çevrildi', { exact: true }).first()).toBeVisible();

    await page.getByRole('link', { name: /EXP-/ }).click();
    await expect(page.locator('.settlement-panel').getByText('₺100.000,00').nth(1)).toBeVisible();
    await expect(page.locator('.settlement-panel').getByText('₺0,00')).toBeVisible();

    await page.getByRole('button', { name: 'Reverse' }).click();
    await page.getByRole('button', { name: 'Yes, reverse' }).click();
    await expect(page.getByText('Ters Çevrildi', { exact: true }).first()).toBeVisible();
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
