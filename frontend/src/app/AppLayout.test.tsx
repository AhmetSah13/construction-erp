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
    it('collapses to an icon rail while keeping every destination named', async () => {
      const user = userEvent.setup();

      renderLayout();

      await user.click(screen.getByRole('button', { name: 'Menüyü daralt' }));

      const navigation = screen.getByRole('navigation', { name: 'Ana menü' });

      // The labels become screen-reader-only, so the rail is still navigable
      // without sight and without hovering every icon.
      expect(within(navigation).getByRole('link', { name: 'Giderler' })).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Menüyü genişlet' })).toBeInTheDocument();
    });
  });

  it('offers a skip link ahead of the navigation', () => {
    renderLayout();

    const skip = screen.getByRole('link', { name: 'İçeriğe geç' });

    expect(skip).toHaveAttribute('href', '#main-content');
    expect(document.querySelector('#main-content')).not.toBeNull();
  });
});
