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

// A distinct suffix per run, so re-running the flow does not collide with the unique project
// code left behind by the previous one. There is no hard delete to clean up with.
const suffix = Date.now().toString(36).toUpperCase();
const customerName = `E2E Customer ${suffix}`;
const projectCode = `E2E-${suffix}`;
const projectName = `E2E Riverside ${suffix}`;

test.describe('projects and parties', () => {
  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('an administrator creates a customer and a project for it', async ({ page }) => {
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
    await page.getByRole('link', { name: 'New project' }).click();

    await page.getByLabel('Code').fill(projectCode);
    await page.getByLabel('Name').fill(projectName);
    await page.getByLabel('Customer').selectOption({ label: customerName });
    await page.getByRole('button', { name: 'Save project' }).click();

    // The detail page proves the association survived the round trip to PostgreSQL.
    await expect(page.getByRole('heading', { level: 2 })).toContainText(projectCode);
    await expect(page.getByRole('link', { name: customerName })).toBeVisible();

    await page.getByRole('link', { name: 'Back to projects' }).click();
    await page.getByLabel('Search').fill(projectCode);
    await expect(page.getByRole('link', { name: projectCode })).toBeVisible();
    await expect(page.getByRole('cell', { name: customerName })).toBeVisible();

    await page
      .getByRole('navigation', { name: 'Ana menü' })
      .getByRole('link', { name: 'Cariler' })
      .click();
    await page.getByLabel('Search').fill(customerName);
    await expect(page.getByRole('link', { name: customerName })).toBeVisible();
  });
});

async function signIn(page: Page, administratorEmail: string, administratorPassword: string) {
  await page.goto('/');

  await page.getByLabel('E-posta').fill(administratorEmail);
  await page.getByLabel('Parola').fill(administratorPassword);
  await page.getByRole('button', { name: 'Oturum aç' }).click();

  await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible();
}
