import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import type { PagedResult } from '../api/pagination';
import { renderWithProviders } from '../test/renderWithProviders';
import PartiesListPage from './PartiesListPage';
import { archiveParty, listParties, type Party } from './partiesApi';

vi.mock('./partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./partiesApi')>()),
  listParties: vi.fn(),
  archiveParty: vi.fn(),
}));

const listPartiesMock = vi.mocked(listParties);
const archivePartyMock = vi.mocked(archiveParty);

const supplier: Party = {
  id: '0198f2d0-0000-7000-8000-000000000002',
  displayName: 'Anadolu Yapı',
  kind: 'Organization',
  roles: ['Supplier', 'Subcontractor'],
  taxNumber: '1234567890',
  taxOffice: null,
  email: 'info@anadolu.test',
  phone: null,
  address: null,
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

function page(items: Party[]): PagedResult<Party> {
  return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 };
}

describe('PartiesListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows every role a party holds', async () => {
    listPartiesMock.mockResolvedValue(page([supplier]));

    renderWithProviders(<PartiesListPage />);

    expect(await screen.findByRole('link', { name: 'Anadolu Yapı' })).toBeInTheDocument();
    expect(screen.getByText('Supplier, Subcontractor')).toBeInTheDocument();
  });

  it('shows an empty state instead of an empty table', async () => {
    listPartiesMock.mockResolvedValue(page([]));

    renderWithProviders(<PartiesListPage />);

    expect(await screen.findByText(/No parties match this filter/)).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('passes the role filter to the API', async () => {
    const user = userEvent.setup();

    listPartiesMock.mockResolvedValue(page([supplier]));

    renderWithProviders(<PartiesListPage />);

    await screen.findByRole('link', { name: 'Anadolu Yapı' });

    await user.selectOptions(screen.getByLabelText('Role'), 'Customer');

    await waitFor(() => {
      expect(listPartiesMock).toHaveBeenLastCalledWith(
        expect.objectContaining({ role: 'Customer', page: 1 }),
      );
    });
  });

  it('archives a party only after the action is confirmed', async () => {
    const user = userEvent.setup();

    listPartiesMock.mockResolvedValue(page([supplier]));
    archivePartyMock.mockResolvedValue({ ...supplier, isArchived: true });

    renderWithProviders(<PartiesListPage />);

    await screen.findByRole('link', { name: 'Anadolu Yapı' });

    await user.click(screen.getByRole('button', { name: 'Archive' }));

    expect(archivePartyMock).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Yes, archive' }));

    await waitFor(() => {
      // React Query passes a context object as a second argument; only the identifier
      // the page chose is this test's business.
      expect(archivePartyMock.mock.calls[0]?.[0]).toBe(supplier.id);
    });
  });
});
