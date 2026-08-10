import { expect, test, type Page } from '@playwright/test';

import { skipIfDemoStack } from './guard';
import { clickNavLink } from './menu';

/**
 * Customer receivables and collections against the real API and PostgreSQL.
 *
 * Prerequisites match the other authenticated specs: the stack is up and
 * E2E_ADMIN_EMAIL / E2E_ADMIN_PASSWORD are set. On Windows App Control hosts,
 * set PLAYWRIGHT_CHANNEL=msedge.
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();
const customerName = `E2E Customer ${suffix}`;
const projectCode = `CUS-${suffix}`.slice(0, 12);
const projectName = `E2E Customer Finance ${suffix}`;
const accountCode = `CBK-${suffix}`.slice(0, 12);
const accountName = `E2E Customer Bank ${suffix}`;

test.describe('customer finance', () => {
  skipIfDemoStack();

  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('administrator posts a receivable, collects partially, then reverses both', async ({
    page,
  }) => {
    test.setTimeout(180_000);

    await signIn(page, email!, password!);
    const main = page.getByRole('main');

    // 2. A Customer Cari and a project.
    await clickNavLink(page, 'Cariler');
    await page.getByRole('link', { name: 'Yeni Cari' }).click();
    await page.getByLabel(/Cari Adı \/ Unvanı/).fill(customerName);
    await page.getByLabel('Cari Türü').selectOption('Organization');
    await page.getByRole('checkbox', { name: 'Müşteri' }).check();
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(main.getByRole('heading', { level: 2, name: customerName })).toBeVisible();
    await expect(main.getByRole('heading', { name: 'Müşteri Alacak Ekstresi' })).toBeVisible();

    await clickNavLink(page, 'Projeler');
    await page.getByRole('link', { name: 'Yeni Proje' }).click();
    await page.getByLabel(/Proje Kodu/).fill(projectCode);
    await page.getByLabel(/Proje Adı/).fill(projectName);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(projectCode) }),
    ).toBeVisible();

    // 3. An active Banka account.
    await clickNavLink(page, 'Finansal Hesaplar');
    await page.getByRole('link', { name: 'Yeni Hesap' }).click();
    await page.getByLabel(/Hesap Kodu/).fill(accountCode);
    await page.getByLabel(/Hesap Adı/).fill(accountName);
    await page.getByLabel(/Hesap Türü/).selectOption('Bank');
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(accountCode) }),
    ).toBeVisible();

    // 4. A 100,000 TRY customer receivable.
    await clickNavLink(page, 'Müşteri Alacakları');
    await expect(main.getByRole('heading', { level: 2, name: 'Müşteri Alacakları' })).toBeVisible();
    await expect(
      main.getByText(/operasyonel müşteri alacağını temsil eder; fatura veya yasal muhasebe/i),
    ).toBeVisible();

    await page.getByRole('link', { name: 'Yeni Alacak Kaydı' }).click();
    await expect(main.getByRole('heading', { level: 2, name: 'Yeni Alacak Kaydı' })).toBeVisible();
    await page.getByLabel('Müşteri').selectOption({ label: customerName });
    await page.getByLabel(/^Proje$/).selectOption({ label: `${projectCode} · ${projectName}` });
    await page.getByLabel('Alacak Tarihi').fill('2026-07-30');
    await page.getByLabel('Vade Tarihi').fill('2026-08-30');
    await page.getByLabel(/^Tutar/).fill('100000');
    await page.getByLabel(/Açıklama/).fill(`E2E hakediş ${suffix}`);
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByText(/Müşteri Alacağı ·/)).toBeVisible({ timeout: 15_000 });
    const receivableNumber = (
      await main.getByText(/Müşteri Alacağı ·/).innerText()
    )
      .split('·')[1]!
      .trim();

    // 5. Post it.
    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'Alacağı Kesinleştir' })
      .click();
    await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    // 6. 100,000 TRY remains.
    await expect(main.getByRole('heading', { name: 'Tahsilat Özeti' })).toBeVisible();
    await expect(
      main.locator(
        '.settlement-panel dt:text-is("Tahsilat sonrası kalan (iadeler hariç)") + dd',
      ),
    ).toHaveText('₺100.000,00', { timeout: 15_000 });

    // 7. A 40,000 TRY collection, posted.
    await page.getByRole('link', { name: 'Tahsilat Kaydet' }).click();
    await expect(page.getByLabel('Müşteri Alacağı')).not.toHaveValue('');
    await expect(main.getByText('Alacak ve Müşteri Özeti')).toBeVisible();
    await page
      .getByLabel('Finansal Hesap')
      .selectOption({ label: `${accountCode} · ${accountName} (Banka)` });
    await page.getByLabel('Tahsilat Tarihi').fill('2026-07-31');
    await page.getByLabel(/^Tutar/).fill('40000');
    await page.getByLabel(/Açıklama/).fill(`E2E kısmi tahsilat ${suffix}`);
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByText('Tahsilat Detayı')).toBeVisible({ timeout: 15_000 });
    const collectionNumber = (await main.getByRole('heading', { level: 2 }).innerText()).trim();

    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'Tahsilatı Kesinleştir' })
      .click();
    await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    // 8. 60,000 TRY remains.
    await expect(
      main.locator('.settlement-panel dt:text-is("Tahsilat sonrası kalan") + dd'),
    ).toHaveText('₺60.000,00', { timeout: 15_000 });

    // 9. The customer statement closes at 60,000 TRY.
    await page.getByRole('link', { name: 'İlgili müşteriye git' }).click();
    await expect(main.getByRole('heading', { name: 'Müşteri Alacak Ekstresi' })).toBeVisible();
    await expect(main.getByText(/Pozitif bakiye, müşterinin işletmeye olan borcunu/)).toBeVisible();
    await expect(main.locator('.finance-panel dt:text-is("Kapanış Bakiyesi") + dd')).toHaveText(
      '₺60.000,00',
      { timeout: 15_000 },
    );
    // Same labels appear in the summary panel and the movement table.
    await expect(main.getByText('Alacak Artışı').first()).toBeVisible();
    await expect(main.getByText('Tahsilatlar').first()).toBeVisible();

    // 10. The project summary: 100,000 net, 60,000 outstanding.
    await clickNavLink(page, 'Projeler');
    await page.getByRole('searchbox', { name: 'Ara' }).fill(projectCode);
    await page.getByRole('link', { name: projectCode }).first().click();
    await expect(main.getByRole('heading', { name: 'Müşteri Alacak Özeti' })).toBeVisible();
    await expect(main.getByText(/Tahsilatlar net alacak kaydını değiştirmez/)).toBeVisible();
    await expect(main.locator('.finance-panel dt:text-is("Net Müşteri Alacağı") + dd')).toHaveText(
      '₺100.000,00',
      { timeout: 15_000 },
    );
    await expect(main.locator('.finance-panel dt:text-is("Kalan Alacak") + dd')).toHaveText(
      '₺60.000,00',
    );

    // 11. The account records the inflow.
    await clickNavLink(page, 'Finansal Hesaplar');
    await page.getByRole('searchbox', { name: 'Ara' }).fill(accountCode);
    await page.getByRole('link', { name: accountCode }).click();
    await expect(main.getByRole('heading', { name: 'Hareket Özeti' })).toBeVisible();
    await expect(
      main.getByText(/banka tarafından doğrulanmış veya mutabakat yapılmış bakiye değildir/i),
    ).toBeVisible();
    await expect(main.locator('.finance-panel dt:text-is("Sistem Bakiyesi")')).toBeVisible();
    await expect(main.locator('.finance-panel dt:text-is("Toplam Giriş") + dd')).toHaveText(
      '₺40.000,00',
      { timeout: 15_000 },
    );
    await expect(main.getByText('Müşteri Tahsilatı', { exact: true })).toBeVisible();
    await expect(main.getByText('Giriş ₺40.000,00')).toBeVisible();
    await expect(main.getByRole('link', { name: collectionNumber })).toBeVisible();

    // 12. The receivable cannot be reversed while a posted collection exists.
    await clickNavLink(page, 'Müşteri Alacakları');
    await page.getByRole('button', { name: /^Filtreler/ }).click();
    await page.getByRole('searchbox', { name: 'Ara' }).fill(receivableNumber);
    await page.getByRole('link', { name: receivableNumber }).click();
    await expect(
      main.getByText(
        'Bu alacak için kesinleşmiş tahsilat bulunduğundan kayıt ters çevrilemez. Önce ilgili tahsilatları ters çevirin.',
      ),
    ).toBeVisible();

    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    const blockedDialog = page.getByRole('alertdialog');
    await blockedDialog.getByRole('button', { name: 'Alacağı Ters Çevir' }).click();
    await expect(
      blockedDialog.getByText(
        'Bu alacak için kesinleşmiş tahsilat bulunduğundan kayıt ters çevrilemez. Önce ilgili tahsilatları ters çevirin.',
      ),
    ).toBeVisible();

    // 13. Close the error dialog explicitly.
    await blockedDialog.getByRole('button', { name: 'İptal' }).click();
    await expect(blockedDialog).toBeHidden();

    // 14. Reverse the collection.
    await page.getByRole('link', { name: collectionNumber }).click();
    await expect(main.getByText('Tahsilat Detayı')).toBeVisible();
    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'Tahsilatı Ters Çevir' })
      .click();
    await expect(page.getByText('Ters Çevrildi', { exact: true }).first()).toBeVisible();

    // 15. The remaining amount returns to 100,000 TRY.
    await page.getByRole('link', { name: 'İlgili alacağa git' }).click();
    await expect(
      main.locator(
        '.settlement-panel dt:text-is("Tahsilat sonrası kalan (iadeler hariç)") + dd',
      ),
    ).toHaveText('₺100.000,00', { timeout: 15_000 });
    await expect(main.locator('.settlement-panel dt:text-is("Tahsil Edilen") + dd')).toHaveText(
      '₺0,00',
    );

    // 16. Reverse the receivable.
    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Alacağı Ters Çevir' }).click();
    await expect(page.getByText('Ters Çevrildi', { exact: true }).first()).toBeVisible();

    // 17. The customer's closing balance becomes zero.
    await page.getByRole('link', { name: 'İlgili müşteriye git' }).click();
    await expect(main.getByRole('heading', { name: 'Müşteri Alacak Ekstresi' })).toBeVisible();
    await expect(main.locator('.finance-panel dt:text-is("Kapanış Bakiyesi") + dd')).toHaveText(
      '₺0,00',
      { timeout: 15_000 },
    );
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
