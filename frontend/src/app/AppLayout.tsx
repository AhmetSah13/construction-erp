import { Menu, PanelLeftClose, PanelLeftOpen } from 'lucide-react';
import { useCallback, useState } from 'react';
import { Outlet, useLocation } from 'react-router-dom';

import { signOut, type AuthenticatedUser } from '../auth/authApi';
import { cn } from '../ui/cn';
import Drawer from '../ui/Drawer';
import { Alert } from '../ui/Feedback';
import UserMenu from '../ui/UserMenu';
import { pageTitleFor } from './navigation';
import SidebarNav, { ProductMark } from './SidebarNav';

interface AppLayoutProps {
  readonly user: AuthenticatedUser;
  readonly onSignedOut: () => void;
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
  const [collapsed, setCollapsed] = useState(false);
  const [signingOut, setSigningOut] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const closeDrawer = useCallback(() => setDrawerOpen(false), []);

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
          'fixed inset-y-0 left-0 z-30 hidden flex-col bg-surface-inverse transition-[width] lg:flex',
          collapsed ? 'w-sidebar-collapsed' : 'w-sidebar',
        )}
      >
        <ProductMark collapsed={collapsed} />

        <div className="min-h-0 flex-1 overflow-y-auto">
          <SidebarNav collapsed={collapsed} />
        </div>

        <div
          className={cn(
            'shrink-0 border-t border-border-inverse p-2',
            collapsed ? 'flex justify-center' : '',
          )}
        >
          <button
            type="button"
            onClick={() => setCollapsed((previous) => !previous)}
            className="focus-ring inline-flex h-9 items-center gap-2.5 rounded-md px-2.5 text-sm text-neutral-400 hover:bg-white/5 hover:text-neutral-0"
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
          'flex min-h-dvh flex-col',
          collapsed ? 'lg:pl-sidebar-collapsed' : 'lg:pl-sidebar',
        )}
      >
        <header className="sticky top-0 z-20 flex h-header shrink-0 items-center gap-3 border-b border-border bg-surface px-4 lg:px-page-x">
          <button
            type="button"
            onClick={() => setDrawerOpen(true)}
            className="focus-ring -ml-1 inline-flex size-9 shrink-0 items-center justify-center rounded-md text-neutral-600 hover:bg-neutral-100 lg:hidden"
            aria-expanded={drawerOpen}
          >
            <Menu className="size-5" aria-hidden="true" />
            <span className="sr-only">Menüyü aç</span>
          </button>

          {/* The breadcrumb trail belongs here, above the title, once a page has
              a parent worth naming. */}
          <div className="min-w-0 flex-1">
            <h1 className="truncate text-base font-semibold text-neutral-900">
              {pageTitleFor(pathname)}
            </h1>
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
    </div>
  );
}
