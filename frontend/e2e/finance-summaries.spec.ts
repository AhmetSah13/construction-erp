import { expect, test, type Page } from '@playwright/test';

/**
 * Cari ekstresi and project cost summaries against the real API.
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
    await page.getByRole('link', { name: 'Yeni Hesap' }).click();
    await page.getByLabel(/Hesap Kodu/).fill(accountCode);
    await page.getByLabel(/Hesap Adı/).fill(`Cash ${suffix}`);
    await page.getByLabel(/Hesap Türü/).selectOption('Cash');
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(accountCode) }),
    ).toBeVisible();
    await expect(main.getByText('Kasa', { exact: true }).first()).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Giderler' })
      .click();
    await expect(page.getByRole('heading', { level: 2, name: 'Giderler' })).toBeVisible();
    await page.getByRole('link', { name: 'Yeni Gider' }).click();
    await expect(page.getByRole('heading', { level: 2, name: 'Yeni Gider' })).toBeVisible();
    await page.getByLabel(/Tedarikçi/).selectOption({ label: `${supplierName} (Tedarikçi)` });
    await page.getByLabel(/^Proje$/).selectOption({ label: `${projectCode} · ${projectName}` });
    await page.getByLabel(/Gider Tarihi/).fill('2026-07-30');
    await page.getByLabel(/^Tutar/).fill('100000');
    await page.getByLabel(/Açıklama/).fill(`Summary cement ${suffix}`);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(page.getByRole('button', { name: 'Kesinleştir' })).toBeVisible({
      timeout: 15_000,
    });
    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Gideri Kesinleştir' }).click();
    await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    await page.getByRole('link', { name: 'Ödeme Kaydet' }).click();
    await expect(page.getByLabel('Gider')).not.toHaveValue('');
    await page
      .getByLabel('Finansal Hesap')
      .selectOption({ label: `${accountCode} · Cash ${suffix} (Kasa)` });
    await page.getByLabel('Ödeme Tarihi').fill('2026-07-30');
    await page.getByLabel('Tutar').fill('40000');
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(page.getByRole('button', { name: 'Kesinleştir' })).toBeVisible({
      timeout: 15_000,
    });
    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page.getByRole('button', { name: 'Ödemeyi Kesinleştir' }).click();
    await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    await page.getByRole('link', { name: supplierName }).click();
    await expect(main.getByRole('heading', { name: 'Cari Ekstresi' })).toBeVisible();
    await expect(main.getByText('Açılış Bakiyesi')).toBeVisible();
    await expect(main.getByText('Borç').first()).toBeVisible();
    await expect(main.getByText('Alacak').first()).toBeVisible();
    await expect(
      page.getByRole('main').locator('.finance-panel dt:text-is("Kapanış Bakiyesi") + dd'),
    ).toHaveText('₺60.000,00', { timeout: 15_000 });

    await page.getByRole('link', { name: projectCode }).first().click();
    await expect(main.getByRole('heading', { name: 'Proje Maliyeti' })).toBeVisible();
    await expect(main.getByText(/proje maliyetini azaltmaz/i)).toBeVisible();
    await expect(
      page.getByRole('main').locator('.finance-panel dt:text-is("Net proje maliyeti") + dd'),
    ).toHaveText('₺100.000,00');
    await expect(
      page.getByRole('main').locator('.finance-panel dt:text-is("Tedarikçi ödemeleri") + dd'),
    ).toHaveText('₺40.000,00');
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
