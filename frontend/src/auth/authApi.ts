import { ApiError, apiGet, apiPost, resetAntiforgeryToken } from '../api/http';

export interface AuthenticatedUser {
  readonly id: string;
  readonly email: string;
  readonly displayName: string;
  readonly roles: readonly string[];
}

/**
 * Resolves the current session from the authentication cookie.
 *
 * @returns the signed-in user, or `null` when the caller is anonymous.
 */
export async function fetchCurrentUser(): Promise<AuthenticatedUser | null> {
  try {
    return await apiGet<AuthenticatedUser>('/api/auth/me');
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) {
      return null;
    }

    throw error;
  }
}

export async function signIn(email: string, password: string): Promise<AuthenticatedUser> {
  const user = await apiPost<AuthenticatedUser>('/api/auth/sign-in', { email, password });

  // The antiforgery token just became stale: it was issued for the anonymous principal.
  resetAntiforgeryToken();

  return user;
}

export async function signOut(): Promise<void> {
  await apiPost<void>('/api/auth/sign-out');

  resetAntiforgeryToken();
}
