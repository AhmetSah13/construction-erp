import { render, screen } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';

import AppLayout from '../app/AppLayout';
import { ROUTE_TABLE } from '../app/routeMeta';
import type { AuthenticatedUser } from '../auth/authApi';
import PageHeader from './PageHeader';

vi.mock('../auth/authApi', () => ({ signOut: vi.fn() }));

const administrator: AuthenticatedUser = {
  id: '9f1c2f4c-4b0e-4a2f-9d0e-5a6f7b8c9d01',
  email: 'admin@construction-erp.test',
  displayName: 'Bootstrap Administrator',
  roles: ['Administrator'],
};

/**
 * The chrome — not the page title block — turns a declared parent into a link
 * the reader can see. These are the other half of `app/routeMeta.test.ts`.
 */
function renderShell(route: string, state?: unknown) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[{ pathname: route, state }]}>
        <Routes>
          <Route element={<AppLayout user={administrator} onSignedOut={vi.fn()} />}>
            <Route path="*" element={<PageHeader title="Başlık" />} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('shell back navigation', () => {
  it('offers the way back to the list from a create page, in the sticky chrome', () => {
    renderShell('/inventory/warehouses/new');

    expect(screen.getByRole('link', { name: 'Depolara dön' })).toHaveAttribute(
      'href',
      '/inventory/warehouses',
    );
  });

  it('offers the way back to the record from an edit page', () => {
    renderShell('/projects/7/edit');

    expect(screen.getByRole('link', { name: 'Proje detayına dön' })).toHaveAttribute(
      'href',
      '/projects/7',
    );
  });

  it('returns the reader where they came from when the application recorded it', () => {
    renderShell('/inventory/goods-receipts/new', {
      from: { to: '/', label: "Genel Bakış'a dön" },
    });

    expect(screen.getByRole('link', { name: "Genel Bakış'a dön" })).toHaveAttribute('href', '/');
    expect(screen.queryByRole('link', { name: 'Mal Girişlerine dön' })).not.toBeInTheDocument();
  });

  it('ignores an origin that would lead out of the application', () => {
    renderShell('/inventory/goods-receipts/new', {
      from: { to: '//evil.example/phish', label: 'Devam et' },
    });

    expect(screen.getByRole('link', { name: 'Mal Girişlerine dön' })).toBeInTheDocument();
  });

  it('shows no back link on a page the menu reaches directly', () => {
    renderShell('/inventory/warehouses');

    expect(screen.queryByRole('link', { name: /dön$/u })).not.toBeInTheDocument();
  });

  it('shows one on every create, detail and edit route in the application', () => {
    for (const entry of ROUTE_TABLE) {
      if (entry.back === null) {
        continue;
      }

      const route = entry.path.replaceAll(':id', 'sample-id');
      const { unmount } = renderShell(route);

      expect(screen.getByRole('link', { name: /dön$/u }), route).toBeInTheDocument();

      unmount();
    }
  }, 30_000);

  it('does not duplicate the back link inside the page body', () => {
    renderShell('/parties/new');

    expect(screen.getAllByRole('link', { name: 'Carilere dön' })).toHaveLength(1);
    // Deep pages replace the chrome title — no second "Cariler" under the link.
    expect(screen.queryByRole('heading', { level: 1, name: 'Cariler' })).not.toBeInTheDocument();
  });

  it('keeps the family title in the topbar on list pages', () => {
    renderShell('/parties');

    expect(screen.getByRole('heading', { level: 1, name: 'Cariler' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /dön$/u })).not.toBeInTheDocument();
  });
});

describe('PageHeader', () => {
  it('is only the title block — the chrome owns the way back', () => {
    render(
      <MemoryRouter initialEntries={['/parties/new']}>
        <PageHeader title="Yeni Cari" />
      </MemoryRouter>,
    );

    expect(screen.getByRole('heading', { level: 2, name: 'Yeni Cari' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /dön$/u })).not.toBeInTheDocument();
  });
});
