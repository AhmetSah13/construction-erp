import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import AppLayout from './AppLayout';
import { signOut, type AuthenticatedUser } from '../auth/authApi';

vi.mock('../auth/authApi', () => ({ signOut: vi.fn() }));

const signOutMock = vi.mocked(signOut);

const administrator: AuthenticatedUser = {
  id: '9f1c2f4c-4b0e-4a2f-9d0e-5a6f7b8c9d01',
  email: 'admin@construction-erp.test',
  displayName: 'Bootstrap Administrator',
  roles: ['Administrator'],
};

function renderLayout(route = '/') {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[route]}>
        <Routes>
          <Route element={<AppLayout user={administrator} onSignedOut={vi.fn()} />}>
            <Route index element={<p>Sayfa içeriği</p>} />
            <Route path="projects" element={<p>Projeler sayfası</p>} />
            <Route path="purchasing" element={<p>Satın Alma sayfası</p>} />
            <Route path="payments" element={<p>Ödemeler sayfası</p>} />
            <Route path="inventory" element={<p>Stok sayfası</p>} />
            <Route path="inventory/products" element={<p>Ürünler sayfası</p>} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

/**
 * The drawer only exists while it is open, so a query for the dialog is also the
 * assertion that it is open.
 */
function drawer() {
  return screen.queryByRole('dialog', { name: 'Ana menü' });
}

describe('AppLayout', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    // The sidebar remembers its rail preference here, so one test's click must
    // not decide how the next one starts.
    window.localStorage.clear();
  });

  describe('mobile drawer', () => {
    it('is closed until the menu button is pressed', async () => {
      const user = userEvent.setup();

      renderLayout();

      expect(drawer()).not.toBeInTheDocument();

      await user.click(screen.getByRole('button', { name: 'Menüyü aç' }));

      expect(drawer()).toBeInTheDocument();
    });

    it('moves focus into the drawer when it opens', async () => {
      const user = userEvent.setup();

      renderLayout();

      await user.click(screen.getByRole('button', { name: 'Menüyü aç' }));

      const panel = drawer();

      expect(panel).not.toBeNull();
      expect(panel).toContainElement(document.activeElement as HTMLElement);
    });

    it('closes on the close button and returns focus to the opener', async () => {
      const user = userEvent.setup();

      renderLayout();

      const opener = screen.getByRole('button', { name: 'Menüyü aç' });

      await user.click(opener);
      await user.click(screen.getByRole('button', { name: 'Menüyü kapat' }));

      expect(drawer()).not.toBeInTheDocument();
      await waitFor(() => expect(opener).toHaveFocus());
    });

    it('closes on Escape', async () => {
      const user = userEvent.setup();

      renderLayout();

      await user.click(screen.getByRole('button', { name: 'Menüyü aç' }));
      await user.keyboard('{Escape}');

      expect(drawer()).not.toBeInTheDocument();
    });

    it('closes once a destination has been chosen', async () => {
      const user = userEvent.setup();

      renderLayout();

      await user.click(screen.getByRole('button', { name: 'Menüyü aç' }));

      const panel = drawer();

      expect(panel).not.toBeNull();

      await user.click(within(panel!).getByRole('link', { name: 'Projeler' }));

      expect(drawer()).not.toBeInTheDocument();
      expect(screen.getByText('Projeler sayfası')).toBeInTheDocument();
    });
  });

  describe('user menu', () => {
    it('reveals the identity and sign-out only once it is opened', async () => {
      const user = userEvent.setup();

      renderLayout();

      expect(screen.queryByText(administrator.email)).not.toBeInTheDocument();

      await user.click(screen.getByRole('button', { name: administrator.displayName }));

      expect(screen.getByText(administrator.email)).toBeInTheDocument();
      expect(screen.getByRole('menuitem', { name: 'Çıkış yap' })).toBeInTheDocument();
    });

    it('signs out through the API', async () => {
      const user = userEvent.setup();

      signOutMock.mockResolvedValue();

      renderLayout();

      await user.click(screen.getByRole('button', { name: administrator.displayName }));
      await user.click(screen.getByRole('menuitem', { name: 'Çıkış yap' }));

      expect(signOutMock).toHaveBeenCalledTimes(1);
    });

    it('closes on Escape and hands the keyboard back to its trigger', async () => {
      const user = userEvent.setup();

      renderLayout();

      const trigger = screen.getByRole('button', { name: administrator.displayName });

      await user.click(trigger);
      await user.keyboard('{Escape}');

      expect(screen.queryByRole('menuitem', { name: 'Çıkış yap' })).not.toBeInTheDocument();
      expect(trigger).toHaveFocus();
    });
  });

  describe('sidebar', () => {
    // Two controls fold the menu away: the product mark at the top and the
    // labelled control at the foot. They are the first and last buttons in the
    // sidebar, which is a steadier handle in a test than a name they partly
    // share.
    const sidebar = () => screen.getByRole('complementary');
    const markToggle = () => within(sidebar()).getAllByRole('button')[0]!;
    const footerToggle = () => within(sidebar()).getAllByRole('button').at(-1)!;

    it('collapses to a rail of top-level destinations, each still named', async () => {
      const user = userEvent.setup();

      renderLayout();

      await user.click(footerToggle());

      const navigation = screen.getByRole('navigation', { name: 'Ana menü' });

      // The labels become screen-reader-only, so the rail is still navigable
      // without sight and without hovering every icon.
      for (const label of ['Genel Bakış', 'Projeler', 'Cariler']) {
        expect(within(navigation).getByRole('link', { name: label })).toBeInTheDocument();
      }

      for (const label of ['Satın Alma', 'Stok & Depo', 'Finans', 'Satış']) {
        expect(within(navigation).getByRole('button', { name: label })).toBeInTheDocument();
      }

      // A rail of every screen in the ERP would be a column of pictograms
      // nobody can tell apart, which is the opposite of what collapsing is for.
      expect(within(navigation).queryByRole('link', { name: 'Giderler' })).not.toBeInTheDocument();

      expect(footerToggle()).toHaveAccessibleName('Menüyü genişlet');
    });

    it('reopens the rail on the module the reader picked from it', async () => {
      const user = userEvent.setup();

      renderLayout();

      await user.click(footerToggle());

      const navigation = screen.getByRole('navigation', { name: 'Ana menü' });

      await user.click(within(navigation).getByRole('button', { name: 'Finans' }));

      // One click on an icon lands somewhere readable, rather than somewhere
      // that still has to be decoded.
      expect(footerToggle()).toHaveAccessibleName('Menüyü daralt');
      expect(within(navigation).getByRole('link', { name: 'Giderler' })).toBeInTheDocument();
    });

    it('folds the menu away from the product mark, by mouse and by keyboard', async () => {
      const user = userEvent.setup();

      renderLayout();

      expect(markToggle()).toHaveAccessibleName('Menüyü daralt');

      await user.click(markToggle());

      expect(markToggle()).toHaveAccessibleName('Menüyü aç');
      expect(footerToggle()).toHaveAccessibleName('Menüyü genişlet');

      // Reachable without a mouse, and it is a button, so Enter activates it.
      markToggle().focus();
      await user.keyboard('{Enter}');

      expect(markToggle()).toHaveAccessibleName('Menüyü daralt');
    });

    it('never navigates from the product mark', () => {
      renderLayout();

      expect(markToggle().tagName).toBe('BUTTON');
      expect(markToggle().closest('a')).toBeNull();
    });

    it('remembers the rail preference for the next visit', async () => {
      const user = userEvent.setup();

      const first = renderLayout();

      await user.click(footerToggle());
      first.unmount();

      renderLayout();

      expect(footerToggle()).toHaveAccessibleName('Menüyü genişlet');
    });
  });

  /**
   * A module that owns a workspace is two controls sharing one row: its name is
   * a link to the workspace, and the chevron beside it lists the screens under
   * it. The pair is declared once in `NAVIGATION` (`landing`), so the modules
   * that gain a workspace later inherit this behaviour without new markup.
   */
  describe('a module with its own workspace', () => {
    const menu = () => screen.getByRole('navigation', { name: 'Ana menü' });

    it('navigates from the module name and only toggles from the chevron', async () => {
      const user = userEvent.setup();

      renderLayout();

      const module = within(menu()).getByRole('link', { name: 'Satın Alma' });
      expect(module).toHaveAttribute('href', '/purchasing');

      await user.click(module);

      expect(screen.getByText('Satın Alma sayfası')).toBeInTheDocument();

      // Being in the module opens it, so its screens are never hidden behind a
      // row the reader has just used.
      const chevron = within(menu()).getByRole('button', { name: 'Satın Alma alt menüsü' });
      expect(chevron).toHaveAttribute('aria-expanded', 'true');
      expect(within(menu()).getByRole('link', { name: 'Mal Girişleri' })).toBeInTheDocument();

      // The chevron closes the list and leaves the page exactly where it was.
      await user.click(chevron);

      expect(chevron).toHaveAttribute('aria-expanded', 'false');
      expect(within(menu()).queryByRole('link', { name: 'Mal Girişleri' })).not.toBeInTheDocument();
      expect(screen.getByText('Satın Alma sayfası')).toBeInTheDocument();
    });

    it('opens the module for a reader who deep-links into one of its screens', () => {
      renderLayout('/payments');

      expect(
        within(menu()).getByRole('button', { name: 'Satın Alma alt menüsü' }),
      ).toHaveAttribute('aria-expanded', 'true');
      expect(within(menu()).getByRole('link', { name: 'Tedarikçi Ödemeleri' })).toHaveAttribute(
        'aria-current',
        'page',
      );
    });

    it('reaches both controls from the keyboard', async () => {
      const user = userEvent.setup();

      renderLayout('/purchasing');

      const module = within(menu()).getByRole('link', { name: 'Satın Alma' });
      const chevron = within(menu()).getByRole('button', { name: 'Satın Alma alt menüsü' });

      module.focus();
      expect(module).toHaveFocus();

      // Adjacent in the tab order: one Tab away, not buried behind the screens
      // the module contains.
      await user.tab();
      expect(chevron).toHaveFocus();

      await user.keyboard('{Enter}');
      expect(chevron).toHaveAttribute('aria-expanded', 'false');
    });

    /**
     * Stok & Depo is the case Satın Alma never was: its workspace lives at
     * `/inventory`, and every screen it contains lives under the same address.
     * The module's name must therefore lead to the workspace and mark itself
     * current only there — otherwise the row would claim to be the page while
     * the reader is two levels down inside it.
     */
    it('separates a workspace from the screens that live under its address', async () => {
      const user = userEvent.setup();

      renderLayout('/inventory/products');

      const module = within(menu()).getByRole('link', { name: 'Stok & Depo' });
      expect(module).toHaveAttribute('href', '/inventory');

      // The chrome title belongs to the screen, not to the module whose address
      // happens to be its prefix.
      expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Ürünler');

      // The screen the reader is on is the current page; the module above it is
      // merely open.
      expect(within(menu()).getByRole('link', { name: 'Ürünler' })).toHaveAttribute(
        'aria-current',
        'page',
      );
      expect(module).not.toHaveAttribute('aria-current');
      expect(within(menu()).getByRole('button', { name: 'Stok & Depo alt menüsü' })).toHaveAttribute(
        'aria-expanded',
        'true',
      );

      await user.click(module);

      expect(screen.getByText('Stok sayfası')).toBeInTheDocument();
      expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Stok & Depo');
      expect(within(menu()).getByRole('link', { name: 'Stok & Depo' })).toHaveAttribute(
        'aria-current',
        'page',
      );
    });
  });

  it('offers a skip link ahead of the navigation', () => {
    renderLayout();

    const skip = screen.getByRole('link', { name: 'İçeriğe geç' });

    expect(skip).toHaveAttribute('href', '#main-content');
    expect(document.querySelector('#main-content')).not.toBeNull();
  });
});
