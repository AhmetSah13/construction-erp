import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import PartyFormPage from './PartyFormPage';
import { createParty, getParty, updateParty, type Party } from './partiesApi';

vi.mock('./partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./partiesApi')>()),
  createParty: vi.fn(),
  updateParty: vi.fn(),
  getParty: vi.fn(),
}));

const createPartyMock = vi.mocked(createParty);
const updatePartyMock = vi.mocked(updateParty);
const getPartyMock = vi.mocked(getParty);

const created: Party = {
  id: '0198f2d0-0000-7000-8000-000000000002',
  displayName: 'Boğaziçi İnşaat',
  kind: 'Organization',
  roles: ['Customer'],
  taxNumber: null,
  taxOffice: null,
  email: null,
  phone: null,
  address: null,
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

describe('PartyFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('refuses to submit without a display name', async () => {
    const user = userEvent.setup();

    renderWithProviders(<PartyFormPage />, { route: '/parties/new' });

    expect(screen.getByRole('heading', { name: 'Yeni Cari' })).toBeInTheDocument();
    await user.click(screen.getByRole('checkbox', { name: 'Müşteri' }));
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Cari adı / unvanı zorunludur.')).toBeInTheDocument();
    expect(createPartyMock).not.toHaveBeenCalled();
  });

  it('refuses to submit without a role', async () => {
    const user = userEvent.setup();

    renderWithProviders(<PartyFormPage />, { route: '/parties/new' });

    await user.type(screen.getByLabelText(/Cari Adı \/ Unvanı/), 'Boğaziçi İnşaat');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('En az bir cari rolü seçin.')).toBeInTheDocument();
    expect(createPartyMock).not.toHaveBeenCalled();
  });

  it('sends every role the user selected', async () => {
    const user = userEvent.setup();

    createPartyMock.mockResolvedValue({ ...created, roles: ['Supplier', 'Subcontractor'] });

    renderWithProviders(<PartyFormPage />, { route: '/parties/new' });

    await user.type(screen.getByLabelText(/Cari Adı \/ Unvanı/), 'Anadolu Yapı');
    await user.click(screen.getByRole('checkbox', { name: 'Tedarikçi' }));
    await user.click(screen.getByRole('checkbox', { name: 'Taşeron' }));

    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createPartyMock).toHaveBeenCalledWith(
        expect.objectContaining({
          displayName: 'Anadolu Yapı',
          kind: 'Organization',
          roles: ['Supplier', 'Subcontractor'],
        }),
      );
    });

    expect(await screen.findByTestId('navigated')).toBeInTheDocument();
  });

  it('lets a role be deselected again', async () => {
    const user = userEvent.setup();

    renderWithProviders(<PartyFormPage />, { route: '/parties/new' });

    const supplier = screen.getByRole('checkbox', { name: 'Tedarikçi' });

    await user.click(supplier);
    expect(supplier).toBeChecked();

    await user.click(supplier);
    expect(supplier).not.toBeChecked();
  });

  it('refuses an email address that cannot be one', async () => {
    const user = userEvent.setup();

    renderWithProviders(<PartyFormPage />, { route: '/parties/new' });

    await user.type(screen.getByLabelText(/Cari Adı \/ Unvanı/), 'Anadolu Yapı');
    await user.click(screen.getByRole('checkbox', { name: 'Tedarikçi' }));
    await user.type(screen.getByLabelText('E-posta'), 'not-an-email');

    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Geçerli bir e-posta adresi girin.')).toBeInTheDocument();
    expect(createPartyMock).not.toHaveBeenCalled();
  });

  it('loads an existing party for edit and saves updates', async () => {
    const user = userEvent.setup();

    getPartyMock.mockResolvedValue(created);
    updatePartyMock.mockResolvedValue({ ...created, displayName: 'Boğaziçi Güncel' });

    renderWithProviders(<PartyFormPage />, {
      route: `/parties/${created.id}/edit`,
      path: '/parties/:id/edit',
    });

    expect(await screen.findByRole('heading', { name: 'Cariyi Düzenle' })).toBeInTheDocument();
    expect(screen.getByLabelText(/Cari Adı \/ Unvanı/)).toHaveValue('Boğaziçi İnşaat');

    await user.clear(screen.getByLabelText(/Cari Adı \/ Unvanı/));
    await user.type(screen.getByLabelText(/Cari Adı \/ Unvanı/), 'Boğaziçi Güncel');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(updatePartyMock).toHaveBeenCalledWith(
        created.id,
        expect.objectContaining({ displayName: 'Boğaziçi Güncel' }),
      );
    });
  });

  it('shows the problem the server reported', async () => {
    const user = userEvent.setup();

    createPartyMock.mockRejectedValue(new ApiError(403, 'You may not create parties.'));

    renderWithProviders(<PartyFormPage />, { route: '/parties/new' });

    await user.type(screen.getByLabelText(/Cari Adı \/ Unvanı/), 'Anadolu Yapı');
    await user.click(screen.getByRole('checkbox', { name: 'Tedarikçi' }));
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('You may not create parties.');
  });

  it('blocks editing when the party is archived', async () => {
    getPartyMock.mockResolvedValue({ ...created, isArchived: true });

    renderWithProviders(<PartyFormPage />, {
      route: `/parties/${created.id}/edit`,
      path: '/parties/:id/edit',
    });

    expect(
      await screen.findByText('Bu cari arşivlendiği için artık düzenlenemez.'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
  });
});
