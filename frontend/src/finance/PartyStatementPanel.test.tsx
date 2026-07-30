import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { listProjects } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import PartyStatementPanel from './PartyStatementPanel';
import { getPartyStatement, type PartyStatement } from './financeSummariesApi';

vi.mock('./financeSummariesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financeSummariesApi')>()),
  getPartyStatement: vi.fn(),
}));

vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  listProjects: vi.fn(),
}));

const getStatementMock = vi.mocked(getPartyStatement);
const listProjectsMock = vi.mocked(listProjects);

const partyId = '0198f2d0-0000-7000-8000-000000000601';

const statement: PartyStatement = {
  partyId,
  partyDisplayName: 'Anadolu Yapı',
  currency: 'TRY',
  fromDate: null,
  toDate: null,
  projectId: null,
  openingBalance: 0,
  totalDebit: 100_000,
  totalCredit: 40_000,
  closingBalance: 60_000,
  rows: {
    items: [
      {
        movementId: '0198f2d0-0000-7000-8000-000000000602',
        date: '2026-07-30',
        movementType: 'SupplierExpenseLiability',
        referenceNumber: 'EXP-1',
        description: 'Cement',
        projectId: null,
        projectCode: null,
        projectName: null,
        debit: 100_000,
        credit: 0,
        runningBalance: 100_000,
      },
      {
        movementId: '0198f2d0-0000-7000-8000-000000000603',
        date: '2026-07-30',
        movementType: 'SupplierPaymentSettlement',
        referenceNumber: 'PAY-1',
        description: 'Partial',
        projectId: null,
        projectCode: null,
        projectName: null,
        debit: 0,
        credit: 40_000,
        runningBalance: 60_000,
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 2,
    totalPages: 1,
  },
};

describe('PartyStatementPanel', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listProjectsMock.mockResolvedValue({
      items: [
        {
          id: '0198f2d0-0000-7000-8000-000000000701',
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

  it('shows derived totals, wording and statement rows', async () => {
    getStatementMock.mockResolvedValue(statement);

    renderWithProviders(<PartyStatementPanel partyId={partyId} />);

    expect(await screen.findByRole('heading', { name: 'Cari Ekstresi' })).toBeInTheDocument();
    expect(
      screen.getByText('Pozitif bakiye, işletmenin bu cariye olan borcunu gösterir.'),
    ).toBeInTheDocument();
    expect(await screen.findByText('Açılış Bakiyesi')).toBeInTheDocument();
    expect(screen.getAllByText('Borç').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Alacak').length).toBeGreaterThan(0);
    expect(screen.getByText('Kapanış Bakiyesi')).toBeInTheDocument();
    expect(await screen.findAllByText('₺60.000,00')).not.toHaveLength(0);
    expect(screen.getByText('EXP-1')).toBeInTheDocument();
    expect(screen.getByText('PAY-1')).toBeInTheDocument();
  });

  it('refetches when the date and project filters change', async () => {
    const user = userEvent.setup();

    getStatementMock.mockResolvedValue(statement);

    renderWithProviders(<PartyStatementPanel partyId={partyId} />);

    await screen.findByText('EXP-1');
    await user.type(screen.getByLabelText('Ekstre başlangıç tarihi'), '2026-07-01');
    await user.selectOptions(
      screen.getByLabelText('Ekstre projesi'),
      '0198f2d0-0000-7000-8000-000000000701',
    );

    await waitFor(() => {
      expect(getStatementMock).toHaveBeenCalledWith(
        partyId,
        expect.objectContaining({
          fromDate: '2026-07-01',
          projectId: '0198f2d0-0000-7000-8000-000000000701',
          page: 1,
        }),
      );
    });
  });
});
