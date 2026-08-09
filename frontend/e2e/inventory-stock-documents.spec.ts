import { expect, test, type APIRequestContext, type Page } from '@playwright/test';

import { skipIfDemoStack } from './guard';

const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();

test.describe('inventory stock documents', () => {
  skipIfDemoStack();

  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('administrator posts opening stock and reverses a negative adjustment', async ({ page, request }) => {
    test.setTimeout(60_000);
    await signIn(page, email!, password!);
    await signInRequest(request, email!, password!);
    const main = page.getByRole('main');
    const masters = await createMasters(request);

    await page.goto('/inventory/opening-stock/new');
    await page.getByLabel('Ürün *').selectOption(masters.productId);
    await page.getByLabel('Depo *').selectOption(masters.warehouseId);
    await page.getByLabel('Miktar *').fill('10');
    await page.getByLabel('Birim Maliyet *').fill('25');
    await page.getByLabel('Açıklama *').fill(`Opening stock ${suffix}`);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(main.getByText('Açılış Stoku')).toBeVisible();
    await page.getByRole('button', { name: 'Post Et' }).click();
    await expect(main.getByText('Post Edildi')).toBeVisible();

    await page.goto('/inventory/adjustments/new');
    await page.getByLabel('Ürün *').selectOption(masters.productId);
    await page.getByLabel('Depo *').selectOption(masters.warehouseId);
    await page.getByLabel('Yön *').selectOption('Out');
    await page.getByLabel('Neden *').selectOption('Loss');
    await page.getByLabel('Miktar *').fill('3');
    await page.getByLabel('Açıklama *').fill(`Broken stock ${suffix}`);
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await expect(main.getByText('Stok Düzeltmesi')).toBeVisible();
    await page.getByRole('button', { name: 'Post Et' }).click();
    await expect(main.getByText('Post Edildi')).toBeVisible();
    await page.getByRole('button', { name: 'Ters Çevir' }).click();
    await expect(main.getByText('Ters Çevrildi')).toBeVisible();

    const onHand = await apiGet<Array<{ onHandQuantity: number }>>(
      request,
      `/api/inventory/stock/on-hand?productId=${masters.productId}&warehouseId=${masters.warehouseId}`,
    );
    expect(onHand[0]?.onHandQuantity).toBe(10);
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
  const unit = await apiPost<{ id: string }>(request, '/api/inventory/units-of-measure', {
    code: `E2E-U-${suffix}`.slice(0, 50),
    name: `E2E Unit ${suffix}`,
    quantityScale: 0,
  });
  const product = await apiPost<{ id: string }>(request, '/api/inventory/products', {
    code: `E2E-P-${suffix}`.slice(0, 50),
    name: `E2E Product ${suffix}`,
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

  return { productId: product.id, warehouseId: warehouse.id };
}

async function apiGet<T>(request: APIRequestContext, path: string): Promise<T> {
  const response = await request.get(path, { timeout: 10_000 });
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
    timeout: 10_000,
  });
  if (!response.ok()) {
    throw new Error(await response.text());
  }
  return (await response.json()) as T;
}
