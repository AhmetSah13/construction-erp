import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import type { ReactNode } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import AppLayout from './AppLayout';
import { ApiError } from '../api/http';
import type { AuthenticatedUser } from '../auth/authApi';
import WarehouseDetailPage from '../inventory/WarehouseDetailPage';
import WarehouseFormPage from '../inventory/WarehouseFormPage';
import { getWarehouse, type Warehouse } from '../inventory/warehousesApi';
import PartyDetailPage from '../parties/PartyDetailPage';
import { getParty } from '../parties/partiesApi';
import ProjectFormPage from '../projects/ProjectFormPage';
import { getProject } from '../projects/projectsApi';
import { listParties } from '../parties/partiesApi';

vi.mock('../auth/authApi', () => ({ signOut: vi.fn() }));

vi.mock('../inventory/warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../inventory/warehousesApi')>()),
  getWarehouse: vi.fn(),
}));

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  getParty: vi.fn(),
  listParties: vi.fn(),
}));

vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  getProject: vi.fn(),
}));

const administrator: AuthenticatedUser = {
  id: '9f1c2f4c-4b0e-4a2f-9d0e-5a6f7b8c9d01',
  email: 'admin@construction-erp.test',
  displayName: 'Bootstrap Administrator',
  roles: ['Administrator'],
};

/**
 * The way out of a page that failed (UX-01).
 *
 * The sticky chrome owns the back link for every authenticated route, so an
 * early error return that never mounts `PageHeader` still cannot strand the
 * reader. There is still only ever one link: the shell's.
 */
function renderPage(ui: ReactNode, path: string, route: string) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, gcTime: 0 }, mutations: { retry: false } },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[route]}>
        <Routes>
          <Route element={<AppLayout user={administrator} onSignedOut={vi.fn()} />}>
            <Route path={path} element={ui} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const archivedWarehouse: Warehouse = {
  id: 'w1',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: true,
  createdAtUtc: '2026-08-02T09:00:00Z',
  updatedAtUtc: '2026-08-02T09:00:00Z',
};

describe('error states keep a way back', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listParties).mockResolvedValue({
      items: [],
      page: 1,
      pageSize: 20,
      totalCount: 0,
      totalPages: 0,
    });
  });

  it('offers the list from a detail page whose record will not load', async () => {
    vi.mocked(getParty).mockRejectedValue(new ApiError(500, 'Cari getirilemedi.'));

    renderPage(<PartyDetailPage />, '/parties/:id', '/parties/c1');

    expect(await screen.findByText('Cari yüklenemedi')).toBeInTheDocument();
    expect(screen.getByText('Cari getirilemedi.')).toBeInTheDocument();

    const back = screen.getByRole('link', { name: 'Carilere dön' });
    expect(back).toHaveAttribute('href', '/parties');
  });

  it('offers the record from an edit page whose record will not load', async () => {
    vi.mocked(getProject).mockRejectedValue(new ApiError(404, 'Proje bulunamadı.'));

    renderPage(<ProjectFormPage />, '/projects/:id/edit', '/projects/p1/edit');

    expect(await screen.findByText('Proje yüklenemedi')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Proje detayına dön' })).toHaveAttribute(
      'href',
      '/projects/p1',
    );
  });

  it('offers a way back from a page that is closed rather than broken', async () => {
    vi.mocked(getWarehouse).mockResolvedValue(archivedWarehouse);

    renderPage(
      <WarehouseFormPage />,
      '/inventory/warehouses/:id/edit',
      '/inventory/warehouses/w1/edit',
    );

    expect(await screen.findByText('Düzenleme kapalı')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Depo detayına dön' })).toHaveAttribute(
      'href',
      '/inventory/warehouses/w1',
    );
  });

  it('shows exactly one back link, whether the page failed or loaded', async () => {
    vi.mocked(getWarehouse).mockRejectedValue(new ApiError(500, 'Depo getirilemedi.'));

    const failed = renderPage(
      <WarehouseDetailPage />,
      '/inventory/warehouses/:id',
      '/inventory/warehouses/w1',
    );

    expect(await screen.findByText('Depo yüklenemedi')).toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: /dön$/u })).toHaveLength(1);

    failed.unmount();

    vi.mocked(getWarehouse).mockResolvedValue({ ...archivedWarehouse, isArchived: false });

    renderPage(<WarehouseDetailPage />, '/inventory/warehouses/:id', '/inventory/warehouses/w1');

    expect(await screen.findByRole('heading', { level: 2, name: /Ana Depo/u })).toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: /dön$/u })).toHaveLength(1);
  });

  it('keeps the chrome escape available while the record is still loading', () => {
    vi.mocked(getWarehouse).mockReturnValue(new Promise(() => undefined));

    renderPage(<WarehouseDetailPage />, '/inventory/warehouses/:id', '/inventory/warehouses/w1');

    // The shell owns the escape even before the outlet settles — loading is not
    // a reason to trap the reader.
    expect(screen.getByRole('link', { name: 'Depolara dön' })).toHaveAttribute(
      'href',
      '/inventory/warehouses',
    );
  });
});
