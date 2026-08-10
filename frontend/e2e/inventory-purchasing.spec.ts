import { expect, test, type APIRequestContext, type Page } from '@playwright/test';

import { skipIfDemoStack } from './guard';
import { clickNavLink } from './menu';

/**
 * INV-05D critical journey: post a goods receipt, partially return it to the
 * supplier, and confirm status, stock and settlement-credit effects agree
 * across the UI and the authoritative API. Prerequisites match
 * e2e/inventory-stock-documents.spec.ts: stack up, E2E_ADMIN_EMAIL /
 * E2E_ADMIN_PASSWORD set. On Windows App Control hosts, set
 * PLAYWRIGHT_CHANNEL=msedge.
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();

test.describe('inventory purchasing', () => {
  skipIfDemoStack();

  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('administrator posts a goods receipt, partially returns it, and settlement reconciles', async ({
    page,
    request,
  }) => {
    test.setTimeout(90_000);
    await signIn(page, email!, password!);
    await signInRequest(request, email!, password!);
    const main = page.getByRole('main');
    const masters = await createMasters(request);

    await page.goto('/inventory/goods-receipts/new');
    await page.getByLabel('Tedarikçi *').selectOption({ label: masters.supplierName });
    await page.getByLabel('Depo *').selectOption(masters.warehouseId);
    await page.getByLabel('Ürün *').selectOption(masters.productId);
    await page.getByLabel('Miktar *').fill('10');
    await page.getByLabel('Birim Fiyat *').fill('100');
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByText('Mal Girişi Detayı')).toBeVisible({ timeout: 15_000 });
    const receiptNumber = (await main.getByRole('heading', { level: 2 }).innerText()).trim();

    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'Mal Girişini Kesinleştir' })
      .click();
    await expect(main.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();

    const onHandAfterReceipt = await apiGet<Array<{ onHandQuantity: number }>>(
      request,
      `/api/inventory/stock/on-hand?productId=${masters.productId}&warehouseId=${masters.warehouseId}`,
    );
    expect(onHandAfterReceipt[0]?.onHandQuantity).toBe(10);

    await page.getByRole('link', { name: 'Tedarikçiye İade' }).click();
    await expect(main.getByText('Yeni Tedarikçi İadesi')).toBeVisible();
    await expect(page.getByLabel('Mal Girişi *')).not.toHaveValue('');

    await expect(page.getByLabel('Mal Girişi Satırı *')).toBeVisible({ timeout: 15_000 });
    // Single-line receipt: option index 0 is the empty placeholder, index 1 is the receipt line.
    await page.getByLabel('Mal Girişi Satırı *').selectOption({ index: 1 });
    await page.getByLabel('Miktar *').fill('4');
    await page.getByRole('button', { name: 'Kaydet' }).click();

    await expect(main.getByText('Tedarikçi İadesi Detayı')).toBeVisible({ timeout: 15_000 });
    await page.getByRole('button', { name: 'Kesinleştir' }).click();
    await page
      .getByRole('alertdialog')
      .getByRole('button', { name: 'İadeyi Kesinleştir' })
      .click();
    await expect(main.getByText('Kesinleşti', { exact: true }).first()).toBeVisible();
    // 4 units at 100 TRY/unit, exact — no rounding residual on a single full-price line.
    // Total appears both in the summary dl and the line table; assert the line cell.
    await expect(main.getByRole('cell', { name: '₺400,00' })).toBeVisible();

    const onHandAfterReturn = await apiGet<Array<{ onHandQuantity: number }>>(
      request,
      `/api/inventory/stock/on-hand?productId=${masters.productId}&warehouseId=${masters.warehouseId}`,
    );
    expect(onHandAfterReturn[0]?.onHandQuantity).toBe(6);

    // Back through the module the way a reader gets there: the workspace first,
    // then the list it links to (UX-02).
    await clickNavLink(page, 'Satın Alma');
    await expect(page).toHaveURL(/\/purchasing$/u);
    await expect(main.getByRole('heading', { level: 2, name: 'Satın Alma' })).toBeVisible();
    await main.getByRole('link', { name: 'Tümünü gör' }).first().click();
    await expect(page).toHaveURL(/\/inventory\/goods-receipts$/u);

    await page.getByRole('link', { name: receiptNumber }).click();
    await expect(main.getByRole('heading', { name: 'Ödeme Özeti' })).toBeVisible({
      timeout: 15_000,
    });
    await expect(main.getByText('İade Kredisi')).toBeVisible();
    await expect(
      main.locator('[data-settlement-summary] dt:text-is("İade Kredisi") + dd'),
    ).toHaveText('₺400,00');
    await expect(
      main.locator('[data-settlement-summary] dt:text-is("Kalan Borç") + dd'),
    ).toHaveText('₺600,00');

    // The one accented action on an unpaid purchase, and the payable it names.
    const pay = main.getByRole('link', { name: 'Ödeme Kaydet' });
    await expect(pay).toBeVisible();
    await pay.click();
    await expect(page).toHaveURL(/\/payments\/new\?expenseId=/u);
    await expect(page.getByLabel('Ödenecek borç *')).not.toHaveValue('');

    // "İptal" and the back link agree: both return to the receipt this started from.
    await expect(page.getByRole('link', { name: 'Mal girişi detayına dön' })).toBeVisible();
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
    code: `CEM-E2E-${suffix}`.slice(0, 50),
    name: `E2E Cement ${suffix}`,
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

  const supplierName = `E2E Supplier ${suffix}`;
  await apiPost(request, '/api/parties', {
    displayName: supplierName,
    kind: 'Organization',
    roles: ['Supplier'],
  });

  return {
    productId: product.id,
    warehouseId: warehouse.id,
    supplierName,
  };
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
