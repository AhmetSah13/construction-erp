import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import PartyFormPage from './PartyFormPage';
import { createParty, type Party } from './partiesApi';

vi.mock('./partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./partiesApi')>()),
  createParty: vi.fn(),
  updateParty: vi.fn(),
  getParty: vi.fn(),
}));

const createPartyMock = vi.mocked(createParty);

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

    await user.click(screen.getByRole('checkbox', { name: 'Customer' }));
    await user.click(screen.getByRole('button', { name: 'Save party' }));

    expect(await screen.findByText('Display name is required.')).toBeInTheDocument();
    expect(createPartyMock).not.toHaveBeenCalled();
  });

  it('refuses to submit without a role', async () => {
    const user = userEvent.setup();

    renderWithProviders(<PartyFormPage />, { route: '/parties/new' });

    await user.type(screen.getByLabelText('Display name'), 'Boğaziçi İnşaat');
    await user.click(screen.getByRole('button', { name: 'Save party' }));

    expect(await screen.findByText('Select at least one role.')).toBeInTheDocument();
    expect(createPartyMock).not.toHaveBeenCalled();
  });

  it('sends every role the user selected', async () => {
    const user = userEvent.setup();

    createPartyMock.mockResolvedValue({ ...created, roles: ['Supplier', 'Subcontractor'] });

    renderWithProviders(<PartyFormPage />, { route: '/parties/new' });

    await user.type(screen.getByLabelText('Display name'), 'Anadolu Yapı');
    await user.click(screen.getByRole('checkbox', { name: 'Supplier' }));
    await user.click(screen.getByRole('checkbox', { name: 'Subcontractor' }));

    await user.click(screen.getByRole('button', { name: 'Save party' }));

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

    const supplier = screen.getByRole('checkbox', { name: 'Supplier' });

    await user.click(supplier);
    expect(supplier).toBeChecked();

    await user.click(supplier);
    expect(supplier).not.toBeChecked();
  });

  it('refuses an email address that cannot be one', async () => {
    const user = userEvent.setup();

    renderWithProviders(<PartyFormPage />, { route: '/parties/new' });

    await user.type(screen.getByLabelText('Display name'), 'Anadolu Yapı');
    await user.click(screen.getByRole('checkbox', { name: 'Supplier' }));
    await user.type(screen.getByLabelText('Email'), 'not-an-email');

    await user.click(screen.getByRole('button', { name: 'Save party' }));

    expect(await screen.findByText('Enter a valid email address.')).toBeInTheDocument();
    expect(createPartyMock).not.toHaveBeenCalled();
  });

  it('shows the problem the server reported', async () => {
    const user = userEvent.setup();

    createPartyMock.mockRejectedValue(new ApiError(403, 'You may not create parties.'));

    renderWithProviders(<PartyFormPage />, { route: '/parties/new' });

    await user.type(screen.getByLabelText('Display name'), 'Anadolu Yapı');
    await user.click(screen.getByRole('checkbox', { name: 'Supplier' }));
    await user.click(screen.getByRole('button', { name: 'Save party' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('You may not create parties.');
  });
});
