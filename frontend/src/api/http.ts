/**
 * The single place the browser talks to the API.
 *
 * Requests are same-origin and always send cookies: the session lives in an HttpOnly cookie
 * that JavaScript cannot read, so there is no token in localStorage and nothing to attach by
 * hand. Unsafe requests carry the antiforgery request token in a header.
 */

/** Empty by default: Vite proxies /api in development and Nginx serves both in production. */
const API_BASE_URL: string = import.meta.env.VITE_API_BASE_URL ?? '';

const ANTIFORGERY_HEADER = 'X-CSRF-TOKEN';

/** Matches the problem title the API returns when the antiforgery token is missing or stale. */
const ANTIFORGERY_PROBLEM_TITLE = 'Invalid antiforgery token.';

export interface ValidationErrors {
  readonly [field: string]: readonly string[];
}

/** A non-2xx API response, carrying the RFC 9457 problem details the server sent. */
export class ApiError extends Error {
  readonly status: number;
  readonly validationErrors: ValidationErrors | null;

  constructor(status: number, message: string, validationErrors: ValidationErrors | null = null) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.validationErrors = validationErrors;
  }
}

interface ProblemDocument {
  readonly title?: string;
  readonly detail?: string;
  readonly errors?: ValidationErrors;
}

/**
 * The request token is bound to the signed-in principal, so it stops being valid when the
 * authenticated identity changes. It is cached until something invalidates it.
 */
let cachedAntiforgeryToken: string | null = null;

/** Forces the next unsafe request to fetch a new antiforgery token. */
export function resetAntiforgeryToken(): void {
  cachedAntiforgeryToken = null;
}

async function getAntiforgeryToken(): Promise<string> {
  if (cachedAntiforgeryToken !== null) {
    return cachedAntiforgeryToken;
  }

  const response = await fetch(`${API_BASE_URL}/api/auth/csrf`, {
    method: 'GET',
    credentials: 'include',
    headers: { Accept: 'application/json' },
  });

  if (!response.ok) {
    throw new ApiError(response.status, 'Could not reach the server. Please try again.');
  }

  const body = (await response.json()) as { token: string };

  cachedAntiforgeryToken = body.token;

  return body.token;
}

async function readProblem(response: Response): Promise<ProblemDocument> {
  try {
    return (await response.json()) as ProblemDocument;
  } catch {
    return {};
  }
}

function toApiError(status: number, problem: ProblemDocument): ApiError {
  const message = problem.detail ?? problem.title ?? 'Something went wrong. Please try again.';

  return new ApiError(status, message, problem.errors ?? null);
}

async function parseBody<T>(response: Response): Promise<T> {
  if (response.status === 204 || response.headers.get('Content-Length') === '0') {
    return undefined as T;
  }

  return (await response.json()) as T;
}

function send(
  method: string,
  path: string,
  body: unknown,
  antiforgeryToken: string | null,
): Promise<Response> {
  const headers: Record<string, string> = { Accept: 'application/json' };

  if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  if (antiforgeryToken !== null) {
    headers[ANTIFORGERY_HEADER] = antiforgeryToken;
  }

  return fetch(`${API_BASE_URL}${path}`, {
    method,
    credentials: 'include',
    headers,
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
  });
}

/**
 * Builds a query string, leaving out anything the caller did not set. An omitted parameter
 * and an explicitly empty one mean different things to the API, so `undefined`, `null` and
 * `''` are all dropped rather than sent.
 */
export function toQueryString(
  params: Record<string, string | number | boolean | undefined>,
): string {
  const search = new URLSearchParams();

  for (const [key, value] of Object.entries(params)) {
    if (value === undefined || value === null || value === '') {
      continue;
    }

    search.set(key, String(value));
  }

  const query = search.toString();

  return query === '' ? '' : `?${query}`;
}

export async function apiGet<T>(path: string): Promise<T> {
  const response = await send('GET', path, undefined, null);

  if (!response.ok) {
    throw toApiError(response.status, await readProblem(response));
  }

  return parseBody<T>(response);
}

/**
 * Sends a state-changing request. If the server rejects the antiforgery token — the cached one
 * was issued for a different principal, or the server restarted — a fresh token is fetched and
 * the request is retried exactly once.
 */
export async function apiPost<T>(path: string, body?: unknown): Promise<T> {
  return sendUnsafe<T>('POST', path, body);
}

export async function apiPut<T>(path: string, body?: unknown): Promise<T> {
  return sendUnsafe<T>('PUT', path, body);
}

/**
 * Uploads a file (and any accompanying form fields) as `multipart/form-data`. The only other
 * unsafe request shape in the app: everything else is JSON. Retries once on a stale antiforgery
 * token, the same as {@link apiPost}.
 */
export async function apiPostForm<T>(path: string, formData: FormData): Promise<T> {
  const token = await getAntiforgeryToken();
  const response = await sendForm(path, formData, token);

  if (response.ok) {
    return parseBody<T>(response);
  }

  const problem = await readProblem(response);

  if (response.status === 400 && problem.title === ANTIFORGERY_PROBLEM_TITLE) {
    resetAntiforgeryToken();

    const retry = await sendForm(path, formData, await getAntiforgeryToken());

    if (retry.ok) {
      return parseBody<T>(retry);
    }

    throw toApiError(retry.status, await readProblem(retry));
  }

  throw toApiError(response.status, problem);
}

function sendForm(path: string, formData: FormData, antiforgeryToken: string): Promise<Response> {
  // No Content-Type header: the browser sets `multipart/form-data` with the correct boundary
  // itself, which it cannot do if a header value overrides it.
  return fetch(`${API_BASE_URL}${path}`, {
    method: 'POST',
    credentials: 'include',
    headers: { Accept: 'application/json', [ANTIFORGERY_HEADER]: antiforgeryToken },
    body: formData,
  });
}

async function sendUnsafe<T>(method: string, path: string, body: unknown): Promise<T> {
  const response = await send(method, path, body, await getAntiforgeryToken());

  if (response.ok) {
    return parseBody<T>(response);
  }

  const problem = await readProblem(response);

  if (response.status === 400 && problem.title === ANTIFORGERY_PROBLEM_TITLE) {
    resetAntiforgeryToken();

    const retry = await send(method, path, body, await getAntiforgeryToken());

    if (retry.ok) {
      return parseBody<T>(retry);
    }

    throw toApiError(retry.status, await readProblem(retry));
  }

  throw toApiError(response.status, problem);
}
