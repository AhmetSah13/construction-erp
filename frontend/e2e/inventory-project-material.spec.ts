import { expect, test, type APIRequestContext, type Page } from '@playwright/test';

import { skipIfDemoStack } from './guard';
import { clickNavLink } from './menu';

/**
 * INV-06B critical journey: post a project material issue after valuation cutover,
 * partially return it, and confirm status + stock agree across UI and API.
 * Prerequisites match other inventory E2E specs: stack up, E2E_ADMIN_EMAIL /
 * E2E_ADMIN_PASSWORD set. On Windows App Control hosts, set PLAYWRIGHT_CHANNEL=msedge.
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();
const today = new Date().toISOString().slice(0, 10);

test.describe('inventory project material', () => {
  skipIfDemoStack();

  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('administrator issues to a project, partially returns, and stock reconciles', async ({
    page,
    request,
  }) => {
    test.setTimeout(120_000);
    await signIn(page, email!, password!);
    await signInRequest(request, email!, password!);
    const main = page.getByRole('main');
    const masters = await createMasters(request);
    await ensureValuationActivated(request);
    await postOpeningStock(request, masters, 10, 100);

    await page.goto('/inventory/project-material-issues/new');
    await page.getByLabel('Proje *').selectOption(masters.projectId);
    await page.getByLabel('Depo *').selectOption(masters.warehouseId);
    await page.getByLabel('Ürün *').selectOption(masters.productId);
    await page.getByLabel('Miktar *').fill('10');
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByText('Proje Malzeme Çıkışı Detayı')).toBeVisible({ timeout: 15_000 });
    const issueNumber = (await main.getByRole('heading', { level: 2 }).innerText()).trim();

    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'Çıkışı Kesinleştir' })
      .click();
    await expect(main.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();
    // 10 × ₺100 cutover/opening average = ₺1.000,00 frozen on the posted line.
    await expect(main.getByRole('cell', { name: '₺1.000,00' })).toBeVisible();

    // On-hand defaults omit zero rows; includeZero surfaces the depleted pair explicitly.
    const onHandAfterIssue = await apiGet<Array<{ onHandQuantity: number }>>(
      request,
      `/api/inventory/stock/on-hand?productId=${masters.productId}&warehouseId=${masters.warehouseId}&includeZero=true`,
    );
    expect(onHandAfterIssue[0]?.onHandQuantity).toBe(0);

    await page.getByRole('link', { name: 'Malzeme İade Et' }).click();
    await expect(main.getByText('Yeni Proje Malzeme İadesi')).toBeVisible();
    await expect(page.getByLabel('Malzeme Çıkışı *')).toHaveValue(/.+/);

    await expect(page.getByLabel('Çıkış Satırı *')).toBeVisible({ timeout: 15_000 });
    await page.getByLabel('Çıkış Satırı *').selectOption({ index: 1 });
    await page.getByLabel('Miktar *').fill('4');
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByText('Proje Malzeme İadesi Detayı')).toBeVisible({ timeout: 15_000 });
    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'İadeyi Kesinleştir' })
      .click();
    await expect(main.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();
    await expect(main.getByRole('cell', { name: '₺400,00' })).toBeVisible();

    const onHandAfterReturn = await apiGet<Array<{ onHandQuantity: number }>>(
      request,
      `/api/inventory/stock/on-hand?productId=${masters.productId}&warehouseId=${masters.warehouseId}`,
    );
    expect(onHandAfterReturn[0]?.onHandQuantity).toBe(4);

    await clickNavLink(page, 'Projeye Malzeme Çıkışı');
    await page.getByRole('link', { name: issueNumber }).click();
    await expect(main.getByText('Proje Malzeme Çıkışı Detayı')).toBeVisible();
    // Remaining returnable after returning 4 of 10 issued units (UoM is E2E-created).
    await expect(main.getByRole('cell', { name: /^6 / })).toBeVisible();
  });
});

async function signIn(page: Page, administratorEmail: string, administratorPassword: string) {
  await page.goto('/');
  await page.getByLabel('E-posta').fill(administratorEmail);
  await page.getByLabel('Parola').fill(administratorPassword);
  await page.getByRole('button', { name: /Oturum/ }).click();
  await expect(page.getByRole('navigation', { name: /Ana/ })).toBeVisible({
    timeout: 15_000,
  });
}

async function signInRequest(
  request: APIRequestContext,
  administratorEmail: string,
  administratorPassword: string,
) {
  await apiPost(request, '/api/auth/sign-in', {
    email: administratorEmail,
    password: administratorPassword,
    rememberMe: false,
  });
}

async function createMasters(request: APIRequestContext) {
  const localSuffix = `${suffix}${Math.random().toString(36).slice(2, 6)}`.toUpperCase();
  const unit = await apiPost<{ id: string }>(request, '/api/inventory/units-of-measure', {
    code: `PM-U-${localSuffix}`.slice(0, 20),
    name: `PM Unit ${localSuffix}`,
    quantityScale: 0,
  });
  const product = await apiPost<{ id: string }>(request, '/api/inventory/products', {
    code: `PM-CEM-${localSuffix}`.slice(0, 50),
    name: `PM Cement ${localSuffix}`,
    baseUnitOfMeasureId: unit.id,
    barcode: null,
  });
  const warehouses = await apiGet<{ items: Array<{ id: string; code: string }> }>(
    request,
    '/api/inventory/warehouses?pageSize=100',
  );
  const warehouse =
    warehouses.items.find((item) => item.code === 'ANA-DEPO') ?? warehouses.items[0];
  if (warehouse === undefined) {
    throw new Error('No active warehouse exists for the E2E flow.');
  }

  const project = await apiPost<{ id: string; code: string }>(request, '/api/projects', {
    code: `PM-P-${localSuffix}`.slice(0, 50),
    name: `PM Project ${localSuffix}`,
    customerPartyId: null,
    location: null,
    startDate: null,
    expectedEndDate: null,
    status: 'Active',
  });

  return {
    productId: product.id,
    warehouseId: warehouse.id,
    projectId: project.id,
  };
}

async function ensureValuationActivated(request: APIRequestContext) {
  const status = await apiGet<{ isActivated: boolean }>(
    request,
    '/api/inventory/stock-valuation-openings/status',
  );
  if (status.isActivated) {
    return;
  }

  let coverage = await apiGet<
    Array<{
      productId: string;
      warehouseId: string;
      onHandQuantity: number;
      suggestedUnitCost: number | null;
    }>
  >(request, '/api/inventory/stock-valuation-openings/coverage');

  let lines = coverage
    .filter((row) => row.onHandQuantity !== 0)
    .map((row) => ({
      productId: row.productId,
      warehouseId: row.warehouseId,
      openingUnitCost: row.suggestedUnitCost !== null && row.suggestedUnitCost > 0
        ? row.suggestedUnitCost
        : 1,
    }));

  // Fresh isolated E2E DBs have no prior stock; the demo used to hide this. Seed a
  // throwaway position so cutover can run before the test posts its own opening stock.
  if (lines.length === 0) {
    const seed = await createMasters(request);
    await postOpeningStock(request, seed, 1, 1);
    coverage = await apiGet(request, '/api/inventory/stock-valuation-openings/coverage');
    lines = coverage
      .filter((row) => row.onHandQuantity !== 0)
      .map((row) => ({
        productId: row.productId,
        warehouseId: row.warehouseId,
        openingUnitCost: row.suggestedUnitCost !== null && row.suggestedUnitCost > 0
          ? row.suggestedUnitCost
          : 1,
      }));
  }

  if (lines.length === 0) {
    throw new Error('E2E valuation cutover needs at least one on-hand stock row.');
  }

  const opening = await apiPost<{ id: string }>(request, '/api/inventory/stock-valuation-openings', {
    documentDate: today,
    note: `E2E cutover ${suffix}`,
    lines,
  });
  await apiPost(request, `/api/inventory/stock-valuation-openings/${opening.id}/post`, {});
}

async function postOpeningStock(
  request: APIRequestContext,
  masters: { productId: string; warehouseId: string },
  quantity: number,
  unitCost: number,
) {
  const draft = await apiPost<{ id: string }>(request, '/api/inventory/opening-stock-documents', {
    documentDate: today,
    reasonCode: 'OpeningBalance',
    note: `E2E opening ${suffix}`,
    lines: [
      {
        productId: masters.productId,
        warehouseId: masters.warehouseId,
        quantity,
        direction: 'In',
        unitCost,
      },
    ],
  });
  await apiPost(request, `/api/inventory/opening-stock-documents/${draft.id}/post`, {});
}

async function apiGet<T>(request: APIRequestContext, path: string): Promise<T> {
  const response = await request.get(path, { timeout: 15_000 });
  if (!response.ok()) {
    throw new Error(await response.text());
  }
  return (await response.json()) as T;
}

async function apiPost<T>(
  request: APIRequestContext,
  path: string,
  body: unknown,
): Promise<T> {
  const tokenResponse = await request.get('/api/auth/csrf', { timeout: 10_000 });
  const token = (await tokenResponse.json()) as { token: string };
  const response = await request.post(path, {
    data: body,
    headers: { 'X-CSRF-TOKEN': token.token },
    timeout: 15_000,
  });
  if (!response.ok()) {
    throw new Error(await response.text());
  }
  if (response.status() === 204) {
    return undefined as T;
  }
  const text = await response.text();
  return text === '' ? (undefined as T) : (JSON.parse(text) as T);
}
