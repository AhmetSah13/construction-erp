import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { getPartyStatement } from '../finance/financeSummariesApi';
import { listProjects } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import PartyDetailPage from './PartyDetailPage';
import { archiveParty, getParty, restoreParty, type Party } from './partiesApi';

vi.mock('./partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./partiesApi')>()),
  getParty: vi.fn(),
  archiveParty: vi.fn(),
  restoreParty: vi.fn(),
}));

vi.mock('../finance/financeSummariesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../finance/financeSummariesApi')>()),
  getPartyStatement: vi.fn(),
}));

vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  listProjects: vi.fn(),
}));

const getPartyMock = vi.mocked(getParty);
const archivePartyMock = vi.mocked(archiveParty);
const restorePartyMock = vi.mocked(restoreParty);
const getPartyStatementMock = vi.mocked(getPartyStatement);
const listProjectsMock = vi.mocked(listProjects);

const supplier: Party = {
  id: '0198f2d0-0000-7000-8000-000000000101',
  displayName: 'Anadolu Yapı Malzemeleri',
  kind: 'Organization',
  roles: ['Supplier'],
  taxNumber: null,
  taxOffice: null,
  email: null,
  phone: null,
  address: null,
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

const customerOnly: Party = {
  ...supplier,
  id: '0198f2d0-0000-7000-8000-000000000102',
  displayName: 'Boğaziçi Müşteri',
  roles: ['Customer'],
};

describe('PartyDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    getPartyStatementMock.mockResolvedValue({
      partyId: supplier.id,
      partyDisplayName: supplier.displayName,
      currency: 'TRY',
      fromDate: null,
      toDate: null,
      projectId: null,
      openingBalance: 0,
      totalDebit: 0,
      totalCredit: 0,
      closingBalance: 0,
      rows: { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 },
    });
    listProjectsMock.mockResolvedValue({
      items: [],
      page: 1,
      pageSize: 200,
      totalCount: 0,
      totalPages: 0,
    });
  });

  it('shows party details and the supplier statement for suppliers', async () => {
    getPartyMock.mockResolvedValue(supplier);

    renderWithProviders(<PartyDetailPage />, {
      route: `/parties/${supplier.id}`,
      path: '/parties/:id',
    });

    expect(
      await screen.findByRole('heading', { name: 'Anadolu Yapı Malzemeleri' }),
    ).toBeInTheDocument();
    expect(screen.getByText('Cari Detayı')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Arşivle' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Cari Ekstresi' })).toBeInTheDocument();
    expect(
      screen.getByText('Pozitif bakiye, işletmenin bu cariye olan borcunu gösterir.'),
    ).toBeInTheDocument();
  });

  it('explains why customer-only parties have no supplier statement', async () => {
    getPartyMock.mockResolvedValue(customerOnly);

    renderWithProviders(<PartyDetailPage />, {
      route: `/parties/${customerOnly.id}`,
      path: '/parties/:id',
    });

    await screen.findByRole('heading', { name: 'Boğaziçi Müşteri' });
    expect(screen.queryByRole('heading', { name: 'Cari Ekstresi' })).not.toBeInTheDocument();
    expect(
      screen.getByText(/yalnızca tedarikçi veya taşeron rollerine sahip cariler/),
    ).toBeInTheDocument();
  });

  it('archives only after the confirmation dialog is accepted', async () => {
    const user = userEvent.setup();

    getPartyMock.mockResolvedValue(supplier);
    archivePartyMock.mockResolvedValue({ ...supplier, isArchived: true });

    renderWithProviders(<PartyDetailPage />, {
      route: `/parties/${supplier.id}`,
      path: '/parties/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Arşivle' }));
    expect(archivePartyMock).not.toHaveBeenCalled();
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Arşivle' }),
    );

    await waitFor(() => {
      expect(archivePartyMock).toHaveBeenCalledWith(supplier.id);
    });
  });

  it('offers Restore on an archived party and refreshes after confirmation', async () => {
    const user = userEvent.setup();
    const archived = { ...supplier, isArchived: true };
    const restored = { ...supplier, isArchived: false };

    getPartyMock.mockResolvedValueOnce(archived).mockResolvedValue(restored);
    restorePartyMock.mockResolvedValue(restored);

    renderWithProviders(<PartyDetailPage />, {
      route: `/parties/${supplier.id}`,
      path: '/parties/:id',
    });

    expect(await screen.findAllByText('Arşivlendi')).not.toHaveLength(0);
    expect(screen.queryByRole('link', { name: 'Düzenle' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Geri Yükle' }));
    expect(screen.getByText('Bu cari yeniden aktif kullanıma açılacak.')).toBeInTheDocument();
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Geri Yükle' }),
    );

    await waitFor(() => {
      expect(restorePartyMock).toHaveBeenCalledWith(supplier.id);
    });

    await waitFor(() => {
      expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();
    });
  });

  it('reports a failed restore without clearing the archived badge', async () => {
    const user = userEvent.setup();

    getPartyMock.mockResolvedValue({ ...supplier, isArchived: true });
    restorePartyMock.mockRejectedValue(new ApiError(409, 'This party is not archived.'));

    renderWithProviders(<PartyDetailPage />, {
      route: `/parties/${supplier.id}`,
      path: '/parties/:id',
    });

    await screen.findAllByText('Arşivlendi');
    await user.click(screen.getByRole('button', { name: 'Geri Yükle' }));
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Geri Yükle' }),
    );

    expect(await screen.findByText('This party is not archived.')).toBeInTheDocument();
    expect(screen.getAllByText('Arşivlendi').length).toBeGreaterThan(0);
  });

  it('does not offer Restore on an active party', async () => {
    getPartyMock.mockResolvedValue(supplier);

    renderWithProviders(<PartyDetailPage />, {
      route: `/parties/${supplier.id}`,
      path: '/parties/:id',
    });

    await screen.findByRole('link', { name: 'Düzenle' });
    expect(screen.queryByRole('button', { name: 'Geri Yükle' })).not.toBeInTheDocument();
  });
});
