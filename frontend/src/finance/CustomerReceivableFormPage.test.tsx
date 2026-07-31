import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { listParties, type Party } from '../parties/partiesApi';
import { listProjects, type Project } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import CustomerReceivableFormPage from './CustomerReceivableFormPage';
import {
  createCustomerReceivable,
  getCustomerReceivable,
  updateCustomerReceivable,
  type CustomerReceivable,
} from './customerReceivablesApi';

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));
vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  listProjects: vi.fn(),
}));
vi.mock('./customerReceivablesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./customerReceivablesApi')>()),
  getCustomerReceivable: vi.fn(),
  createCustomerReceivable: vi.fn(),
  updateCustomerReceivable: vi.fn(),
}));

const customer: Party = {
  id: 'customer-1',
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

const archivedCustomer: Party = {
  ...customer,
  id: 'customer-2',
  displayName: 'Arşivlenmiş Müşteri',
  isArchived: true,
};

const supplierOnly: Party = {
  ...customer,
  id: 'customer-3',
  displayName: 'Yalnızca Tedarikçi',
  roles: ['Supplier'],
};

const project: Project = {
  id: 'project-1',
  code: 'SITE-1',
  name: 'Kadıköy Rezidans',
  customerPartyId: customer.id,
  customerDisplayName: customer.displayName,
  location: null,
  startDate: null,
  expectedEndDate: null,
  status: 'Active',
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

const archivedProject: Project = {
  ...project,
  id: 'project-2',
  code: 'SITE-OLD',
  name: 'Kapanmış Şantiye',
  isArchived: true,
};

const draft: CustomerReceivable = {
  id: 'receivable-1',
  receivableNumber: 'REC-1',
  customerPartyId: customer.id,
  customerDisplayName: customer.displayName,
  projectId: project.id,
  projectCode: project.code,
  projectName: project.name,
  receivableDate: '2026-07-30',
  dueDate: '2026-08-30',
  description: 'Hakediş 1',
  amount: 100_000,
  currency: 'TRY',
  status: 'Draft',
  reversalOfReceivableId: null,
  createdAtUtc: '2026-07-30T10:00:00Z',
  updatedAtUtc: '2026-07-30T10:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
};

describe('CustomerReceivableFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listParties).mockResolvedValue({
      items: [customer, archivedCustomer, supplierOnly],
      page: 1,
      pageSize: 200,
      totalCount: 3,
      totalPages: 1,
    });
    vi.mocked(listProjects).mockResolvedValue({
      items: [project, archivedProject],
      page: 1,
      pageSize: 200,
      totalCount: 2,
      totalPages: 1,
    });
  });

  it('renders the Turkish sections and offers only active Customer-role parties', async () => {
    renderWithProviders(<CustomerReceivableFormPage />, { route: '/customer-receivables/new' });

    expect(await screen.findByRole('heading', { name: 'Yeni Alacak Kaydı' })).toBeInTheDocument();
    expect(screen.getByText('Alacak Bilgileri')).toBeInTheDocument();
    expect(screen.getByText('Tutar ve Açıklama')).toBeInTheDocument();
    expect(
      screen.getByText(
        'Bu kayıt operasyonel müşteri alacağını temsil eder; fatura veya yasal muhasebe belgesi değildir.',
      ),
    ).toBeInTheDocument();

    const customerSelect = await screen.findByLabelText('Müşteri');
    await waitFor(() =>
      expect(screen.getByRole('option', { name: customer.displayName })).toBeInTheDocument(),
    );
    expect(
      screen.queryByRole('option', { name: archivedCustomer.displayName }),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole('option', { name: supplierOnly.displayName }),
    ).not.toBeInTheDocument();
    expect(customerSelect).toBeInTheDocument();

    // The project is optional and archived projects are not assignable.
    expect(screen.getByRole('option', { name: 'Proje seçilmedi' })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: 'SITE-1 · Kadıköy Rezidans' })).toBeInTheDocument();
    expect(
      screen.queryByRole('option', { name: 'SITE-OLD · Kapanmış Şantiye' }),
    ).not.toBeInTheDocument();

    expect(screen.getByLabelText('Para Birimi')).toHaveValue('TRY');
  });

  it('requires the customer, date, amount and description before submitting', async () => {
    const user = userEvent.setup();

    renderWithProviders(<CustomerReceivableFormPage />, { route: '/customer-receivables/new' });

    await screen.findByLabelText('Müşteri');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Müşteri zorunludur.')).toBeInTheDocument();
    expect(screen.getByText('Tutar zorunludur.')).toBeInTheDocument();
    expect(screen.getByText('Açıklama zorunludur.')).toBeInTheDocument();
    expect(createCustomerReceivable).not.toHaveBeenCalled();
  });

  it('rejects a due date earlier than the receivable date', async () => {
    const user = userEvent.setup();

    renderWithProviders(<CustomerReceivableFormPage />, { route: '/customer-receivables/new' });

    await waitFor(() =>
      expect(screen.getByRole('option', { name: customer.displayName })).toBeInTheDocument(),
    );
    await user.selectOptions(screen.getByLabelText('Müşteri'), customer.id);
    await user.clear(screen.getByLabelText('Alacak Tarihi'));
    await user.type(screen.getByLabelText('Alacak Tarihi'), '2026-07-30');
    await user.type(screen.getByLabelText('Vade Tarihi'), '2026-07-29');
    await user.type(screen.getByLabelText('Tutar'), '100000');
    await user.type(screen.getByLabelText('Açıklama'), 'Hakediş 1');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(
      await screen.findByText('Vade tarihi, alacak tarihinden önce olamaz.'),
    ).toBeInTheDocument();
    expect(createCustomerReceivable).not.toHaveBeenCalled();
  });

  it('rejects an amount with more than two decimal places', async () => {
    const user = userEvent.setup();

    renderWithProviders(<CustomerReceivableFormPage />, { route: '/customer-receivables/new' });

    await waitFor(() =>
      expect(screen.getByRole('option', { name: customer.displayName })).toBeInTheDocument(),
    );
    await user.selectOptions(screen.getByLabelText('Müşteri'), customer.id);
    await user.type(screen.getByLabelText('Tutar'), '100.999');
    await user.type(screen.getByLabelText('Açıklama'), 'Hakediş 1');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText(/En fazla iki ondalık basamaklı/)).toBeInTheDocument();
    expect(createCustomerReceivable).not.toHaveBeenCalled();
  });

  it('creates a receivable with a decimal-safe amount and a null project', async () => {
    const user = userEvent.setup();

    vi.mocked(createCustomerReceivable).mockResolvedValue(draft);

    renderWithProviders(<CustomerReceivableFormPage />, { route: '/customer-receivables/new' });

    await waitFor(() =>
      expect(screen.getByRole('option', { name: customer.displayName })).toBeInTheDocument(),
    );
    await user.selectOptions(screen.getByLabelText('Müşteri'), customer.id);
    await user.clear(screen.getByLabelText('Alacak Tarihi'));
    await user.type(screen.getByLabelText('Alacak Tarihi'), '2026-07-30');
    await user.type(screen.getByLabelText('Tutar'), '100000.50');
    await user.type(screen.getByLabelText('Açıklama'), 'Hakediş 1');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() =>
      expect(createCustomerReceivable).toHaveBeenCalledWith({
        customerPartyId: customer.id,
        projectId: null,
        receivableDate: '2026-07-30',
        dueDate: null,
        description: 'Hakediş 1',
        amount: 100_000.5,
        currency: 'TRY',
      }),
    );
  });

  it('does not submit twice while the first save is still in flight', async () => {
    const user = userEvent.setup();

    let resolveSave: ((value: CustomerReceivable) => void) | undefined;
    vi.mocked(createCustomerReceivable).mockReturnValue(
      new Promise<CustomerReceivable>((resolve) => {
        resolveSave = resolve;
      }),
    );

    renderWithProviders(<CustomerReceivableFormPage />, { route: '/customer-receivables/new' });

    await waitFor(() =>
      expect(screen.getByRole('option', { name: customer.displayName })).toBeInTheDocument(),
    );
    await user.selectOptions(screen.getByLabelText('Müşteri'), customer.id);
    await user.type(screen.getByLabelText('Tutar'), '100000');
    await user.type(screen.getByLabelText('Açıklama'), 'Hakediş 1');

    const submit = screen.getByRole('button', { name: 'Kaydet' });
    await user.click(submit);

    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled(),
    );
    await user.click(screen.getByRole('button', { name: 'Kaydediliyor…' }));

    expect(createCustomerReceivable).toHaveBeenCalledTimes(1);

    resolveSave?.(draft);
    await waitFor(() => expect(screen.getByTestId('navigated')).toBeInTheDocument());
  });

  it('surfaces a backend rejection in Turkish without leaving the form', async () => {
    const user = userEvent.setup();

    vi.mocked(createCustomerReceivable).mockRejectedValue(
      new ApiError(400, 'The selected party must have the Customer role.'),
    );

    renderWithProviders(<CustomerReceivableFormPage />, { route: '/customer-receivables/new' });

    await waitFor(() =>
      expect(screen.getByRole('option', { name: customer.displayName })).toBeInTheDocument(),
    );
    await user.selectOptions(screen.getByLabelText('Müşteri'), customer.id);
    await user.type(screen.getByLabelText('Tutar'), '100000');
    await user.type(screen.getByLabelText('Açıklama'), 'Hakediş 1');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(
      await screen.findByText(
        'Seçilen cari Müşteri rolüne sahip değil. Yalnızca Müşteri rolündeki cariler için alacak kaydedilebilir.',
      ),
    ).toBeInTheDocument();
    expect(screen.queryByTestId('navigated')).not.toBeInTheDocument();
  });

  it('loads a draft for editing and updates it', async () => {
    const user = userEvent.setup();

    vi.mocked(getCustomerReceivable).mockResolvedValue(draft);
    vi.mocked(updateCustomerReceivable).mockResolvedValue(draft);

    renderWithProviders(<CustomerReceivableFormPage />, {
      route: `/customer-receivables/${draft.id}/edit`,
      path: '/customer-receivables/:id/edit',
    });

    expect(await screen.findByRole('heading', { name: 'Alacağı Düzenle' })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText('Tutar')).toHaveValue('100000'));
    expect(screen.getByLabelText('Vade Tarihi')).toHaveValue('2026-08-30');

    await user.clear(screen.getByLabelText('Açıklama'));
    await user.type(screen.getByLabelText('Açıklama'), 'Hakediş 1 revize');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() =>
      expect(updateCustomerReceivable).toHaveBeenCalledWith(
        draft.id,
        expect.objectContaining({ description: 'Hakediş 1 revize', amount: 100_000 }),
      ),
    );
  });

  it('refuses to edit a receivable that is no longer a draft', async () => {
    vi.mocked(getCustomerReceivable).mockResolvedValue({ ...draft, status: 'Posted' });

    renderWithProviders(<CustomerReceivableFormPage />, {
      route: `/customer-receivables/${draft.id}/edit`,
      path: '/customer-receivables/:id/edit',
    });

    expect(
      await screen.findByText('Yalnızca taslak alacak kayıtları düzenlenebilir.'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
  });
});
