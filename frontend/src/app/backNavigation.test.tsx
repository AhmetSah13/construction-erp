import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactNode } from 'react';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import AppLayout from './AppLayout';
import StockDocumentFormPage from '../inventory/StockDocumentFormPage';
import WarehouseFormPage from '../inventory/WarehouseFormPage';
import { listProducts } from '../inventory/productsApi';
import { listWarehouses } from '../inventory/warehousesApi';
import PartyFormPage from '../parties/PartyFormPage';
import ProjectFormPage from '../projects/ProjectFormPage';
import { getProject } from '../projects/projectsApi';
import { listParties } from '../parties/partiesApi';
import type { AuthenticatedUser } from '../auth/authApi';

vi.mock('../auth/authApi', () => ({ signOut: vi.fn() }));

vi.mock('../inventory/productsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../inventory/productsApi')>()),
  listProducts: vi.fn(),
}));

vi.mock('../inventory/warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../inventory/warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));

vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  getProject: vi.fn(),
}));

const empty = { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 };

const administrator: AuthenticatedUser = {
  id: '9f1c2f4c-4b0e-4a2f-9d0e-5a6f7b8c9d01',
  email: 'admin@construction-erp.test',
  displayName: 'Bootstrap Administrator',
  roles: ['Administrator'],
};

/**
 * The screens a reader gets stuck on if the contract slips, on real pages
 * inside the real chrome (UX-01).
 *
 * Two things have to agree on every one of them: the sticky shell back link,
 * and the "İptal" button at the foot of the form.
 */
function renderPage(ui: ReactNode, route: string, state?: unknown) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, gcTime: 0 }, mutations: { retry: false } },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[{ pathname: route, state }]}>
        <CurrentPath />
        <Routes>
          <Route element={<AppLayout user={administrator} onSignedOut={vi.fn()} />}>
            <Route path="*" element={ui} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

function CurrentPath() {
  const { pathname } = useLocation();

  return <p data-testid="path">{pathname}</p>;
}

function backLink(): HTMLElement {
  return screen.getByRole('link', { name: /dön$/u });
}

async function clickCancel(): Promise<void> {
  await userEvent.setup().click(screen.getByRole('button', { name: 'İptal' }));
}

describe('back navigation on the pages a reader goes into', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listProducts).mockResolvedValue(empty);
    vi.mocked(listWarehouses).mockResolvedValue(empty);
    vi.mocked(listParties).mockResolvedValue(empty);
  });

  it('Yeni Cari offers "Carilere dön", and İptal agrees', async () => {
    renderPage(<PartyFormPage />, '/parties/new');

    expect(backLink()).toHaveAttribute('href', '/parties');
    expect(backLink()).toHaveTextContent('Carilere dön');

    await clickCancel();
    expect(screen.getByTestId('path')).toHaveTextContent('/parties');
  });

  it('Yeni Depo offers "Depolara dön", and İptal agrees', async () => {
    renderPage(<WarehouseFormPage />, '/inventory/warehouses/new');

    expect(backLink()).toHaveAttribute('href', '/inventory/warehouses');
    expect(backLink()).toHaveTextContent('Depolara dön');

    await clickCancel();
    expect(screen.getByTestId('path')).toHaveTextContent('/inventory/warehouses');
  });

  it('Yeni Açılış Stoku offers "Açılış Stoklarına dön", and İptal agrees', async () => {
    renderPage(<StockDocumentFormPage type="OpeningStock" />, '/inventory/opening-stock/new');

    expect(backLink()).toHaveAttribute('href', '/inventory/opening-stock');
    expect(backLink()).toHaveTextContent('Açılış Stoklarına dön');

    await clickCancel();
    expect(screen.getByTestId('path')).toHaveTextContent('/inventory/opening-stock');
  });

  it('sends the same form to the other list when it is opened as a stock adjustment', () => {
    renderPage(<StockDocumentFormPage type="Adjustment" />, '/inventory/adjustments/new');

    expect(backLink()).toHaveTextContent('Stok Düzeltmelerine dön');
    expect(backLink()).toHaveAttribute('href', '/inventory/adjustments');
  });

  it('returns an edit form to the record, not to the list', async () => {
    vi.mocked(getProject).mockResolvedValue({
      id: 'p1',
      code: 'PRJ-1',
      name: 'Proje',
      status: 'Draft',
      customerPartyId: null,
      customerDisplayName: null,
      location: null,
      startDate: null,
      expectedEndDate: null,
      isArchived: false,
      createdAtUtc: '2026-08-02T09:00:00Z',
      updatedAtUtc: '2026-08-02T09:00:00Z',
    });

    renderPage(<ProjectFormPage />, '/projects/p1/edit');

    expect(await screen.findByRole('link', { name: 'Proje detayına dön' })).toHaveAttribute(
      'href',
      '/projects/p1',
    );

    await clickCancel();
    expect(screen.getByTestId('path')).toHaveTextContent('/projects/p1');
  });

  it('keeps a filtered list as the destination when the reader came from one', async () => {
    renderPage(<WarehouseFormPage />, '/inventory/warehouses/new', {
      from: { to: '/inventory/warehouses?q=ana', label: 'Depolara dön' },
    });

    expect(backLink()).toHaveAttribute('href', '/inventory/warehouses?q=ana');

    await clickCancel();
    expect(screen.getByTestId('path')).toHaveTextContent('/inventory/warehouses');
  });
});
