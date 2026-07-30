import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { renderWithProviders } from '../test/renderWithProviders';
import PartiesListPage from './PartiesListPage';
import { archiveParty, listParties, restoreParty, type Party } from './partiesApi';

vi.mock('./partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./partiesApi')>()),
  listParties: vi.fn(),
  archiveParty: vi.fn(),
  restoreParty: vi.fn(),
}));

const listPartiesMock = vi.mocked(listParties);
const archivePartyMock = vi.mocked(archiveParty);
const restorePartyMock = vi.mocked(restoreParty);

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

async function openRowMenu(user: ReturnType<typeof userEvent.setup>, name: string): Promise<void> {
  await user.click(screen.getByRole('button', { name: `${name} işlemleri` }));
}

describe('PartiesListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows Turkish list chrome and every role a party holds', async () => {
    listPartiesMock.mockResolvedValue(page([supplier]));

    renderWithProviders(<PartiesListPage />);

    expect(await screen.findByRole('heading', { name: 'Cariler' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni Cari' })).toBeInTheDocument();
    expect(await screen.findByRole('link', { name: 'Anadolu Yapı' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Cari Adı / Unvanı' })).toBeInTheDocument();
    expect(screen.getAllByText('Tüzel Kişi').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Tedarikçi').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Taşeron').length).toBeGreaterThan(0);
    expect(screen.getByText('Aktif')).toBeInTheDocument();
  });

  it('shows a loading skeleton while the list is pending', () => {
    listPartiesMock.mockReturnValue(new Promise(() => undefined));

    renderWithProviders(<PartiesListPage />);

    expect(screen.getByRole('status')).toHaveTextContent('Cariler yükleniyor…');
  });

  it('shows an empty state instead of an empty table', async () => {
    listPartiesMock.mockResolvedValue(page([]));

    renderWithProviders(<PartiesListPage />);

    expect(await screen.findByText('Cari bulunamadı')).toBeInTheDocument();
    expect(screen.getByText(/Bu filtreye uyan cari yok/)).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('reports a failed request', async () => {
    listPartiesMock.mockRejectedValue(new ApiError(403, 'You may not view parties.'));

    renderWithProviders(<PartiesListPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent('You may not view parties.');
  });

  it('passes search, kind, role and archive filters to the API', async () => {
    const user = userEvent.setup();

    listPartiesMock.mockResolvedValue(page([supplier]));

    renderWithProviders(<PartiesListPage />);

    await screen.findByRole('link', { name: 'Anadolu Yapı' });

    await user.type(screen.getByLabelText('Ara'), 'anadolu');
    await user.selectOptions(screen.getByLabelText('Cari Türü'), 'Organization');
    await user.selectOptions(screen.getByLabelText('Cari Rolü'), 'Customer');
    await user.click(screen.getByLabelText('Arşivlenenleri Göster'));

    await waitFor(() => {
      expect(listPartiesMock).toHaveBeenLastCalledWith(
        expect.objectContaining({
          search: 'anadolu',
          kind: 'Organization',
          role: 'Customer',
          includeArchived: true,
          page: 1,
        }),
      );
    });
  });

  it('archives a party from the action menu only after confirmation', async () => {
    const user = userEvent.setup();

    listPartiesMock.mockResolvedValue(page([supplier]));
    archivePartyMock.mockResolvedValue({ ...supplier, isArchived: true });

    renderWithProviders(<PartiesListPage />);

    await screen.findByRole('link', { name: 'Anadolu Yapı' });
    await openRowMenu(user, 'Anadolu Yapı');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));

    expect(archivePartyMock).not.toHaveBeenCalled();
    expect(
      screen.getByText(/Bu cari arşivlenecek. Yeni proje ve finans işlemlerinde kullanılamaz/),
    ).toBeInTheDocument();

    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Arşivle' }),
    );

    await waitFor(() => {
      expect(archivePartyMock.mock.calls[0]?.[0]).toBe(supplier.id);
    });
  });

  it('offers restore instead of archive for an archived party', async () => {
    const user = userEvent.setup();

    listPartiesMock.mockResolvedValue(page([{ ...supplier, isArchived: true }]));
    restorePartyMock.mockResolvedValue(supplier);

    renderWithProviders(<PartiesListPage />);

    const row = (await screen.findByRole('link', { name: 'Anadolu Yapı' })).closest('tr')!;
    expect(within(row).getByText('Arşivlendi')).toBeInTheDocument();

    await openRowMenu(user, 'Anadolu Yapı');
    expect(screen.queryByRole('menuitem', { name: 'Arşivle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Geri Yükle' })).toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'İncele' })).toBeInTheDocument();
  });
});
