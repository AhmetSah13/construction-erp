import { useEffect, useState } from 'react';

import AppShell from './app/AppShell';
import LoginPage from './auth/LoginPage';
import { fetchCurrentUser, type AuthenticatedUser } from './auth/authApi';

/**
 * The authenticated state is derived from the server on every load: the session cookie is
 * HttpOnly, so asking `/api/auth/me` is the only way for the client to know who it is.
 */
type AuthState =
  | { readonly status: 'loading' }
  | { readonly status: 'anonymous' }
  | { readonly status: 'authenticated'; readonly user: AuthenticatedUser };

export default function App() {
  const [state, setState] = useState<AuthState>({ status: 'loading' });

  useEffect(() => {
    let cancelled = false;

    void (async () => {
      let next: AuthState;

      try {
        const user = await fetchCurrentUser();

        next = user === null ? { status: 'anonymous' } : { status: 'authenticated', user };
      } catch {
        // An unreachable API is indistinguishable from no session for this decision; the login
        // form surfaces the real error when the user submits it.
        next = { status: 'anonymous' };
      }

      if (!cancelled) {
        setState(next);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, []);

  if (state.status === 'loading') {
    return (
      <main className="app-shell">
        <h1>Construction ERP</h1>
        <p role="status">Checking your session…</p>
      </main>
    );
  }

  if (state.status === 'anonymous') {
    return <LoginPage onSignedIn={(user) => setState({ status: 'authenticated', user })} />;
  }

  return <AppShell user={state.user} onSignedOut={() => setState({ status: 'anonymous' })} />;
}
