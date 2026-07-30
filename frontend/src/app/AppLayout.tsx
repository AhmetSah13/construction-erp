import { useState } from 'react';
import { NavLink, Outlet } from 'react-router-dom';

import { signOut, type AuthenticatedUser } from '../auth/authApi';

interface AppLayoutProps {
  readonly user: AuthenticatedUser;
  readonly onSignedOut: () => void;
}

const NAVIGATION = [
  { to: '/', label: 'Dashboard', end: true },
  { to: '/projects', label: 'Projects', end: false },
  { to: '/parties', label: 'Parties', end: false },
  { to: '/financial-accounts', label: 'Financial accounts', end: false },
  { to: '/expenses', label: 'Expenses', end: false },
  { to: '/payments', label: 'Supplier payments', end: false },
] as const;

/** The frame every authenticated page is rendered inside. */
export default function AppLayout({ user, onSignedOut }: AppLayoutProps) {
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

      <nav className="app-nav" aria-label="Main">
        {NAVIGATION.slice(0, 3).map((item) => (
          <NavLink
            key={item.to}
            to={item.to}
            end={item.end}
            className={({ isActive }) => (isActive ? 'app-nav__link is-active' : 'app-nav__link')}
          >
            {item.label}
          </NavLink>
        ))}

        <span className="app-nav__section" aria-hidden="true">
          Finance
        </span>

        {NAVIGATION.slice(3).map((item) => (
          <NavLink
            key={item.to}
            to={item.to}
            end={item.end}
            className={({ isActive }) => (isActive ? 'app-nav__link is-active' : 'app-nav__link')}
          >
            {item.label}
          </NavLink>
        ))}
      </nav>

      {error !== null && (
        <p className="state state--error" role="alert">
          {error}
        </p>
      )}

      <main>
        <Outlet />
      </main>
    </div>
  );
}
