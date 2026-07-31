import { expect, test, type Page } from '@playwright/test';

/**
 * The complete Financial Onboarding flow against the real API and PostgreSQL.
 *
 * Prerequisites match the other authenticated specs: the stack is up and
 * E2E_ADMIN_EMAIL / E2E_ADMIN_PASSWORD are set. On Windows App Control hosts,
 * set PLAYWRIGHT_CHANNEL=msedge.
 *
 * These specs share one mutable database with the other authenticated finance
 * specs, so the whole finance set must run serially (`--workers=1`).
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();
const supplierName = `E2E Onboard Supplier ${suffix}`;
const customerName = `E2E Onboard Customer ${suffix}`;
const projectCode = `OPN-${suffix}`.slice(0, 12);
const projectName = `E2E Onboarding ${suffix}`;
const accountCode = `OBK-${suffix}`.slice(0, 12);
const accountName = `E2E Onboarding Bank ${suffix}`;

test.describe('financial onboarding', () => {
  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('administrator onboards supplier, customer and account opening positions', async ({
    page,
  }) => {
    test.setTimeout(300_000);

    await signIn(page, email!, password!);
    const main = page.getByRole('main');
    const menu = page.getByRole('navigation', { name: 'Ana menü' });

    // 2. A Supplier Cari, a Customer Cari, a project and a Banka account.
    await createParty(page, supplierName, 'Tedarikçi');
    await createParty(page, customerName, 'Müşteri');

    await menu.getByRole('link', { name: 'Projeler' }).click();
    await page.getByRole('link', { name: 'Yeni Proje' }).click();
    await page.getByLabel(/Proje Kodu/).fill(projectCode);
    await page.getByLabel(/Proje Adı/).fill(projectName);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(projectCode) }),
    ).toBeVisible();

    await menu.getByRole('link', { name: 'Finansal Hesaplar' }).click();
    await page.getByRole('link', { name: 'Yeni Hesap' }).click();
    await page.getByLabel(/Hesap Kodu/).fill(accountCode);
    await page.getByLabel(/Hesap Adı/).fill(accountName);
    await page.getByLabel(/Hesap Türü/).selectOption('Bank');
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(accountCode) }),
    ).toBeVisible();

    // 3. A 100,000 TRY supplier opening payable, posted.
    await menu.getByRole('link', { name: 'Açılış Kayıtları' }).click();
    await expect(main.getByRole('heading', { level: 2, name: 'Açılış Kayıtları' })).toBeVisible();
    await expect(
      main.getByText(
        'Açılış kayıtları, sistem kullanılmaya başlanmadan önce var olan borç, alacak ve hesap tutarlarını sisteme taşır.',
      ),
    ).toBeVisible();

    const supplierOpeningNumber = await createOpening(page, {
      type: 'Tedarikçi Açılış Borcu',
      partyLabel: 'Tedarikçi / Taşeron *',
      partyName: `${supplierName} (Tedarikçi)`,
      project: `${projectCode} · ${projectName}`,
      amount: '100000',
      description: `E2E tedarikçi açılış ${suffix}`,
    });
    await postOpening(page);
    await expect(main.locator('.settlement-panel dt:text-is("Kalan Tutar") + dd')).toHaveText(
      '₺100.000,00',
      { timeout: 15_000 },
    );

    // 4. Pay 40,000 TRY against the opening — no expense involved.
    await page.getByRole('link', { name: 'Ödeme Kaydet' }).click();
    await expect(page.getByLabel('Ödenecek Açılış Kaydı')).toHaveValue(
      new RegExp(supplierOpeningNumber),
    );
    await expect(main.getByText('Açılış Borcu Özeti')).toBeVisible();
    await page
      .getByLabel('Finansal Hesap')
      .selectOption({ label: `${accountCode} · ${accountName} (Banka)` });
    await page.getByLabel('Ödeme Tarihi').fill('2026-07-31');
    await page.getByLabel(/^Tutar/).fill('40000');
    await page.getByLabel(/Açıklama/).fill(`E2E açılış ödemesi ${suffix}`);
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByText('Ödeme Detayı')).toBeVisible({ timeout: 15_000 });
    const paymentNumber = (await main.getByRole('heading', { level: 2 }).innerText()).trim();
    await expect(main.getByText('Açılış borcu ödemesi')).toBeVisible();

    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'Ödemeyi Kesinleştir' })
      .click();
    await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    // 5. 60,000 TRY remains, and the supplier statement closes at 60,000 TRY.
    await page.getByRole('link', { name: 'İlgili açılış kaydına git' }).click();
    await expect(main.locator('.settlement-panel dt:text-is("Kalan Tutar") + dd')).toHaveText(
      '₺60.000,00',
      { timeout: 15_000 },
    );
    await expect(main.locator('.settlement-panel dt:text-is("Kapatılan Tutar") + dd')).toHaveText(
      '₺40.000,00',
    );

    await page.getByRole('link', { name: 'İlgili cariye git' }).click();
    await expect(main.getByRole('heading', { name: 'Cari Ekstresi' })).toBeVisible();
    await expect(main.locator('.finance-panel dt:text-is("Kapanış Bakiyesi") + dd')).toHaveText(
      '₺60.000,00',
      { timeout: 15_000 },
    );
    await expect(main.getByText('Tedarikçi Açılış Borcu').first()).toBeVisible();
    await expect(main.getByText('Tedarikçi Ödemesi').first()).toBeVisible();

    // 6. The project position is separate from Net Proje Maliyeti.
    await menu.getByRole('link', { name: 'Projeler' }).click();
    await page.getByLabel('Ara').fill(projectCode);
    await page.getByRole('link', { name: projectCode }).first().click();
    await expect(main.getByRole('heading', { name: 'Proje Maliyeti' })).toBeVisible();
    await expect(main.locator('dt:text-is("Net proje maliyeti") + dd')).toHaveText('₺0,00', {
      timeout: 15_000,
    });
    await expect(main.locator('dt:text-is("Açılış Tedarikçi Borcu") + dd')).toHaveText(
      '₺100.000,00',
    );
    await expect(main.locator('dt:text-is("Açılış Borcundan Kapatılan") + dd')).toHaveText(
      '₺40.000,00',
    );
    await expect(main.locator('dt:text-is("Toplam Açık Tedarikçi Pozisyonu") + dd')).toHaveText(
      '₺60.000,00',
    );

    // 7. The opening cannot be reversed while the payment is posted.
    await openOpening(page, supplierOpeningNumber);
    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    const blocked = page.getByRole('alertdialog');
    await blocked.getByRole('button', { name: 'Açılış Kaydını Ters Çevir' }).click();
    await expect(
      blocked.getByText(
        'Bu açılış kaydı için kesinleşmiş ödeme bulunduğundan kayıt ters çevrilemez. Önce ilgili ödemeleri ters çevirin.',
      ),
    ).toBeVisible();
    await blocked.getByRole('button', { name: 'İptal' }).click();
    await expect(blocked).toBeHidden();

    // 8. Reverse the payment, then the opening.
    await menu.getByRole('link', { name: 'Tedarikçi Ödemeleri' }).click();
    await page.getByLabel('Ara').fill(paymentNumber);
    await page.getByRole('link', { name: paymentNumber }).first().click();
    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Ödemeyi Ters Çevir' }).click();
    await expect(page.getByText('Ters Çevrildi', { exact: true }).first()).toBeVisible();

    await openOpening(page, supplierOpeningNumber);
    await expect(main.locator('.settlement-panel dt:text-is("Kalan Tutar") + dd')).toHaveText(
      '₺100.000,00',
      { timeout: 15_000 },
    );
    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'Açılış Kaydını Ters Çevir' })
      .click();
    await expect(page.getByText('Ters Çevrildi', { exact: true }).first()).toBeVisible();

    await page.getByRole('link', { name: 'İlgili cariye git' }).click();
    await expect(main.locator('.finance-panel dt:text-is("Kapanış Bakiyesi") + dd')).toHaveText(
      '₺0,00',
      { timeout: 15_000 },
    );

    // 9. A 100,000 TRY customer opening receivable, posted.
    await menu.getByRole('link', { name: 'Açılış Kayıtları' }).click();
    const customerOpeningNumber = await createOpening(page, {
      type: 'Müşteri Açılış Alacağı',
      partyLabel: 'Müşteri *',
      partyName: `${customerName} (Müşteri)`,
      project: `${projectCode} · ${projectName}`,
      amount: '100000',
      description: `E2E müşteri açılış ${suffix}`,
    });
    await postOpening(page);

    // 10. Collect 40,000 TRY against it.
    await page.getByRole('link', { name: 'Tahsilat Kaydet' }).click();
    await expect(page.getByLabel('Tahsil Edilecek Açılış Kaydı')).toHaveValue(
      new RegExp(customerOpeningNumber),
    );
    await page
      .getByLabel('Finansal Hesap')
      .selectOption({ label: `${accountCode} · ${accountName} (Banka)` });
    await page.getByLabel('Tahsilat Tarihi').fill('2026-07-31');
    await page.getByLabel(/^Tutar/).fill('40000');
    await page.getByLabel(/Açıklama/).fill(`E2E açılış tahsilatı ${suffix}`);
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByText('Tahsilat Detayı')).toBeVisible({ timeout: 15_000 });
    const collectionNumber = (await main.getByRole('heading', { level: 2 }).innerText()).trim();
    await expect(main.getByText('Açılış alacağı tahsilatı')).toBeVisible();

    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'Tahsilatı Kesinleştir' })
      .click();
    await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    // 11. 60,000 TRY remains, and the customer statement closes at 60,000 TRY.
    await page.getByRole('link', { name: 'İlgili açılış kaydına git' }).click();
    await expect(main.locator('.settlement-panel dt:text-is("Kalan Tutar") + dd')).toHaveText(
      '₺60.000,00',
      { timeout: 15_000 },
    );

    await page.getByRole('link', { name: 'İlgili cariye git' }).click();
    await expect(main.getByRole('heading', { name: 'Müşteri Alacak Ekstresi' })).toBeVisible();
    await expect(main.locator('.finance-panel dt:text-is("Kapanış Bakiyesi") + dd')).toHaveText(
      '₺60.000,00',
      { timeout: 15_000 },
    );
    await expect(main.getByText('Müşteri Açılış Alacağı').first()).toBeVisible();

    // 12. Reverse the collection, then the customer opening.
    await menu.getByRole('link', { name: 'Müşteri Tahsilatları' }).click();
    await page.getByLabel('Ara').fill(collectionNumber);
    await page.getByRole('link', { name: collectionNumber }).first().click();
    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'Tahsilatı Ters Çevir' })
      .click();
    await expect(page.getByText('Ters Çevrildi', { exact: true }).first()).toBeVisible();

    await openOpening(page, customerOpeningNumber);
    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'Açılış Kaydını Ters Çevir' })
      .click();
    await expect(page.getByText('Ters Çevrildi', { exact: true }).first()).toBeVisible();

    // 13. A 50,000 TRY financial-account opening, posted.
    await menu.getByRole('link', { name: 'Açılış Kayıtları' }).click();
    const accountOpeningNumber = await createOpening(page, {
      type: 'Kasa / Banka Açılış Tutarı',
      accountLabel: `${accountCode} · ${accountName} (Banka)`,
      amount: '50000',
      description: `E2E hesap açılış ${suffix}`,
    });
    await expect(
      main.getByText(
        'Sistem Bakiyesi, bu uygulamaya girilen açılış ve finans hareketlerinden hesaplanır. Banka tarafından doğrulanmış veya mutabakat yapılmış bakiye değildir.',
      ),
    ).toBeVisible();
    await postOpening(page);
    // An account opening is never given a settlement summary.
    await expect(main.getByRole('heading', { name: 'Kapatma Özeti' })).toBeHidden();
    await expect(
      main.getByText(/Kasa \/ Banka açılış tutarları ödeme veya tahsilat ile kapatılmaz/),
    ).toBeVisible();

    // 14. Sistem Bakiyesi is 50,000 TRY.
    await page.getByRole('link', { name: 'İlgili hesaba git' }).click();
    await expect(main.getByRole('heading', { name: 'Hareket Özeti' })).toBeVisible();
    await expect(main.locator('.finance-panel dt:text-is("Açılış Bakiyesi") + dd')).toHaveText(
      '₺50.000,00',
      { timeout: 15_000 },
    );
    await expect(main.locator('.finance-panel dt:text-is("Sistem Bakiyesi") + dd')).toHaveText(
      '₺50.000,00',
    );
    await expect(
      main.locator('.finance-panel dt:text-is("Net Operasyonel Hareket") + dd'),
    ).toHaveText('₺0,00');
    await expect(main.getByText('Kasa / Banka Açılış Tutarı').first()).toBeVisible();
    await expect(main.getByRole('link', { name: accountOpeningNumber })).toBeVisible();

    // 15. A second active opening for the same account is refused with guidance.
    await menu.getByRole('link', { name: 'Açılış Kayıtları' }).click();
    await createOpening(page, {
      type: 'Kasa / Banka Açılış Tutarı',
      accountLabel: `${accountCode} · ${accountName} (Banka)`,
      amount: '60000',
      description: `E2E ikinci hesap açılış ${suffix}`,
    });
    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    const conflict = page.getByRole('alertdialog');
    await conflict.getByRole('button', { name: 'Açılış Kaydını Kesinleştir' }).click();
    await expect(
      conflict.getByText(
        'Bu finansal hesap için aktif bir açılış kaydı zaten bulunuyor. Önce mevcut kaydı ters çevirin, ardından yeni açılış kaydını oluşturun.',
      ),
    ).toBeVisible();
    await conflict.getByRole('button', { name: 'İptal' }).click();
    await expect(conflict).toBeHidden();

    // 16. Reverse the first account opening.
    await openOpening(page, accountOpeningNumber);
    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    const accountReverse = page.getByRole('alertdialog');
    await expect(
      accountReverse.getByText(
        'Bu hesap açılış tutarı ters çevrilecek. Sistem Bakiyesi buna göre yeniden hesaplanacaktır.',
      ),
    ).toBeVisible();
    await accountReverse.getByRole('button', { name: 'Açılış Kaydını Ters Çevir' }).click();
    await expect(page.getByText('Ters Çevrildi', { exact: true }).first()).toBeVisible();

    // 17. Replace it with a negative opening and check the derived balance.
    await page.getByRole('link', { name: 'Yenisiyle Değiştir' }).click();
    await expect(
      main.getByText(/Ters çevrilmiş bir açılış kaydının yerine yeni bir kayıt oluşturuyorsunuz/),
    ).toBeVisible();
    await page.getByLabel('Tutar *').fill('-25000');
    await page.getByLabel('Açıklama *').fill(`E2E negatif açılış ${suffix}`);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(main.getByText('Açılış Kaydı Detayı')).toBeVisible({ timeout: 15_000 });
    await postOpening(page);

    await page.getByRole('link', { name: 'İlgili hesaba git' }).click();
    await expect(main.locator('.finance-panel dt:text-is("Açılış Bakiyesi") + dd')).toHaveText(
      '-₺25.000,00',
      { timeout: 15_000 },
    );
    await expect(main.locator('.finance-panel dt:text-is("Sistem Bakiyesi") + dd')).toHaveText(
      '-₺25.000,00',
    );
  });
});

interface OpeningInput {
  readonly type: string;
  readonly partyLabel?: string;
  readonly partyName?: string;
  readonly project?: string;
  readonly accountLabel?: string;
  readonly amount: string;
  readonly description: string;
}

/** Creates a draft opening entry and returns its generated opening number. */
async function createOpening(page: Page, input: OpeningInput): Promise<string> {
  const main = page.getByRole('main');

  await page.getByRole('link', { name: 'Yeni Açılış Kaydı' }).first().click();
  await expect(main.getByRole('heading', { level: 2, name: 'Yeni Açılış Kaydı' })).toBeVisible();

  await page.getByLabel('Açılış Türü *').selectOption({ label: input.type });

  if (input.accountLabel !== undefined) {
    await page.getByLabel('Finansal Hesap *').selectOption({ label: input.accountLabel });
  }

  if (input.partyLabel !== undefined && input.partyName !== undefined) {
    await page.getByLabel(input.partyLabel).selectOption({ label: input.partyName });
  }

  if (input.project !== undefined) {
    await page.getByLabel('Proje').selectOption({ label: input.project });
  }

  await page.getByLabel('Açılış Tarihi *').fill('2026-01-01');
  await page.getByLabel('Tutar *').fill(input.amount);
  await page.getByLabel('Açıklama *').fill(input.description);
  await page.getByRole('button', { name: 'Kaydet' }).click();

  await expect(main.getByText('Açılış Kaydı Detayı')).toBeVisible({ timeout: 15_000 });

  return (await main.getByRole('heading', { level: 2 }).innerText()).trim();
}

async function postOpening(page: Page): Promise<void> {
  await page.getByRole('button', { name: 'Kesinleştir' }).click();
  await page
    .getByRole('alertdialog')
    .getByRole('button', { name: 'Açılış Kaydını Kesinleştir' })
    .click();
  await expect(page.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();
}

async function openOpening(page: Page, openingNumber: string): Promise<void> {
  await page
    .getByRole('navigation', { name: 'Ana menü' })
    .getByRole('link', {
      name: 'Açılış Kayıtları',
    })
    .click();
  await page.getByLabel('Ara').fill(openingNumber);
  await page.getByRole('link', { name: openingNumber }).first().click();
  await expect(page.getByRole('main').getByText('Açılış Kaydı Detayı')).toBeVisible();
}

async function createParty(page: Page, displayName: string, role: string): Promise<void> {
  const main = page.getByRole('main');

  await page
    .getByRole('navigation', { name: 'Ana menü' })
    .getByRole('link', { name: 'Cariler' })
    .click();
  await page.getByRole('link', { name: 'Yeni Cari' }).click();
  await page.getByLabel(/Cari Adı \/ Unvanı/).fill(displayName);
  await page.getByLabel('Cari Türü').selectOption('Organization');
  await page.getByRole('checkbox', { name: role, exact: true }).check();
  await page.getByRole('button', { name: 'Kaydet' }).click();
  await expect(main.getByRole('heading', { level: 2, name: displayName })).toBeVisible();
}

async function signIn(page: Page, administratorEmail: string, administratorPassword: string) {
  await page.goto('/');

  await page.getByLabel('E-posta').fill(administratorEmail);
  await page.getByLabel('Parola').fill(administratorPassword);
  await page.getByRole('button', { name: 'Oturum aç' }).click();

  await expect(page.getByRole('navigation', { name: 'Ana menü' })).toBeVisible({
    timeout: 15_000,
  });
}
