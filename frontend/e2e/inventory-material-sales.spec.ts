import { expect, test, type APIRequestContext, type Page } from '@playwright/test';

import { skipIfDemoStack } from './guard';
import { clickNavLink } from './menu';

/**
 * INV-07 critical journey: post a credit material sale after valuation cutover, partially
 * return it, and confirm status + stock + remaining returnable quantity agree across UI and
 * API. Prerequisites match other inventory E2E specs: stack up, E2E_ADMIN_EMAIL /
 * E2E_ADMIN_PASSWORD set. On Windows App Control hosts, set PLAYWRIGHT_CHANNEL=msedge.
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();
const today = new Date().toISOString().slice(0, 10);

test.describe('inventory material sales', () => {
  skipIfDemoStack();

  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('administrator sells to a customer on credit, partially returns, and stock reconciles', async ({
    page,
    request,
  }) => {
    test.setTimeout(120_000);
    await signIn(page, email!, password!);
    await signInRequest(request, email!, password!);
    const main = page.getByRole('main');
    const masters = await createMasters(request);
    await ensureValuationActivated(request);
    await postOpeningStock(request, masters, 10, 60);

    await page.goto('/inventory/material-sales/new');
    await page.getByLabel('Müşteri *').selectOption({ label: masters.customerName });
    await page.getByLabel('Depo *').selectOption(masters.warehouseId);
    await page.getByLabel('Ürün *').selectOption(masters.productId);
    await page.getByLabel('Miktar *').fill('10');
    await page.getByLabel('Birim Fiyat *').fill('90');
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByText('Malzeme Satışı Detayı')).toBeVisible({ timeout: 15_000 });
    const saleNumber = (await main.getByRole('heading', { level: 2 }).innerText()).trim();

    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Satışı Kesinleştir' }).click();
    await expect(main.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();
    // 10 x 90 = 900,00 sale total on the posted line.
    await expect(main.getByRole('cell', { name: '₺900,00' })).toBeVisible();
    // Cost of goods sold: 10 x opening cost 60 = 600,00.
    await expect(main.getByRole('cell', { name: '₺600,00' })).toBeVisible();

    const onHandAfterSale = await apiGet<Array<{ onHandQuantity: number }>>(
      request,
      `/api/inventory/stock/on-hand?productId=${masters.productId}&warehouseId=${masters.warehouseId}&includeZero=true`,
    );
    expect(onHandAfterSale[0]?.onHandQuantity).toBe(0);

    await page.getByRole('link', { name: 'Müşteri İadesi Oluştur' }).click();
    await expect(main.getByText('Yeni Müşteri İadesi')).toBeVisible();
    await expect(page.getByLabel('Malzeme Satışı *')).toHaveValue(/.+/);

    await expect(page.getByLabel('Satış Satırı *')).toBeVisible({ timeout: 15_000 });
    await page.getByLabel('Satış Satırı *').selectOption({ index: 1 });
    await page.getByLabel('Miktar *').fill('4');
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByText('Müşteri İadesi Detayı')).toBeVisible({ timeout: 15_000 });
    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'İadeyi Kesinleştir' }).click();
    await expect(main.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();
    // 4 x 90 = 360,00 receivable credit; 4 x 60 = 240,00 stock value recovered.
    await expect(main.getByRole('cell', { name: '₺360,00' })).toBeVisible();
    await expect(main.getByRole('cell', { name: '₺240,00' })).toBeVisible();

    const onHandAfterReturn = await apiGet<Array<{ onHandQuantity: number }>>(
      request,
      `/api/inventory/stock/on-hand?productId=${masters.productId}&warehouseId=${masters.warehouseId}`,
    );
    expect(onHandAfterReturn[0]?.onHandQuantity).toBe(4);

    await clickNavLink(page, 'Malzeme Satışları');
    await page.getByRole('link', { name: saleNumber }).click();
    await expect(main.getByText('Malzeme Satışı Detayı')).toBeVisible();
    // Remaining returnable after returning 4 of 10 sold units.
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
    code: `MS-U-${localSuffix}`.slice(0, 20),
    name: `MS Unit ${localSuffix}`,
    quantityScale: 0,
  });
  const product = await apiPost<{ id: string }>(request, '/api/inventory/products', {
    code: `MS-CEM-${localSuffix}`.slice(0, 50),
    name: `MS Cement ${localSuffix}`,
    baseUnitOfMeasureId: unit.id,
    barcode: null,
  });
  const warehouses = await apiGet<{ items: Array<{ id: string; code: string }> }>(
    request,
    '/api/inventory/warehouses?pageSize=100',
  );
  const warehouse = warehouses.items.find((item) => item.code === 'ANA-DEPO') ?? warehouses.items[0];
  if (warehouse === undefined) {
    throw new Error('No active warehouse exists for the E2E flow.');
  }

  const customerName = `MS Customer ${localSuffix}`;
  await apiPost(request, '/api/parties', {
    displayName: customerName,
    kind: 'Organization',
    roles: ['Customer'],
  });

  return {
    productId: product.id,
    warehouseId: warehouse.id,
    customerName,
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
      openingUnitCost:
        row.suggestedUnitCost !== null && row.suggestedUnitCost > 0 ? row.suggestedUnitCost : 1,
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
        openingUnitCost:
          row.suggestedUnitCost !== null && row.suggestedUnitCost > 0 ? row.suggestedUnitCost : 1,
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

async function apiPost<T>(request: APIRequestContext, path: string, body: unknown): Promise<T> {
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
