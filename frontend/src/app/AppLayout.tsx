import { Menu, PanelLeftClose, PanelLeftOpen } from 'lucide-react';
import { useCallback, useState } from 'react';
import { Outlet, useLocation } from 'react-router-dom';

import { signOut, type AuthenticatedUser } from '../auth/authApi';
import NotificationToasts from '../notifications/NotificationToasts';
import { cn } from '../ui/cn';
import Drawer from '../ui/Drawer';
import { Alert } from '../ui/Feedback';
import ShellBackNav from '../ui/ShellBackNav';
import UserMenu from '../ui/UserMenu';
import { pageTitleFor } from './navigation';
import SidebarNav, { ProductMark } from './SidebarNav';

interface AppLayoutProps {
  readonly user: AuthenticatedUser;
  readonly onSignedOut: () => void;
}

/**
 * Where the reader's choice of rail-or-full sidebar is kept between visits.
 *
 * `localStorage` rather than a settings service: this is one boolean about how
 * one browser looks, it has no meaning on the server, and losing it costs the
 * reader a single click.
 */
const COLLAPSED_KEY = 'construction-erp.sidebar-collapsed';

function readCollapsedPreference(): boolean {
  try {
    return window.localStorage.getItem(COLLAPSED_KEY) === 'true';
  } catch {
    // Private browsing and blocked storage both throw here. The menu still
    // works; it just starts open.
    return false;
  }
}

function writeCollapsedPreference(collapsed: boolean): void {
  try {
    window.localStorage.setItem(COLLAPSED_KEY, String(collapsed));
  } catch {
    // Nothing to recover: the preference simply does not survive the session.
  }
}

/**
 * The frame every authenticated page is rendered inside.
 *
 * Three regions, in the order a keyboard reaches them: a skip link, the sidebar
 * (a drawer below `lg`), then the header and the page. The sidebar is a fixed
 * column rather than part of the scrolling page, so the menu stays put while a
 * long list of expenses scrolls beside it.
 */
export default function AppLayout({ user, onSignedOut }: AppLayoutProps) {
  const { pathname } = useLocation();

  const [drawerOpen, setDrawerOpen] = useState(false);
  const [collapsed, setCollapsed] = useState(readCollapsedPreference);
  const [signingOut, setSigningOut] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const closeDrawer = useCallback(() => setDrawerOpen(false), []);

  const setCollapsedAndRemember = useCallback((next: boolean) => {
    setCollapsed(next);
    writeCollapsedPreference(next);
  }, []);

  async function handleSignOut(): Promise<void> {
    setSigningOut(true);
    setError(null);

    try {
      await signOut();
      onSignedOut();
    } catch {
      setError('Oturum kapatılamadı. Lütfen tekrar deneyin.');
      setSigningOut(false);
    }
  }

  return (
    <div className="min-h-dvh bg-surface-sunken">
      <a
        href="#main-content"
        className="focus-ring sr-only focus:not-sr-only focus:absolute focus:top-2 focus:left-2 focus:z-60 focus:rounded-md focus:bg-surface focus:px-3 focus:py-2 focus:text-sm focus:font-medium focus:shadow-md"
      >
        İçeriğe geç
      </a>

      {/* Desktop sidebar. Hidden below `lg`, where the drawer takes over. */}
      <aside
        className={cn(
          'fixed inset-y-0 left-0 z-30 hidden flex-col bg-surface-inverse lg:flex',
          'transition-[width] duration-200 ease-out',
          collapsed ? 'w-sidebar-collapsed' : 'w-sidebar',
        )}
      >
        <ProductMark
          collapsed={collapsed}
          onToggleCollapsed={() => setCollapsedAndRemember(!collapsed)}
        />

        <div className="min-h-0 flex-1 overflow-y-auto">
          <SidebarNav collapsed={collapsed} onExpand={() => setCollapsedAndRemember(false)} />
        </div>

        <div
          className={cn(
            'shrink-0 border-t border-border-inverse p-2',
            collapsed ? 'flex justify-center' : '',
          )}
        >
          {/* `border-0` and an explicit background: `App.css` paints the bare
              `button` element white for the pages that predate the design
              system, which would otherwise show through on the dark rail. */}
          <button
            type="button"
            onClick={() => setCollapsedAndRemember(!collapsed)}
            title={collapsed ? 'Menüyü genişlet' : 'Menüyü daralt'}
            className={cn(
              'focus-ring inline-flex h-9 items-center gap-2.5 rounded-md border-0 bg-transparent',
              'px-2.5 text-sm text-neutral-400 transition-colors hover:bg-white/5 hover:text-neutral-0',
            )}
            aria-pressed={collapsed}
          >
            {collapsed ? (
              <PanelLeftOpen className="size-5 shrink-0" aria-hidden="true" />
            ) : (
              <PanelLeftClose className="size-5 shrink-0" aria-hidden="true" />
            )}
            <span className={cn(collapsed && 'sr-only')}>
              {collapsed ? 'Menüyü genişlet' : 'Menüyü daralt'}
            </span>
          </button>
        </div>
      </aside>

      <Drawer open={drawerOpen} title="Ana menü" onClose={closeDrawer}>
        <SidebarNav onNavigate={closeDrawer} />
      </Drawer>

      <div
        className={cn(
          // The offset animates on the same curve as the sidebar's width, so the
          // page slides with the menu instead of jumping once it has finished.
          'flex min-h-dvh flex-col transition-[padding] duration-200 ease-out',
          collapsed ? 'lg:pl-sidebar-collapsed' : 'lg:pl-sidebar',
        )}
      >
        <header className="sticky top-0 z-20 flex h-header shrink-0 items-center gap-3 border-b border-border bg-surface px-4 lg:px-page-x">
          <button
            type="button"
            onClick={() => setDrawerOpen(true)}
            title="Menüyü aç"
            className="focus-ring -ml-1 inline-flex size-9 shrink-0 items-center justify-center rounded-md border-0 bg-transparent text-neutral-600 transition-colors hover:bg-neutral-100 lg:hidden"
            aria-expanded={drawerOpen}
          >
            <Menu className="size-5" aria-hidden="true" />
            <span className="sr-only">Menüyü aç</span>
          </button>

          {/* One left-side slot: back control on deep pages, family title otherwise.
              Never both — that stacked two rows and looked like a banner. */}
          <div className="min-w-0 flex-1">
            <ShellBackNav title={pageTitleFor(pathname)} />
          </div>

          <UserMenu
            displayName={user.displayName}
            email={user.email}
            signingOut={signingOut}
            onSignOut={() => void handleSignOut()}
          />
        </header>

        <main id="main-content" className="flex-1 px-4 py-page-y lg:px-page-x">
          <div className="mx-auto w-full max-w-content">
            {error !== null && (
              <Alert tone="danger" className="mb-4">
                {error}
              </Alert>
            )}

            <Outlet />
          </div>
        </main>
      </div>

      <NotificationToasts />
    </div>
  );
}
