import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError, apiGet, apiPost, resetAntiforgeryToken } from './http';

function jsonResponse(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

const fetchMock = vi.fn<typeof fetch>();

function requestOf(call: number): { url: string; init: RequestInit } {
  const [url, init] = fetchMock.mock.calls[call] as [string, RequestInit];

  return { url, init };
}

function headerOf(init: RequestInit, name: string): string | undefined {
  return (init.headers as Record<string, string>)[name];
}

describe('http client', () => {
  beforeEach(() => {
    fetchMock.mockReset();
    resetAntiforgeryToken();
    vi.stubGlobal('fetch', fetchMock);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('sends cookies and no antiforgery token on safe requests', async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse(200, { email: 'admin@construction-erp.test' }));

    await apiGet('/api/auth/me');

    const { url, init } = requestOf(0);

    expect(url).toBe('/api/auth/me');
    expect(init.credentials).toBe('include');
    expect(headerOf(init, 'X-CSRF-TOKEN')).toBeUndefined();
  });

  it('fetches an antiforgery token and sends it in the header on unsafe requests', async () => {
    fetchMock
      .mockResolvedValueOnce(jsonResponse(200, { token: 'token-1', headerName: 'X-CSRF-TOKEN' }))
      .mockResolvedValueOnce(jsonResponse(200, { id: '1' }));

    await apiPost('/api/auth/sign-in', { email: 'a@b.c', password: 'x' });

    expect(requestOf(0).url).toBe('/api/auth/csrf');

    const { init } = requestOf(1);

    expect(init.method).toBe('POST');
    expect(init.credentials).toBe('include');
    expect(headerOf(init, 'X-CSRF-TOKEN')).toBe('token-1');
  });

  it('refreshes the token and retries once when the server rejects it', async () => {
    fetchMock
      .mockResolvedValueOnce(jsonResponse(200, { token: 'stale', headerName: 'X-CSRF-TOKEN' }))
      .mockResolvedValueOnce(jsonResponse(400, { title: 'Invalid antiforgery token.' }))
      .mockResolvedValueOnce(jsonResponse(200, { token: 'fresh', headerName: 'X-CSRF-TOKEN' }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }));

    await apiPost('/api/auth/sign-out');

    expect(fetchMock).toHaveBeenCalledTimes(4);
    expect(headerOf(requestOf(1).init, 'X-CSRF-TOKEN')).toBe('stale');
    expect(headerOf(requestOf(3).init, 'X-CSRF-TOKEN')).toBe('fresh');
  });

  it('does not retry a request the server rejected for another reason', async () => {
    fetchMock
      .mockResolvedValueOnce(jsonResponse(200, { token: 'token-1', headerName: 'X-CSRF-TOKEN' }))
      .mockResolvedValueOnce(
        jsonResponse(401, {
          title: 'Invalid credentials.',
          detail: 'The email address or password is incorrect.',
        }),
      );

    const error = await apiPost('/api/auth/sign-in', {}).catch((caught: unknown) => caught);

    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(401);
    expect((error as ApiError).message).toBe('The email address or password is incorrect.');
  });

  it('exposes server validation errors', async () => {
    fetchMock
      .mockResolvedValueOnce(jsonResponse(200, { token: 'token-1', headerName: 'X-CSRF-TOKEN' }))
      .mockResolvedValueOnce(
        jsonResponse(400, {
          title: 'One or more validation errors occurred.',
          errors: { email: ['Email is required.'] },
        }),
      );

    const error = (await apiPost('/api/auth/sign-in', {}).catch(
      (caught: unknown) => caught,
    )) as ApiError;

    expect(error.validationErrors).toEqual({ email: ['Email is required.'] });
  });

  it('reuses the cached antiforgery token across requests', async () => {
    fetchMock
      .mockResolvedValueOnce(jsonResponse(200, { token: 'token-1', headerName: 'X-CSRF-TOKEN' }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }));

    await apiPost('/api/auth/sign-out');
    await apiPost('/api/auth/sign-out');

    expect(fetchMock).toHaveBeenCalledTimes(3);
  });
});
