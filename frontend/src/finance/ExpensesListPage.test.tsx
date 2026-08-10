import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { listParties } from '../parties/partiesApi';
import { listProjects } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import ExpensesListPage from './ExpensesListPage';
import { listExpenses, postExpense, reverseExpense, type Expense } from './expensesApi';

vi.mock('./expensesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./expensesApi')>()),
  listExpenses: vi.fn(),
  postExpense: vi.fn(),
  reverseExpense: vi.fn(),
}));

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));

vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  listProjects: vi.fn(),
}));

const listMock = vi.mocked(listExpenses);
const postMock = vi.mocked(postExpense);
const reverseMock = vi.mocked(reverseExpense);
const listPartiesMock = vi.mocked(listParties);
const listProjectsMock = vi.mocked(listProjects);

const draft: Expense = {
  id: '0198f2d0-0000-7000-8000-000000000401',
  expenseNumber: 'EXP-DRAFT-1',
  supplierPartyId: '0198f2d0-0000-7000-8000-000000000402',
  supplierDisplayName: 'Anadolu Yapı',
  projectId: '0198f2d0-0000-7000-8000-000000000403',
  projectCode: 'SITE-1',
  projectName: 'Riverside',
  expenseDate: '2026-07-30',
  description: 'Cement',
  amount: 100_000,
  currency: 'TRY',
  status: 'Draft',
  sourceType: 'Manual',
  sourceDocumentId: null,
  reversalOfExpenseId: null,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
};

const posted: Expense = {
  ...draft,
  id: '0198f2d0-0000-7000-8000-000000000404',
  expenseNumber: 'EXP-POSTED-1',
  status: 'Posted',
  postedAtUtc: '2026-07-30T10:00:00Z',
};

const reversed: Expense = {
  ...posted,
  id: '0198f2d0-0000-7000-8000-000000000405',
  expenseNumber: 'EXP-REV-1',
  status: 'Reversed',
  reversedAtUtc: '2026-07-30T12:00:00Z',
};

function page(items: Expense[]): PagedResult<Expense> {
  return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 };
}

async function openRowMenu(
  user: ReturnType<typeof userEvent.setup>,
  expenseNumber: string,
): Promise<void> {
  await user.click(screen.getByRole('button', { name: `${expenseNumber} işlemleri` }));
}

describe('ExpensesListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listPartiesMock.mockImplementation(async (params) => {
      if (params.role === 'Subcontractor') {
        return {
          items: [
            {
              id: '0198f2d0-0000-7000-8000-000000000501',
              displayName: 'Karadeniz Taşeron',
              kind: 'Organization',
              roles: ['Subcontractor'],
              taxNumber: null,
              taxOffice: null,
              email: null,
              phone: null,
              address: null,
              isArchived: false,
              createdAtUtc: '2026-07-30T09:00:00Z',
              updatedAtUtc: '2026-07-30T09:00:00Z',
            },
          ],
          page: 1,
          pageSize: 200,
          totalCount: 1,
          totalPages: 1,
        };
      }

      return {
        items: [
          {
            id: draft.supplierPartyId,
            displayName: 'Anadolu Yapı',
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
          },
        ],
        page: 1,
        pageSize: 200,
        totalCount: 1,
        totalPages: 1,
      };
    });
    listProjectsMock.mockResolvedValue({
      items: [
        {
          id: draft.projectId!,
          code: 'SITE-1',
          name: 'Riverside',
          customerPartyId: null,
          customerDisplayName: null,
          location: null,
          startDate: null,
          expectedEndDate: null,
          status: 'Active',
          isArchived: false,
          createdAtUtc: '2026-07-30T09:00:00Z',
          updatedAtUtc: '2026-07-30T09:00:00Z',
        },
      ],
      page: 1,
      pageSize: 200,
      totalCount: 1,
      totalPages: 1,
    });
  });

  it('shows Turkish list labels and status badges', async () => {
    listMock.mockResolvedValue(page([draft, posted, reversed]));

    renderWithProviders(<ExpensesListPage />);

    expect(await screen.findByRole('heading', { name: 'Giderler' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni Gider' })).toBeInTheDocument();
    expect(await screen.findByRole('link', { name: 'EXP-DRAFT-1' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Gider Numarası' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Tedarikçi' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Proje' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Tutar' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Durum' })).toBeInTheDocument();
    expect(screen.getAllByText('Taslak').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Kesinleşti').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Ters Çevrildi').length).toBeGreaterThan(0);
  });

  it('shows a loading skeleton while the list is pending', () => {
    listMock.mockReturnValue(new Promise(() => undefined));

    renderWithProviders(<ExpensesListPage />);

    expect(screen.getByRole('status')).toHaveTextContent('Giderler yükleniyor…');
  });

  it('shows an empty state instead of an empty table', async () => {
    listMock.mockResolvedValue(page([]));

    renderWithProviders(<ExpensesListPage />);

    expect(await screen.findByText('Manuel gider kaydı yok')).toBeInTheDocument();
    expect(
      screen.getByText(/Mal alımlarından oluşan borçlar Satın Alma ve Mal Girişleri/),
    ).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Satın Alma' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Mal Girişleri' })).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('reports a failed request', async () => {
    listMock.mockRejectedValue(new ApiError(403, 'You may not view expenses.'));

    renderWithProviders(<ExpensesListPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent('You may not view expenses.');
  });

  it('passes search, supplier, project, status and date filters to the API', async () => {
    const user = userEvent.setup();

    listMock.mockResolvedValue(page([draft]));

    renderWithProviders(<ExpensesListPage />);

    await screen.findByRole('link', { name: 'EXP-DRAFT-1' });

    await user.click(screen.getByRole('button', { name: /^Filtreler/ }));
    await user.type(screen.getByLabelText('Ara'), 'cement');
    await user.selectOptions(screen.getByLabelText('Tedarikçi'), draft.supplierPartyId);
    await user.selectOptions(screen.getByLabelText('Proje'), draft.projectId!);
    await user.selectOptions(screen.getByLabelText('Durum'), 'Posted');
    await user.type(screen.getByLabelText('Başlangıç tarihi'), '2026-07-01');
    await user.type(screen.getByLabelText('Bitiş tarihi'), '2026-07-31');

    await waitFor(() => {
      expect(listMock).toHaveBeenLastCalledWith(
        expect.objectContaining({
          search: 'cement',
          supplierPartyId: draft.supplierPartyId,
          projectId: draft.projectId,
          status: 'Posted',
          fromDate: '2026-07-01',
          toDate: '2026-07-31',
          page: 1,
        }),
      );
    });
  });

  it('offers draft actions including post confirmation', async () => {
    const user = userEvent.setup();

    listMock.mockResolvedValue(page([draft]));
    postMock.mockResolvedValue(posted);

    renderWithProviders(<ExpensesListPage />);

    await screen.findByRole('link', { name: 'EXP-DRAFT-1' });
    await openRowMenu(user, 'EXP-DRAFT-1');
    expect(screen.getByRole('menuitem', { name: 'İncele' })).toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Düzenle' })).toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Ters Çevir' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));
    expect(postMock).not.toHaveBeenCalled();
    expect(screen.getByText(/tedarikçiye borç hareketi oluşturulacak/)).toBeInTheDocument();

    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Gideri Kesinleştir' }),
    );

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(draft.id);
    });
  });

  it('includes active subcontractors in the supplier filter without duplicating dual-role parties', async () => {
    listPartiesMock.mockImplementation(async (params) => {
      const dualRole = {
        id: '0198f2d0-0000-7000-8000-000000000502',
        displayName: 'Çift Rollü Firma',
        kind: 'Organization' as const,
        roles: ['Supplier', 'Subcontractor'] as const,
        taxNumber: null,
        taxOffice: null,
        email: null,
        phone: null,
        address: null,
        isArchived: false,
        createdAtUtc: '2026-07-30T09:00:00Z',
        updatedAtUtc: '2026-07-30T09:00:00Z',
      };

      if (params.role === 'Subcontractor') {
        return {
          items: [
            {
              id: '0198f2d0-0000-7000-8000-000000000501',
              displayName: 'Karadeniz Taşeron',
              kind: 'Organization',
              roles: ['Subcontractor'],
              taxNumber: null,
              taxOffice: null,
              email: null,
              phone: null,
              address: null,
              isArchived: false,
              createdAtUtc: '2026-07-30T09:00:00Z',
              updatedAtUtc: '2026-07-30T09:00:00Z',
            },
            dualRole,
          ],
          page: 1,
          pageSize: 200,
          totalCount: 2,
          totalPages: 1,
        };
      }

      return {
        items: [
          {
            id: draft.supplierPartyId,
            displayName: 'Anadolu Yapı',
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
          },
          dualRole,
        ],
        page: 1,
        pageSize: 200,
        totalCount: 2,
        totalPages: 1,
      };
    });

    listMock.mockResolvedValue(page([]));

    renderWithProviders(<ExpensesListPage />);

    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: /^Filtreler/ }));
    expect(await screen.findByRole('option', { name: /Karadeniz Taşeron/ })).toBeInTheDocument();
    const filter = screen.getByLabelText('Tedarikçi');
    expect(within(filter).getByRole('option', { name: /Anadolu Yapı/ })).toBeInTheDocument();
    expect(within(filter).getAllByRole('option', { name: /Çift Rollü Firma/ })).toHaveLength(1);
  });

  it('keeps the reverse confirmation open and shows the conflict inside the dialog', async () => {
    const user = userEvent.setup();

    listMock.mockResolvedValue(page([posted]));
    reverseMock.mockRejectedValue(
      new ApiError(
        409,
        'This expense has posted supplier payments. Reverse those payments before reversing the expense.',
      ),
    );

    renderWithProviders(<ExpensesListPage />);

    await screen.findByRole('link', { name: 'EXP-POSTED-1' });
    await openRowMenu(user, 'EXP-POSTED-1');
    await user.click(screen.getByRole('menuitem', { name: 'Ters Çevir' }));

    const dialog = screen.getByRole('alertdialog');
    await user.click(within(dialog).getByRole('button', { name: 'Ters Çevir' }));

    expect(
      await within(dialog).findByText(
        'Bu gider için kesinleşmiş ödeme bulunduğundan gider ters çevrilemez. Önce ilgili ödemeleri ters çevirin.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Ters Çevir' })).toBeEnabled();
    expect(within(dialog).getByRole('button', { name: 'İptal' })).toBeEnabled();
  });

  it('offers reverse for posted expenses and only inspect for reversed', async () => {
    const user = userEvent.setup();

    listMock.mockResolvedValue(page([posted, reversed]));

    renderWithProviders(<ExpensesListPage />);

    await screen.findByRole('link', { name: 'EXP-POSTED-1' });
    await openRowMenu(user, 'EXP-POSTED-1');
    expect(screen.getByRole('menuitem', { name: 'İncele' })).toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Ters Çevir' })).toBeInTheDocument();
    await user.keyboard('{Escape}');

    await openRowMenu(user, 'EXP-REV-1');
    expect(screen.getByRole('menuitem', { name: 'İncele' })).toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Kesinleştir' })).not.toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Ters Çevir' })).not.toBeInTheDocument();
  });
});
