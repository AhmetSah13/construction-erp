import { expect, test, type Page } from '@playwright/test';

/**
 * Authenticated Projects + Cariler journey against the real API and PostgreSQL.
 *
 * Requires the local stack and E2E_ADMIN_EMAIL / E2E_ADMIN_PASSWORD.
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();
const customerName = `E2E Customer ${suffix}`;
const supplierName = `E2E Supplier ${suffix}`;
const supplierNameEdited = `E2E Supplier Edited ${suffix}`;
const projectCode = `E2E-${suffix}`;
const projectName = `E2E Riverside ${suffix}`;
const projectNameEdited = `E2E Riverside Edited ${suffix}`;

test.describe('projects and parties', () => {
  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('an administrator manages projects and cariler end to end', async ({ page }) => {
    await signIn(page, email!, password!);
    const main = page.getByRole('main');

    // --- Cariler: create a customer for the project association ---
    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Cariler' })
      .click();
    await page.getByRole('link', { name: 'Yeni Cari' }).click();

    await page.getByLabel(/Cari Adı \/ Unvanı/).fill(customerName);
    await page.getByLabel('Cari Türü').selectOption('Organization');
    await page.getByRole('checkbox', { name: 'Müşteri' }).check();
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByRole('heading', { level: 2, name: customerName })).toBeVisible();
    await expect(main.getByText('Cari Detayı')).toBeVisible();

    // --- Projeler: create, edit, archive, restore ---
    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Projeler' })
      .click();
    await page.getByRole('link', { name: 'Yeni Proje' }).click();

    await page.getByLabel(/Proje Kodu/).fill(projectCode);
    await page.getByLabel(/Proje Adı/).fill(projectName);
    await page.getByLabel('Müşteri').selectOption({ label: customerName });
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(projectCode) }),
    ).toBeVisible();
    await expect(main.getByRole('link', { name: customerName })).toBeVisible();

    await main.getByRole('link', { name: 'Düzenle' }).click();
    await expect(main.getByRole('heading', { name: 'Projeyi Düzenle' })).toBeVisible();
    await page.getByLabel(/Proje Adı/).fill(projectNameEdited);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(projectNameEdited) }),
    ).toBeVisible();

    await main.getByRole('button', { name: 'Arşivle' }).click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Arşivle' }).click();
    await expect(main.getByText('Arşivlendi').first()).toBeVisible();

    await main.getByRole('link', { name: 'Projelere dön' }).click();
    await page.getByLabel('Ara').fill(projectCode);
    await expect(main.getByRole('link', { name: projectCode })).toHaveCount(0);
    await page.getByLabel('Arşivlenenleri Göster').check();
    await expect(main.getByRole('link', { name: projectCode })).toBeVisible();

    await main.getByRole('link', { name: projectCode }).click();
    await main.getByRole('button', { name: 'Geri Yükle' }).click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Geri Yükle' }).click();
    await expect(main.getByRole('link', { name: 'Düzenle' })).toBeVisible();

    // --- Cariler: create supplier, edit, archive, restore, statement ---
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
    await expect(main.getByRole('heading', { name: 'Cari Ekstresi' })).toBeVisible();
    await expect(
      main.getByText('Pozitif bakiye, işletmenin bu cariye olan borcunu gösterir.'),
    ).toBeVisible();

    await main.getByRole('link', { name: 'Düzenle' }).click();
    await expect(main.getByRole('heading', { name: 'Cariyi Düzenle' })).toBeVisible();
    await page.getByLabel(/Cari Adı \/ Unvanı/).fill(supplierNameEdited);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(main.getByRole('heading', { level: 2, name: supplierNameEdited })).toBeVisible();

    await main.getByRole('button', { name: 'Arşivle' }).click();
    await expect(
      page.getByText(/Bu cari arşivlenecek. Yeni proje ve finans işlemlerinde kullanılamaz/),
    ).toBeVisible();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Arşivle' }).click();
    await expect(main.getByText('Arşivlendi').first()).toBeVisible();

    await main.getByRole('link', { name: 'Carilere dön' }).click();
    await page.getByLabel('Ara').fill(supplierNameEdited);
    await expect(main.getByRole('link', { name: supplierNameEdited })).toHaveCount(0);
    await page.getByLabel('Arşivlenenleri Göster').check();
    await expect(main.getByRole('link', { name: supplierNameEdited })).toBeVisible();

    await main.getByRole('link', { name: supplierNameEdited }).click();
    await main.getByRole('button', { name: 'Geri Yükle' }).click();
    await expect(page.getByText('Bu cari yeniden aktif kullanıma açılacak.')).toBeVisible();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Geri Yükle' }).click();
    await expect(main.getByRole('link', { name: 'Düzenle' })).toBeVisible();
    await expect(main.getByRole('heading', { name: 'Cari Ekstresi' })).toBeVisible();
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
