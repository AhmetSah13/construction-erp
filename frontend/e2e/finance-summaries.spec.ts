import { expect, test, type Page } from '@playwright/test';

/**
 * Supplier statement and project cost summaries against the real API.
 *
 * Requires the stack and E2E_ADMIN_EMAIL / E2E_ADMIN_PASSWORD. On Windows App Control
 * hosts set PLAYWRIGHT_CHANNEL=msedge.
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();
const supplierName = `E2E Stmt ${suffix}`;
const projectCode = `SM-${suffix}`.slice(0, 12);
const projectName = `E2E Summary ${suffix}`;
const accountCode = `AC-${suffix}`.slice(0, 12);

test.describe('finance summaries', () => {
  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('statement closing balance and project cost stay consistent after partial payment', async ({
    page,
  }) => {
    await signIn(page, email!, password!);

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Cariler' })
      .click();
    await page.getByRole('link', { name: 'New party' }).click();
    await page.getByLabel('Display name').fill(supplierName);
    await page.getByLabel('Kind').selectOption('Organization');
    await page.getByRole('checkbox', { name: 'Supplier' }).check();
    await page.getByRole('button', { name: 'Save party' }).click();
    await expect(page.getByRole('heading', { level: 2 })).toContainText(supplierName);

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Projeler' })
      .click();
    await page.getByRole('link', { name: 'New project' }).click();
    await page.getByLabel('Code').fill(projectCode);
    await page.getByLabel('Name').fill(projectName);
    await page.getByRole('button', { name: 'Save project' }).click();
    await expect(page.getByRole('heading', { level: 2 })).toContainText(projectCode);

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Finansal Hesaplar' })
      .click();
    await page.getByRole('link', { name: 'New account' }).click();
    await page.getByLabel('Code').fill(accountCode);
    await page.getByLabel('Name').fill(`Cash ${suffix}`);
    await page.getByLabel('Type').selectOption('Cash');
    await page.getByRole('button', { name: 'Save account' }).click();
    await expect(page.getByRole('heading', { level: 2 })).toContainText(accountCode);

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Giderler' })
      .click();
    await expect(page.getByRole('heading', { level: 2, name: 'Expenses' })).toBeVisible();
    await page.getByRole('link', { name: 'New expense' }).click();
    await expect(page.getByRole('heading', { level: 2, name: 'New expense' })).toBeVisible();
    await page.getByLabel('Supplier').selectOption({ label: supplierName });
    await page.getByLabel('Project').selectOption({ label: `${projectCode} · ${projectName}` });
    await page.getByLabel('Expense date').fill('2026-07-30');
    await page.getByLabel('Amount (TRY)').fill('100000');
    await page.getByLabel('Description').fill(`Summary cement ${suffix}`);
    await page.getByRole('button', { name: 'Save expense' }).click();
    await expect(page.getByRole('button', { name: 'Post' })).toBeVisible({ timeout: 15_000 });
    await page.getByRole('button', { name: 'Post' }).click();
    await page.getByRole('button', { name: 'Yes, post' }).click();
    await expect(page.getByText('Posted', { exact: true }).first()).toBeVisible();

    await page.getByRole('link', { name: 'Record payment' }).click();
    await expect(page.getByLabel('Posted expense')).not.toHaveValue('');
    await page
      .getByLabel('Financial account')
      .selectOption({ label: `${accountCode} · Cash ${suffix} (Cash)` });
    await page.getByLabel('Payment date').fill('2026-07-30');
    await page.getByLabel('Amount (TRY)').fill('40000');
    await page.getByRole('button', { name: 'Save payment' }).click();
    await expect(page.getByRole('button', { name: 'Post' })).toBeVisible({ timeout: 15_000 });
    await page.getByRole('button', { name: 'Post' }).click();
    await page.getByRole('button', { name: 'Yes, post' }).click();
    await expect(page.getByText('Posted', { exact: true }).first()).toBeVisible();

    await page.getByRole('link', { name: supplierName }).click();
    await expect(page.getByRole('heading', { name: 'Supplier statement' })).toBeVisible();
    await expect(page.locator('.finance-panel dt:text-is("Closing balance") + dd')).toHaveText(
      '₺60.000,00',
      { timeout: 15_000 },
    );

    await page.getByRole('link', { name: projectCode }).first().click();
    await expect(page.getByRole('heading', { name: 'Project cost' })).toBeVisible();
    await expect(page.getByText(/do not reduce project cost/i)).toBeVisible();
    await expect(page.locator('.finance-panel dt:text-is("Net project cost") + dd')).toHaveText(
      '₺100.000,00',
    );
    await expect(
      page.locator('.finance-panel dt:text-is("Supplier payments (info)") + dd'),
    ).toHaveText('₺40.000,00');
  });
});

async function signIn(page: Page, administratorEmail: string, administratorPassword: string) {
  await page.goto('/');
  await page.getByLabel('E-posta').fill(administratorEmail);
  await page.getByLabel('Parola').fill(administratorPassword);
  await page.getByRole('button', { name: 'Oturum aç' }).click();
  await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible();
}
