import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { getPartyStatement } from '../finance/financeSummariesApi';
import { listProjects } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import PartyDetailPage from './PartyDetailPage';
import { getParty, restoreParty, type Party } from './partiesApi';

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

  it('offers Restore on an archived party and refreshes after success', async () => {
    const user = userEvent.setup();
    const archived = { ...supplier, isArchived: true };
    const restored = { ...supplier, isArchived: false };

    getPartyMock.mockResolvedValueOnce(archived).mockResolvedValue(restored);
    restorePartyMock.mockResolvedValue(restored);

    renderWithProviders(<PartyDetailPage />, {
      route: `/parties/${supplier.id}`,
      path: '/parties/:id',
    });

    expect(await screen.findByText('Archived')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Restore' }));

    await waitFor(() => {
      expect(restorePartyMock).toHaveBeenCalledWith(supplier.id);
    });

    await waitFor(() => {
      expect(screen.queryByText('Archived')).not.toBeInTheDocument();
      expect(screen.getByRole('link', { name: 'Edit' })).toBeInTheDocument();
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

    await screen.findByText('Archived');
    await user.click(screen.getByRole('button', { name: 'Restore' }));

    expect(await screen.findByText('This party is not archived.')).toBeInTheDocument();
    expect(screen.getByText('Archived')).toBeInTheDocument();
  });

  it('does not offer Restore on an active party', async () => {
    getPartyMock.mockResolvedValue(supplier);

    renderWithProviders(<PartyDetailPage />, {
      route: `/parties/${supplier.id}`,
      path: '/parties/:id',
    });

    await screen.findByRole('link', { name: 'Edit' });
    expect(screen.queryByRole('button', { name: 'Restore' })).not.toBeInTheDocument();
  });
});
