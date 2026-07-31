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
    test.setTimeout(120_000);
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
    await expect(main.getByRole('heading', { level: 2, name: 'Giderler' })).toBeVisible();
    await page.getByRole('link', { name: 'Yeni Gider' }).click();
    await page.getByLabel(/Tedarikçi/).selectOption({ label: `${supplierName} (Tedarikçi)` });
    await page.getByLabel(/^Proje$/).selectOption({ label: `${projectCode} · ${projectName}` });
    await page.getByLabel(/Gider Tarihi/).fill('2026-07-30');
    await page.getByLabel(/^Tutar/).fill('100000');
    await page.getByLabel(/Açıklama/).fill(`E2E cement ${suffix}`);
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByText('Gider Detayı')).toBeVisible({ timeout: 15_000 });
    const expenseNumber = (await main.getByRole('heading', { level: 2 }).innerText()).trim();
    await page.getByRole('link', { name: 'Düzenle' }).click();
    await expect(main.getByRole('heading', { level: 2, name: 'Gideri Düzenle' })).toBeVisible();
    await page.getByLabel(/Açıklama/).fill(`E2E cement edited ${suffix}`);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(main.getByText(`E2E cement edited ${suffix}`)).toBeVisible({ timeout: 15_000 });

    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Gideri Kesinleştir' }).click();
    await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    await expect(main.getByRole('heading', { name: 'Ödeme Özeti' })).toBeVisible();
    await expect(main.locator('.settlement-panel dt:text-is("Kalan Borç") + dd')).toHaveText(
      '₺100.000,00',
    );

    await page.getByRole('link', { name: 'Ödeme Kaydet' }).click();
    await expect(page.getByLabel('Gider')).not.toHaveValue('');
    await page
      .getByLabel('Finansal Hesap')
      .selectOption({ label: `${accountCode} · ${accountName} Güncel (Banka)` });
    await page.getByLabel('Ödeme Tarihi').fill('2026-07-30');
    await page.getByLabel('Tutar').fill('40000');
    await page.getByLabel('Açıklama').fill(`E2E partial ${suffix}`);
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(page.getByRole('button', { name: 'Kesinleştir' })).toBeVisible({
      timeout: 15_000,
    });
    const paymentNumber = (await main.getByRole('heading', { level: 2 }).innerText()).trim();
    const paymentDetailPath = new URL(page.url()).pathname;
    expect(paymentDetailPath).toMatch(/^\/payments\/[0-9a-f-]+$/i);
    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page.getByRole('button', { name: 'Ödemeyi Kesinleştir' }).click();
    await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Tedarikçi Ödemeleri' })
      .click();
    await expect(
      main.getByRole('heading', { level: 2, name: 'Tedarikçi Ödemeleri' }),
    ).toBeVisible();
    await page.getByLabel('Ara').fill(paymentNumber);
    await expect(main.getByRole('link', { name: paymentNumber })).toBeVisible();
    await expect(main.getByText('Kesinleşti', { exact: true }).last()).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Finansal Hesaplar' })
      .click();
    await page.getByLabel('Ara').fill(accountCode);
    await page.getByRole('link', { name: accountCode }).click();
    await expect(main.getByRole('heading', { name: 'Hareket Özeti' })).toBeVisible();
    await expect(
      main.getByText(/banka tarafından doğrulanmış veya mutabakat yapılmış bakiye değildir/i),
    ).toBeVisible();
    await expect(main.locator('.finance-panel dt:text-is("Sistem Bakiyesi")')).toBeVisible();
    await expect(main.locator('.finance-panel dt:text-is("Toplam Çıkış") + dd')).toHaveText(
      '₺40.000,00',
      { timeout: 15_000 },
    );
    await expect(main.getByText('Tedarikçi Ödemesi')).toBeVisible();
    await expect(main.getByText('Çıkış ₺40.000,00')).toBeVisible();
    const paymentReference = main.getByRole('link', { name: paymentNumber });
    await expect(paymentReference).toBeVisible();
    await expect(paymentReference).toHaveAttribute('href', paymentDetailPath);

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Giderler' })
      .click();
    await page.getByLabel('Ara').fill(expenseNumber);
    await page.getByRole('link', { name: expenseNumber }).click();
    await expect(main.getByRole('heading', { name: 'Ödeme Özeti' })).toBeVisible();
    await expect(main.locator('.settlement-panel dt:text-is("Kalan Borç") + dd')).toHaveText(
      '₺60.000,00',
      { timeout: 15_000 },
    );
    await expect(main.getByRole('link', { name: /PAY-/ })).toBeVisible();

    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    const expenseReverseDialog = page.getByRole('alertdialog');
    await expenseReverseDialog.getByRole('button', { name: 'Ters Çevir' }).click();
    await expect(
      expenseReverseDialog.getByText(
        'Bu gider için kesinleşmiş ödeme bulunduğundan gider ters çevrilemez. Önce ilgili ödemeleri ters çevirin.',
      ),
    ).toBeVisible();
    await expenseReverseDialog.getByRole('button', { name: 'İptal' }).click();
    await expect(expenseReverseDialog).toBeHidden();

    await page.getByRole('link', { name: /PAY-/ }).click();
    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    await page.getByRole('button', { name: 'Ödemeyi Ters Çevir' }).click();
    await expect(page.getByText('Ters Çevrildi', { exact: true }).first()).toBeVisible();

    await page.getByRole('link', { name: expenseNumber }).click();
    await expect(main.locator('.settlement-panel dt:text-is("Kalan Borç") + dd')).toHaveText(
      '₺100.000,00',
      { timeout: 15_000 },
    );
    await expect(main.locator('.settlement-panel dt:text-is("Ödenen Tutar") + dd')).toHaveText(
      '₺0,00',
    );

    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Ters Çevir' }).click();
    await expect(page.getByText('Ters Çevrildi', { exact: true }).first()).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Finansal Hesaplar' })
      .click();
    await page.getByLabel('Ara').fill(accountCode);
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
