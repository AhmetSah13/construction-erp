import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { listParties, type Party } from '../parties/partiesApi';
import { listProjects, type Project } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import CustomerReceivablesListPage from './CustomerReceivablesListPage';
import {
  listCustomerReceivables,
  postCustomerReceivable,
  reverseCustomerReceivable,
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
  listCustomerReceivables: vi.fn(),
  postCustomerReceivable: vi.fn(),
  reverseCustomerReceivable: vi.fn(),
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

const draft: CustomerReceivable = {
  id: 'receivable-1',
  receivableNumber: 'REC-DRAFT-1',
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

const posted: CustomerReceivable = {
  ...draft,
  id: 'receivable-2',
  receivableNumber: 'REC-POSTED-1',
  status: 'Posted',
  postedAtUtc: '2026-07-30T11:00:00Z',
};

const reversed: CustomerReceivable = {
  ...draft,
  id: 'receivable-3',
  receivableNumber: 'REC-REVERSED-1',
  status: 'Reversed',
  postedAtUtc: '2026-07-30T11:00:00Z',
  reversedAtUtc: '2026-07-30T12:00:00Z',
};

const listPage = (items: readonly CustomerReceivable[]) => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount: items.length,
  totalPages: 1,
});

describe('CustomerReceivablesListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(listCustomerReceivables).mockResolvedValue(listPage([draft]));
    vi.mocked(listParties).mockResolvedValue({
      items: [customer],
      page: 1,
      pageSize: 200,
      totalCount: 1,
      totalPages: 1,
    });
    vi.mocked(listProjects).mockResolvedValue({
      items: [project],
      page: 1,
      pageSize: 200,
      totalCount: 1,
      totalPages: 1,
    });
  });

  it('renders the Turkish list, columns and the operational-record note', async () => {
    renderWithProviders(<CustomerReceivablesListPage />, { route: '/customer-receivables' });

    expect(await screen.findByRole('heading', { name: 'Müşteri Alacakları' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni Alacak Kaydı' })).toBeInTheDocument();
    expect(
      screen.getByText(
        'Bu kayıt operasyonel müşteri alacağını temsil eder; fatura veya yasal muhasebe belgesi değildir.',
      ),
    ).toBeInTheDocument();
    expect(screen.queryByText(/fatura kesildi|muhasebe geliri/i)).not.toBeInTheDocument();

    await screen.findByText('REC-DRAFT-1');

    for (const header of [
      'Alacak Numarası',
      'Tarih',
      'Vade Tarihi',
      'Müşteri',
      'Proje',
      'Tutar',
      'Durum',
      'İşlemler',
    ]) {
      expect(screen.getByRole('columnheader', { name: header })).toBeInTheDocument();
    }

    expect(screen.getByText('30.08.2026')).toBeInTheDocument();
    expect(screen.getByText((content) => content.includes('100.000,00'))).toBeInTheDocument();
  });

  it('offers lifecycle-specific actions for draft, posted and reversed records', async () => {
    const user = userEvent.setup();

    vi.mocked(listCustomerReceivables).mockResolvedValue(listPage([draft, posted, reversed]));

    renderWithProviders(<CustomerReceivablesListPage />, { route: '/customer-receivables' });

    await user.click(await screen.findByRole('button', { name: 'REC-DRAFT-1 işlemleri' }));
    let menu = screen.getByRole('menu');
    expect(within(menu).getByText('İncele')).toBeInTheDocument();
    expect(within(menu).getByText('Düzenle')).toBeInTheDocument();
    expect(within(menu).getByText('Kesinleştir')).toBeInTheDocument();
    expect(within(menu).queryByText('Ters Çevir')).not.toBeInTheDocument();
    await user.keyboard('{Escape}');

    await user.click(screen.getByRole('button', { name: 'REC-POSTED-1 işlemleri' }));
    menu = screen.getByRole('menu');
    expect(within(menu).getByText('İncele')).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Tahsilat Kaydet' })).toHaveAttribute(
      'href',
      `/customer-collections/new?receivableId=${posted.id}`,
    );
    expect(within(menu).getByText('Ters Çevir')).toBeInTheDocument();
    expect(within(menu).queryByText('Düzenle')).not.toBeInTheDocument();
    await user.keyboard('{Escape}');

    await user.click(screen.getByRole('button', { name: 'REC-REVERSED-1 işlemleri' }));
    menu = screen.getByRole('menu');
    expect(within(menu).getByText('İncele')).toBeInTheDocument();
    expect(within(menu).queryByText('Düzenle')).not.toBeInTheDocument();
    expect(within(menu).queryByText('Kesinleştir')).not.toBeInTheDocument();
    expect(within(menu).queryByText('Ters Çevir')).not.toBeInTheDocument();
  });

  it('passes search and every filter, including both date ranges, to the API', async () => {
    const user = userEvent.setup();

    renderWithProviders(<CustomerReceivablesListPage />, { route: '/customer-receivables' });
    await screen.findByText('REC-DRAFT-1');

    await user.click(screen.getByRole('button', { name: /^Filtreler/ }));
    await user.type(screen.getByLabelText('Ara'), 'REC');
    await user.selectOptions(screen.getByLabelText('Müşteri'), customer.id);
    await user.selectOptions(screen.getByLabelText('Proje'), project.id);
    await user.selectOptions(screen.getByLabelText('Durum'), 'Posted');
    await user.type(screen.getByLabelText('Alacak tarihi (başlangıç)'), '2026-07-01');
    await user.type(screen.getByLabelText('Alacak tarihi (bitiş)'), '2026-07-31');
    await user.type(screen.getByLabelText('Vade tarihi (başlangıç)'), '2026-08-01');
    await user.type(screen.getByLabelText('Vade tarihi (bitiş)'), '2026-08-31');

    await waitFor(() =>
      expect(listCustomerReceivables).toHaveBeenLastCalledWith(
        expect.objectContaining({
          search: 'REC',
          customerPartyId: customer.id,
          projectId: project.id,
          status: 'Posted',
          fromDate: '2026-07-01',
          toDate: '2026-07-31',
          dueFromDate: '2026-08-01',
          dueToDate: '2026-08-31',
          page: 1,
        }),
      ),
    );
  });

  it('renders loading and empty states', async () => {
    vi.mocked(listCustomerReceivables).mockImplementation(() => new Promise(() => undefined));

    const view = renderWithProviders(<CustomerReceivablesListPage />, {
      route: '/customer-receivables',
    });
    expect(screen.getByText('Müşteri alacakları yükleniyor…')).toBeInTheDocument();
    view.unmount();

    vi.mocked(listCustomerReceivables).mockResolvedValue(listPage([]));
    renderWithProviders(<CustomerReceivablesListPage />, { route: '/customer-receivables' });
    expect(await screen.findByText('Alacak bulunamadı')).toBeInTheDocument();
  });

  it('posts a draft only after the confirmation is accepted', async () => {
    const user = userEvent.setup();

    vi.mocked(postCustomerReceivable).mockResolvedValue({ ...draft, status: 'Posted' });

    renderWithProviders(<CustomerReceivablesListPage />, { route: '/customer-receivables' });

    await user.click(await screen.findByRole('button', { name: 'REC-DRAFT-1 işlemleri' }));
    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));

    expect(
      screen.getByText(
        'Bu alacak kesinleştirilecek ve müşteri alacağı hareketi oluşturulacak. Kesinleşen kayıt doğrudan düzenlenemez.',
      ),
    ).toBeInTheDocument();
    expect(postCustomerReceivable).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Alacağı Kesinleştir' }));

    await waitFor(() =>
      expect(postCustomerReceivable).toHaveBeenCalledWith(draft.id, expect.anything()),
    );
  });

  it('explains the counter-record before reversing a posted receivable', async () => {
    const user = userEvent.setup();

    vi.mocked(listCustomerReceivables).mockResolvedValue(listPage([posted]));
    vi.mocked(reverseCustomerReceivable).mockResolvedValue({ ...posted, status: 'Reversed' });

    renderWithProviders(<CustomerReceivablesListPage />, { route: '/customer-receivables' });

    await user.click(await screen.findByRole('button', { name: 'REC-POSTED-1 işlemleri' }));
    await user.click(screen.getByRole('menuitem', { name: 'Ters Çevir' }));

    expect(
      screen.getByText(
        'Bu alacak için eşit tutarda ters kayıt oluşturulacak. Orijinal kayıt silinmeyecek ve finansal geçmiş korunacaktır.',
      ),
    ).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Alacağı Ters Çevir' }));

    await waitFor(() =>
      expect(reverseCustomerReceivable).toHaveBeenCalledWith(posted.id, expect.anything()),
    );
  });

  it('keeps the reversal dialog open and explains a collection-blocked conflict', async () => {
    const user = userEvent.setup();

    vi.mocked(listCustomerReceivables).mockResolvedValue(listPage([posted]));
    vi.mocked(reverseCustomerReceivable).mockRejectedValue(
      new ApiError(
        409,
        'This receivable has active posted collections. Reverse those collections first; drafts do not block reversal.',
      ),
    );

    renderWithProviders(<CustomerReceivablesListPage />, { route: '/customer-receivables' });

    await user.click(await screen.findByRole('button', { name: 'REC-POSTED-1 işlemleri' }));
    await user.click(screen.getByRole('menuitem', { name: 'Ters Çevir' }));
    await user.click(screen.getByRole('button', { name: 'Alacağı Ters Çevir' }));

    expect(
      await screen.findByText(
        'Bu alacak için kesinleşmiş tahsilat bulunduğundan kayıt ters çevrilemez. Önce ilgili tahsilatları ters çevirin.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();
  });
});
