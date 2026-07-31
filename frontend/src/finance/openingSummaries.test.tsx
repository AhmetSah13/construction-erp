import { screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { renderWithProviders } from '../test/renderWithProviders';
import FinancialAccountActivityPanel from './FinancialAccountActivityPanel';
import {
  getFinancialAccountSummary,
  getPartyStatement,
  getProjectCostSummary,
  getProjectRevenueSummary,
  getReceivableStatement,
  listFinancialAccountMovements,
  type FinancialAccountMovementRow,
  type PartyStatement,
  type ProjectCostSummary,
  type ProjectRevenueSummary,
  type ReceivableStatement,
} from './financeSummariesApi';
import { movementReferenceHref } from './movementReference';
import PartyStatementPanel from './PartyStatementPanel';
import ProjectCostPanel from './ProjectCostPanel';
import ProjectReceivablePanel from './ProjectReceivablePanel';
import ReceivableStatementPanel from './ReceivableStatementPanel';

vi.mock('./financeSummariesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financeSummariesApi')>()),
  getFinancialAccountSummary: vi.fn(),
  listFinancialAccountMovements: vi.fn(),
  getPartyStatement: vi.fn(),
  getReceivableStatement: vi.fn(),
  getProjectCostSummary: vi.fn(),
  getProjectRevenueSummary: vi.fn(),
}));
vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  listProjects: vi.fn().mockResolvedValue({
    items: [],
    page: 1,
    pageSize: 200,
    totalCount: 0,
    totalPages: 1,
  }),
}));

const rowsPage = <T,>(items: readonly T[]) => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount: items.length,
  totalPages: 1,
});

describe('financial account summary with an opening balance', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(getFinancialAccountSummary).mockResolvedValue({
      financialAccountId: 'account-1',
      code: 'BANK-1',
      name: 'Ziraat',
      currency: 'TRY',
      totalInflow: 0,
      totalReversedInflow: 0,
      totalOutflow: 10_000,
      totalReversedOutflow: 0,
      netMovementAmount: -10_000,
      openingBalanceAmount: 50_000,
      derivedSystemBalance: 40_000,
    });
    vi.mocked(listFinancialAccountMovements).mockResolvedValue({
      financialAccountId: 'account-1',
      currency: 'TRY',
      fromDate: null,
      toDate: null,
      rows: rowsPage<FinancialAccountMovementRow>([
        {
          movementId: 'movement-1',
          date: '2026-01-01',
          movementType: 'FinancialAccountOpeningBalance',
          referenceNumber: 'OPN-ACC-1',
          description: 'Banka açılış',
          partyId: null,
          partyDisplayName: null,
          expenseId: null,
          expenseNumber: null,
          financialOpeningEntryId: 'opening-1',
          signedAmount: 50_000,
          inflow: 0,
          reversedInflow: 0,
          outflow: 0,
          reversedOutflow: 0,
        },
      ]),
    });
  });

  it('shows every derived figure with the agreed Turkish names', async () => {
    renderWithProviders(<FinancialAccountActivityPanel accountId="account-1" />);

    for (const label of [
      'Açılış Bakiyesi',
      'Toplam Giriş',
      'Ters Çevrilen Giriş',
      'Toplam Çıkış',
      'Ters Çevrilen Çıkış',
      'Net Operasyonel Hareket',
      'Sistem Bakiyesi',
    ]) {
      expect(await screen.findByText(label)).toBeInTheDocument();
    }

    // NetMovementAmount is never presented as the balance.
    expect(screen.queryByText('Net Hareket Tutarı')).not.toBeInTheDocument();
    expect(screen.getByText((text) => text.includes('40.000,00'))).toBeInTheDocument();
  });

  it('states that the derived balance is not bank-confirmed', async () => {
    renderWithProviders(<FinancialAccountActivityPanel accountId="account-1" />);

    expect(
      await screen.findByText(
        'Sistem Bakiyesi, bu uygulamaya girilen açılış ve finans hareketlerinden hesaplanır. Banka tarafından doğrulanmış veya mutabakat yapılmış bakiye değildir.',
      ),
    ).toBeInTheDocument();
    expect(
      screen.getByText(
        'Net Operasyonel Hareket, açılış bakiyesini içermez; yalnızca tahsilat, ödeme ve ters kayıt hareketlerinin net toplamıdır.',
      ),
    ).toBeInTheDocument();
  });

  it('labels the opening movement and links it to the opening entry', async () => {
    renderWithProviders(<FinancialAccountActivityPanel accountId="account-1" />);

    expect(await screen.findByText('Kasa / Banka Açılış Tutarı')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'OPN-ACC-1' })).toHaveAttribute(
      'href',
      '/opening-entries/opening-1',
    );
    // An opening is neither an inflow nor an outflow: the amount cell says so.
    expect(
      screen.getByText((text) => text.startsWith('Açılış ') && text.includes('50.000,00')),
    ).toBeInTheDocument();
  });
});

describe('movementReferenceHref for opening movements', () => {
  const base: FinancialAccountMovementRow = {
    movementId: 'movement-1',
    date: '2026-01-01',
    movementType: 'FinancialAccountOpeningBalance',
    referenceNumber: 'OPN-ACC-1',
    description: 'Banka açılış',
    partyId: null,
    partyDisplayName: null,
    expenseId: null,
    expenseNumber: null,
    signedAmount: 50_000,
    inflow: 0,
    reversedInflow: 0,
    outflow: 0,
    reversedOutflow: 0,
  };

  it('uses the authoritative opening id, never the reference prefix', () => {
    expect(movementReferenceHref({ ...base, financialOpeningEntryId: 'opening-9' })).toBe(
      '/opening-entries/opening-9',
    );
    expect(
      movementReferenceHref({
        ...base,
        movementType: 'SupplierOpeningPayableReversal',
        financialOpeningEntryId: 'opening-9',
      }),
    ).toBe('/opening-entries/opening-9');
  });

  it('renders plain text when the id the route needs is missing', () => {
    expect(movementReferenceHref(base)).toBeNull();
  });

  it('still routes an opening-target payment to the payment, not the opening', () => {
    expect(
      movementReferenceHref({
        ...base,
        movementType: 'SupplierPaymentSettlement',
        referenceNumber: 'PAY-1',
        supplierPaymentId: 'payment-1',
        financialOpeningEntryId: 'opening-9',
      }),
    ).toBe('/payments/payment-1');
  });
});

describe('statements showing opening rows', () => {
  beforeEach(() => vi.resetAllMocks());

  it('labels a supplier opening and its payment on the supplier statement', async () => {
    const statement: PartyStatement = {
      partyId: 'party-1',
      partyDisplayName: 'Anadolu Yapı',
      currency: 'TRY',
      fromDate: null,
      toDate: null,
      projectId: null,
      openingBalance: 0,
      totalDebit: 100_000,
      totalCredit: 40_000,
      closingBalance: 60_000,
      rows: rowsPage([
        {
          movementId: 'movement-1',
          date: '2026-01-01',
          movementType: 'SupplierOpeningPayable' as const,
          referenceNumber: 'OPN-SUP-1',
          description: 'Devreden borç',
          projectId: null,
          projectCode: null,
          projectName: null,
          debit: 100_000,
          credit: 0,
          runningBalance: 100_000,
          movementLabel: 'Opening balance',
          financialOpeningEntryId: 'opening-1',
        },
        {
          movementId: 'movement-2',
          date: '2026-07-31',
          movementType: 'SupplierPaymentSettlement' as const,
          referenceNumber: 'PAY-1',
          description: 'Açılış ödemesi',
          projectId: null,
          projectCode: null,
          projectName: null,
          debit: 0,
          credit: 40_000,
          runningBalance: 60_000,
          financialOpeningEntryId: null,
        },
      ]),
    };
    vi.mocked(getPartyStatement).mockResolvedValue(statement);

    renderWithProviders(<PartyStatementPanel partyId="party-1" />);

    expect(await screen.findByText('Tedarikçi Açılış Borcu')).toBeInTheDocument();
    expect(screen.getByText('Tedarikçi Ödemesi')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'OPN-SUP-1' })).toHaveAttribute(
      'href',
      '/opening-entries/opening-1',
    );
    // The payment row has no opening id and stays plain text.
    expect(screen.queryByRole('link', { name: 'PAY-1' })).not.toBeInTheDocument();
    expect(screen.getAllByText((text) => text.includes('60.000,00')).length).toBeGreaterThan(0);
  });

  it('labels a customer opening and its collection on the customer statement', async () => {
    const statement: ReceivableStatement = {
      partyId: 'party-2',
      partyDisplayName: 'Boğaziçi İnşaat',
      currency: 'TRY',
      fromDate: null,
      toDate: null,
      projectId: null,
      openingBalance: 0,
      totalReceivableIncrease: 100_000,
      totalCollections: 40_000,
      closingBalance: 60_000,
      rows: rowsPage([
        {
          movementId: 'movement-1',
          date: '2026-01-01',
          movementType: 'CustomerOpeningReceivable' as const,
          referenceNumber: 'OPN-CUS-1',
          description: 'Devreden alacak',
          projectId: null,
          projectCode: null,
          projectName: null,
          increase: 100_000,
          decrease: 0,
          runningBalance: 100_000,
          customerReceivableId: null,
          customerCollectionId: null,
          financialAccountId: null,
          financialOpeningEntryId: 'opening-2',
        },
        {
          movementId: 'movement-2',
          date: '2026-07-31',
          movementType: 'CustomerCollectionSettlement' as const,
          referenceNumber: 'COL-1',
          description: 'Açılış tahsilatı',
          projectId: null,
          projectCode: null,
          projectName: null,
          increase: 0,
          decrease: 40_000,
          runningBalance: 60_000,
          customerReceivableId: null,
          customerCollectionId: 'collection-1',
          financialAccountId: 'account-1',
          financialOpeningEntryId: 'opening-2',
        },
      ]),
    };
    vi.mocked(getReceivableStatement).mockResolvedValue(statement);

    renderWithProviders(<ReceivableStatementPanel partyId="party-2" />);

    expect(await screen.findByText('Müşteri Açılış Alacağı')).toBeInTheDocument();
    expect(screen.getByText('Müşteri Tahsilatı')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'OPN-CUS-1' })).toHaveAttribute(
      'href',
      '/opening-entries/opening-2',
    );
    // The collection row prefers its own authoritative id.
    expect(screen.getByRole('link', { name: 'COL-1' })).toHaveAttribute(
      'href',
      '/customer-collections/collection-1',
    );
  });
});

describe('project position panels', () => {
  beforeEach(() => vi.resetAllMocks());

  it('keeps the opening supplier position out of Net Proje Maliyeti', async () => {
    const summary: ProjectCostSummary = {
      projectId: 'project-1',
      projectCode: 'SITE-1',
      projectName: 'Kadıköy',
      currency: 'TRY',
      fromDate: null,
      toDate: null,
      postedExpenseAmount: 30_000,
      reversedExpenseAmount: 0,
      netProjectCost: 30_000,
      supplierPaymentAmount: 10_000,
      postedExpenseCount: 1,
      monthlyBreakdown: [],
      openingSupplierPayableAmount: 100_000,
      openingSupplierPayableSettledAmount: 40_000,
      outstandingSupplierPosition: 80_000,
    };
    vi.mocked(getProjectCostSummary).mockResolvedValue(summary);

    renderWithProviders(<ProjectCostPanel projectId="project-1" />);

    expect(await screen.findByText('Açılış Tedarikçi Borcu')).toBeInTheDocument();
    expect(screen.getByText('Açılış Borcundan Kapatılan')).toBeInTheDocument();
    expect(screen.getByText('Toplam Açık Tedarikçi Pozisyonu')).toBeInTheDocument();
    expect(
      screen.getByText(
        'Açılış borcu yeni bir proje gideri değildir; Net Proje Maliyetine eklenmez ve ayrı gösterilir.',
      ),
    ).toBeInTheDocument();

    // The established metric is untouched by the opening position.
    const netCost = screen.getByText('Net proje maliyeti').parentElement;
    expect(netCost?.textContent).toContain('30.000,00');
    expect(screen.getByText((text) => text.includes('80.000,00'))).toBeInTheDocument();
  });

  it('keeps the opening customer position out of Net Müşteri Alacağı', async () => {
    const summary: ProjectRevenueSummary = {
      projectId: 'project-1',
      projectCode: 'SITE-1',
      projectName: 'Kadıköy',
      currency: 'TRY',
      postedReceivableAmount: 20_000,
      reversedReceivableAmount: 0,
      netReceivableAmount: 20_000,
      collectedAmount: 5_000,
      outstandingAmount: 15_000,
      receivableCount: 1,
      openingCustomerReceivableAmount: 100_000,
      openingCustomerReceivableCollectedAmount: 40_000,
      outstandingCustomerPosition: 75_000,
    };
    vi.mocked(getProjectRevenueSummary).mockResolvedValue(summary);

    renderWithProviders(<ProjectReceivablePanel projectId="project-1" />);

    expect(await screen.findByText('Açılış Müşteri Alacağı')).toBeInTheDocument();
    expect(screen.getByText('Açılış Alacağından Tahsil Edilen')).toBeInTheDocument();
    expect(screen.getByText('Toplam Açık Müşteri Pozisyonu')).toBeInTheDocument();
    expect(
      screen.getByText(
        'Açılış alacağı yeni bir gelir kaydı değildir; Net Müşteri Alacağına eklenmez ve ayrı gösterilir.',
      ),
    ).toBeInTheDocument();

    const netReceivable = screen.getByText('Net Müşteri Alacağı').parentElement;
    expect(netReceivable?.textContent).toContain('20.000,00');
    expect(screen.getByText((text) => text.includes('75.000,00'))).toBeInTheDocument();
  });
});
