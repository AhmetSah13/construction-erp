import { expect, test, type APIRequestContext } from '@playwright/test';

import { skipIfDemoStack } from './guard';

/**
 * Real-time notification smoke check: one administrator has the app open; a goods receipt is
 * created and posted through the API from a second, independent session. The page must show the
 * toast without any reload. Needs the isolated stack (RabbitMQ and the SignalR hub are part of
 * it) and E2E_ADMIN_EMAIL / E2E_ADMIN_PASSWORD.
 */
const email = process.env.E2E_ADMIN_EMAIL;
const password = process.env.E2E_ADMIN_PASSWORD;

const suffix = Date.now().toString(36).toUpperCase();

test.describe('real-time notifications', () => {
  skipIfDemoStack();

  test.skip(
    email === undefined || password === undefined,
    'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run the authenticated flow.',
  );

  test('a posted goods receipt shows a toast in an already open session', async ({
    page,
    request,
  }) => {
    test.setTimeout(90_000);

    const socketOpened = page.waitForEvent('websocket', {
      predicate: (socket) => socket.url().includes('/hubs/notifications'),
      timeout: 30_000,
    });

    await page.goto('/');
    await page.getByLabel('E-posta').fill(email!);
    await page.getByLabel('Parola').fill(password!);
    await page.getByRole('button', { name: /Oturum/ }).click();
    await expect(page.getByRole('navigation', { name: /Ana/ })).toBeVisible({ timeout: 15_000 });
    await socketOpened;
    // Let the hub handshake finish; an event published before it would have no listener.
    await page.waitForTimeout(1_000);

    await apiPost(request, '/api/auth/sign-in', { email: email!, password: password!, rememberMe: false });
    const receipt = await createAndPostReceipt(request);

    const toast = page.getByRole('status').filter({ hasText: 'Mal kabulü post edildi' });
    await expect(toast).toBeVisible({ timeout: 20_000 });
    await expect(toast.getByRole('link', { name: receipt.receiptNumber })).toBeVisible();
  });
});

async function createAndPostReceipt(request: APIRequestContext) {
  const unit = await apiPost<{ id: string }>(request, '/api/inventory/units-of-measure', {
    code: `NTF-U-${suffix}`.slice(0, 50),
    name: `Notify Unit ${suffix}`,
    quantityScale: 0,
  });
  const product = await apiPost<{ id: string }>(request, '/api/inventory/products', {
    code: `NTF-${suffix}`.slice(0, 50),
    name: `Notify Product ${suffix}`,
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
  const supplier = await apiPost<{ id: string }>(request, '/api/parties', {
    displayName: `Notify Supplier ${suffix}`,
    kind: 'Organization',
    roles: ['Supplier'],
  });

  const draft = await apiPost<{ id: string }>(request, '/api/inventory/goods-receipts', {
    supplierPartyId: supplier.id,
    warehouseId: warehouse.id,
    receiptDate: new Date().toISOString().slice(0, 10),
    currency: 'TRY',
    lines: [{ productId: product.id, quantity: 5, unitPrice: 10 }],
  });
  return await apiPost<{ id: string; receiptNumber: string }>(
    request,
    `/api/inventory/goods-receipts/${draft.id}/post`,
    undefined,
  );
}

async function apiGet<T>(request: APIRequestContext, path: string): Promise<T> {
  const response = await request.get(path, { timeout: 10_000 });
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
    timeout: 10_000,
  });
  if (!response.ok()) {
    throw new Error(await response.text());
  }
  return (await response.json()) as T;
}
