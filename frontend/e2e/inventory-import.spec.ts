import { expect, test, type APIRequestContext, type Page } from '@playwright/test';

import { skipIfDemoStack } from './guard';

/**
 * INV-08 critical journey: upload a product CSV, preview it (no write), commit it, then repeat
 * the exact same upload and confirm it is recognised as already imported rather than duplicated.
 * Same shape for the opening-stock template, which additionally posts one stock document.
 * Prerequisites match the other inventory E2E specs: stack up, E2E_ADMIN_EMAIL /
 * E2E_ADMIN_PASSWORD set. On Windows App Control hosts, set PLAYWRIGHT_CHANNEL=msedge.
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();
const today = new Date().toISOString().slice(0, 10);

test.describe('inventory import', () => {
  skipIfDemoStack();

  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('product CSV previews, commits, and a repeat upload does not duplicate', async ({
    page,
    request,
  }) => {
    test.setTimeout(60_000);
    await signIn(page, email!, password!);
    await signInRequest(request, email!, password!);
    const unit = await createUnit(request);
    const main = page.getByRole('main');
    const productCode = `IMP-P-${suffix}`;
    const csv = `Code,Name,UnitCode,Barcode\n${productCode},Import Test Product,${unit.code},\n`;

    await page.goto('/inventory/import');
    const productPreviewButton = page.getByRole('button', { name: 'Önizle' }).first();
    const productCommitButton = page.getByRole('button', { name: 'İçe Aktar', exact: true });

    await page
      .locator('#product-import-file')
      .setInputFiles({ name: 'products.csv', mimeType: 'text/csv', buffer: Buffer.from(csv) });
    await productPreviewButton.click();
    await expect(main.getByRole('cell', { name: productCode })).toBeVisible({ timeout: 15_000 });
    await expect(main.getByText('Yeni').first()).toBeVisible();

    await expect(productCommitButton).toBeEnabled();
    await productCommitButton.click();
    await expect(main.getByText(/yeni ürün oluşturuldu/)).toBeVisible({ timeout: 15_000 });

    // Re-upload the identical file: the second commit must not create a second product.
    await page
      .locator('#product-import-file')
      .setInputFiles({ name: 'products.csv', mimeType: 'text/csv', buffer: Buffer.from(csv) });
    await productPreviewButton.click();
    await expect(main.getByRole('cell', { name: productCode })).toBeVisible({ timeout: 15_000 });
    await productCommitButton.click();
    await expect(main.getByText('Zaten içe aktarılmış')).toBeVisible({ timeout: 15_000 });

    const products = await apiGet<{ items: Array<{ code: string }> }>(
      request,
      `/api/inventory/products?search=${encodeURIComponent(productCode)}`,
    );
    expect(products.items.filter((item) => item.code === productCode)).toHaveLength(1);
  });

  test('opening-stock CSV previews, posts one document, and a repeat upload does not duplicate it', async ({
    page,
    request,
  }) => {
    test.setTimeout(60_000);
    await signIn(page, email!, password!);
    await signInRequest(request, email!, password!);
    const unit = await createUnit(request);
    const productCode = `IMP-OS-${suffix}`;
    const product = await apiPostRequest<{ id: string; code: string }>(request, '/api/inventory/products', {
      code: productCode,
      name: 'Import Opening Stock Product',
      baseUnitOfMeasureId: unit.id,
      barcode: null,
    });
    const main = page.getByRole('main');
    const csv = `ProductCode,WarehouseCode,Quantity,UnitCost\n${product.code},,12,33.75\n`;

    await page.goto('/inventory/import');
    const openingPreviewButton = page.getByRole('button', { name: 'Önizle' }).last();
    const openingCommitButton = page.getByRole('button', { name: 'İçe Aktar ve Post Et' });

    await page
      .locator('#opening-stock-import-file')
      .setInputFiles({ name: 'opening.csv', mimeType: 'text/csv', buffer: Buffer.from(csv) });
    await page.getByLabel('Açılış Tarihi').fill(today);
    await openingPreviewButton.click();
    await expect(main.getByRole('cell', { name: product.code })).toBeVisible({ timeout: 15_000 });

    await page.getByLabel('Not').fill(`E2E opening import ${suffix}`);
    await expect(openingCommitButton).toBeEnabled();
    await openingCommitButton.click();
    await expect(main.getByText(/post edildi/).first()).toBeVisible({ timeout: 15_000 });
    const documentNumber = (await main.getByText(/^\d+ satır/).innerText()).match(/'([^']+)'/)?.[1];
    expect(documentNumber).toBeTruthy();

    // Re-upload the identical file: the second commit must not post a second document.
    await page
      .locator('#opening-stock-import-file')
      .setInputFiles({ name: 'opening.csv', mimeType: 'text/csv', buffer: Buffer.from(csv) });
    await openingPreviewButton.click();
    await expect(main.getByRole('cell', { name: product.code })).toBeVisible({ timeout: 15_000 });
    await openingCommitButton.click();
    await expect(main.getByText('Zaten içe aktarılmış')).toBeVisible({ timeout: 15_000 });
    await expect(main.getByText(new RegExp(documentNumber!))).toBeVisible();

    const onHand = await apiGet<Array<{ onHandQuantity: number }>>(
      request,
      `/api/inventory/stock/on-hand?productId=${product.id}&includeZero=true`,
    );
    expect(onHand[0]?.onHandQuantity).toBe(12);
  });
});

async function signIn(page: Page, administratorEmail: string, administratorPassword: string) {
  await page.goto('/');
  await page.getByLabel('E-posta').fill(administratorEmail);
  await page.getByLabel('Parola').fill(administratorPassword);
  await page.getByRole('button', { name: /Oturum/ }).click();
  await expect(page.getByRole('navigation', { name: /Ana/ })).toBeVisible({ timeout: 15_000 });
}

async function signInRequest(
  request: APIRequestContext,
  administratorEmail: string,
  administratorPassword: string,
) {
  await apiPostRequest(request, '/api/auth/sign-in', {
    email: administratorEmail,
    password: administratorPassword,
    rememberMe: false,
  });
}

async function createUnit(request: APIRequestContext) {
  // UoM codes are max 20; include a short salt so sibling tests in this file never collide.
  const unitCode = `IU${suffix}${Math.random().toString(36).slice(2, 6)}`.slice(0, 20).toUpperCase();
  return apiPostRequest<{ id: string; code: string }>(request, '/api/inventory/units-of-measure', {
    code: unitCode,
    name: `Import Unit ${unitCode}`,
    quantityScale: 0,
  });
}

async function apiGet<T>(request: APIRequestContext, path: string): Promise<T> {
  const response = await request.get(path, { timeout: 15_000 });
  if (!response.ok()) {
    throw new Error(await response.text());
  }
  return (await response.json()) as T;
}

async function apiPostRequest<T>(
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
  return (await response.json()) as T;
}
