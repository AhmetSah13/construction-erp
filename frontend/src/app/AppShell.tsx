import { useState } from 'react';

import { signOut, type AuthenticatedUser } from '../auth/authApi';

interface AppShellProps {
  readonly user: AuthenticatedUser;
  readonly onSignedOut: () => void;
}

export default function AppShell({ user, onSignedOut }: AppShellProps) {
  const [signingOut, setSigningOut] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function handleSignOut(): Promise<void> {
    setSigningOut(true);
    setError(null);

    try {
      await signOut();
      onSignedOut();
    } catch {
      setError('Could not sign out. Please try again.');
      setSigningOut(false);
    }
  }

  return (
    <div className="app-shell">
      <header className="app-shell__header">
        <h1>Construction ERP</h1>

        <div className="app-shell__session">
          <span>{user.displayName}</span>
          <button type="button" onClick={() => void handleSignOut()} disabled={signingOut}>
            {signingOut ? 'Signing out…' : 'Sign out'}
          </button>
        </div>
      </header>

      {error !== null && (
        <p className="sign-in__error" role="alert">
          {error}
        </p>
      )}

      <main>
        <p>
          Signed in as <strong>{user.email}</strong>.
        </p>
        <p>Roles: {user.roles.length > 0 ? user.roles.join(', ') : 'none'}</p>
        <p>Business modules have not been implemented yet.</p>
      </main>
    </div>
  );
}
