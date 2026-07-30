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
    await expect(main.getByRole('heading', { level: 2, name: 'Finansal Hesaplar' })).toBeVisible();
    await page.getByRole('link', { name: 'Yeni Hesap' }).click();
    await page.getByLabel(/Hesap Kodu/).fill(accountCode);
    await page.getByLabel(/Hesap Adı/).fill(accountName);
    await page.getByLabel(/Hesap Türü/).selectOption('Bank');
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(accountCode) }),
    ).toBeVisible();
    await expect(main.getByText('Hesap Detayı')).toBeVisible();
    await expect(main.getByRole('heading', { name: 'Hareket Özeti' })).toBeVisible();

    await page.getByRole('link', { name: 'Düzenle' }).click();
    await expect(main.getByRole('heading', { level: 2, name: 'Hesabı Düzenle' })).toBeVisible();
    await page.getByLabel(/Hesap Adı/).fill(`${accountName} Güncel`);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(
      main.getByRole('heading', {
        level: 2,
        name: new RegExp(`${accountCode} · ${accountName} Güncel`),
      }),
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
      .selectOption({ label: `${accountCode} · ${accountName} Güncel (Bank)` });
    await page.getByLabel('Payment date').fill('2026-07-30');
    await page.getByLabel('Amount (TRY)').fill('40000');
    await page.getByLabel('Description').fill(`E2E partial ${suffix}`);
    await page.getByRole('button', { name: 'Save payment' }).click();

    await expect(page.getByRole('button', { name: 'Post' })).toBeVisible({ timeout: 15_000 });
    await page.getByRole('button', { name: 'Post' }).click();
    await page.getByRole('button', { name: 'Yes, post' }).click();
    await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Finansal Hesaplar' })
      .click();
    await page.getByRole('link', { name: accountCode }).click();
    await expect(main.getByRole('heading', { name: 'Hareket Özeti' })).toBeVisible();
    await expect(main.getByText(/gerçek banka veya kasa bakiyesi değildir/i)).toBeVisible();
    await expect(main.locator('.finance-panel dt:text-is("Toplam Çıkış") + dd')).toHaveText(
      '₺40.000,00',
      { timeout: 15_000 },
    );
    await expect(main.getByText('Tedarikçi Ödemesi')).toBeVisible();
    await expect(main.getByText('Çıkış ₺40.000,00')).toBeVisible();
    // Account movements API does not yet return paymentId, so PAY references stay plain text.
    await expect(main.getByRole('link', { name: /PAY-/ })).toHaveCount(0);
    await expect(main.getByText(/PAY-/)).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Giderler' })
      .click();
    await page.getByRole('link', { name: /EXP-/ }).first().click();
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

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Finansal Hesaplar' })
      .click();
    await page.getByRole('link', { name: accountCode }).click();
    await page.getByRole('button', { name: 'Arşivle' }).click();
    await expect(
      page.getByText(/Bu finansal hesap arşivlenecek. Yeni ödemelerde kullanılamaz/),
    ).toBeVisible();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Arşivle' }).click();
    await expect(main.getByText('Arşivlendi').first()).toBeVisible({ timeout: 15_000 });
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
