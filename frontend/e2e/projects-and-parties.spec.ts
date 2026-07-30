import { expect, test, type Page } from '@playwright/test';

/**
 * The full authenticated journey, against the real API and a real PostgreSQL database.
 *
 * It needs the stack running, which is why it is not part of the default local `npm test`:
 *
 *   docker compose -f infrastructure/docker-compose.yml up -d
 *   dotnet run --project backend/src/ConstructionERP.Api
 *
 * and the bootstrap administrator's credentials in E2E_ADMIN_EMAIL / E2E_ADMIN_PASSWORD
 * (the same values configured through `dotnet user-secrets`). Credentials are never
 * committed (CLAUDE.md rule 13).
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();
const customerName = `E2E Customer ${suffix}`;
const projectCode = `E2E-${suffix}`;
const projectName = `E2E Riverside ${suffix}`;
const projectNameEdited = `E2E Riverside Edited ${suffix}`;

test.describe('projects and parties', () => {
  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('an administrator creates, edits, archives and restores a project', async ({ page }) => {
    await signIn(page, email!, password!);

    // A customer party first: a project can only reference a party that holds that role.
    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Cariler' })
      .click();
    await page.getByRole('link', { name: 'New party' }).click();

    await page.getByLabel('Display name').fill(customerName);
    await page.getByLabel('Kind').selectOption('Organization');
    await page.getByRole('checkbox', { name: 'Customer' }).check();
    await page.getByRole('button', { name: 'Save party' }).click();

    await expect(
      page.getByRole('heading', { level: 2, name: new RegExp(customerName) }),
    ).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Projeler' })
      .click();
    await page.getByRole('link', { name: 'Yeni Proje' }).click();

    await page.getByLabel(/Proje Kodu/).fill(projectCode);
    await page.getByLabel(/Proje Adı/).fill(projectName);
    await page.getByLabel('Müşteri').selectOption({ label: customerName });
    await page.getByRole('button', { name: 'Kaydet' }).click();

    // Scope to main: the sidebar also uses level-2 group headings (e.g. "Finans").
    const main = page.getByRole('main');
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(projectCode) }),
    ).toBeVisible();
    await expect(main.getByRole('link', { name: customerName })).toBeVisible();
    await expect(main.getByText('Proje Detayı')).toBeVisible();

    await main.getByRole('link', { name: 'Düzenle' }).click();
    await expect(main.getByRole('heading', { name: 'Projeyi Düzenle' })).toBeVisible();
    await page.getByLabel(/Proje Adı/).fill(projectNameEdited);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(
      main.getByRole('heading', { level: 2, name: new RegExp(projectNameEdited) }),
    ).toBeVisible();

    await main.getByRole('button', { name: 'Arşivle' }).click();
    await expect(
      page.getByText(/Bu proje arşivlenecek. Arşivlenen proje yeni işlemlerde kullanılamaz/),
    ).toBeVisible();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Arşivle' }).click();
    await expect(main.getByText('Arşivlendi').first()).toBeVisible();

    await main.getByRole('link', { name: 'Projelere dön' }).click();
    await page.getByLabel('Ara').fill(projectCode);
    await expect(main.getByRole('link', { name: projectCode })).toHaveCount(0);

    await page.getByLabel('Arşivlenenleri Göster').check();
    await expect(main.getByRole('link', { name: projectCode })).toBeVisible();
    await expect(main.getByRole('cell', { name: customerName })).toBeVisible();

    await main.getByRole('link', { name: projectCode }).click();
    await main.getByRole('button', { name: 'Geri Yükle' }).click();
    await expect(page.getByText('Bu proje yeniden aktif kullanıma açılacak.')).toBeVisible();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Geri Yükle' }).click();
    await expect(main.getByRole('link', { name: 'Düzenle' })).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Cariler' })
      .click();
    await page.getByLabel('Search').fill(customerName);
    await expect(page.getByRole('main').getByRole('link', { name: customerName })).toBeVisible();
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
