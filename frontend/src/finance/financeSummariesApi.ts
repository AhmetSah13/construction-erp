import { apiGet, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';

export const FINANCIAL_MOVEMENT_KINDS = [
  'SupplierExpenseLiability',
  'SupplierExpenseLiabilityReversal',
  'SupplierPaymentSettlement',
  'SupplierPaymentSettlementReversal',
  'CustomerReceivable',
  'CustomerReceivableReversal',
  'CustomerCollectionSettlement',
  'CustomerCollectionSettlementReversal',
] as const;

export type FinancialMovementKind = (typeof FINANCIAL_MOVEMENT_KINDS)[number];

export const FINANCIAL_MOVEMENT_KIND_LABELS: Record<FinancialMovementKind, string> = {
  SupplierExpenseLiability: 'Gider',
  SupplierExpenseLiabilityReversal: 'Gider ters kayıt',
  SupplierPaymentSettlement: 'Tedarikçi Ödemesi',
  SupplierPaymentSettlementReversal: 'Tedarikçi Ödemesi Ters Kaydı',
  CustomerReceivable: 'Müşteri Alacağı',
  CustomerReceivableReversal: 'Müşteri Alacağı Ters Kaydı',
  CustomerCollectionSettlement: 'Müşteri Tahsilatı',
  CustomerCollectionSettlementReversal: 'Müşteri Tahsilatı Ters Kaydı',
};

export interface PartyStatementRow {
  readonly movementId: string;
  readonly date: string;
  readonly movementType: FinancialMovementKind;
  readonly referenceNumber: string;
  readonly description: string;
  readonly projectId: string | null;
  readonly projectCode: string | null;
  readonly projectName: string | null;
  readonly debit: number;
  readonly credit: number;
  readonly runningBalance: number;
}

export interface PartyStatement {
  readonly partyId: string;
  readonly partyDisplayName: string;
  readonly currency: string;
  readonly fromDate: string | null;
  readonly toDate: string | null;
  readonly projectId: string | null;
  readonly openingBalance: number;
  readonly totalDebit: number;
  readonly totalCredit: number;
  readonly closingBalance: number;
  readonly rows: PagedResult<PartyStatementRow>;
}

export interface PartyStatementParams {
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly projectId?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export interface ProjectCostMonthlyBreakdown {
  readonly year: number;
  readonly month: number;
  readonly postedExpenseAmount: number;
  readonly reversedExpenseAmount: number;
  readonly netProjectCost: number;
  readonly supplierPaymentAmount: number;
}

export interface ProjectCostSummary {
  readonly projectId: string;
  readonly projectCode: string;
  readonly projectName: string;
  readonly currency: string;
  readonly fromDate: string | null;
  readonly toDate: string | null;
  readonly postedExpenseAmount: number;
  readonly reversedExpenseAmount: number;
  readonly netProjectCost: number;
  readonly supplierPaymentAmount: number;
  readonly postedExpenseCount: number;
  readonly monthlyBreakdown: readonly ProjectCostMonthlyBreakdown[];
}

export interface ProjectCostSummaryParams {
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly includeMonthlyBreakdown?: boolean;
}

export interface FinancialAccountSummary {
  readonly financialAccountId: string;
  readonly code: string;
  readonly name: string;
  readonly currency: string;
  readonly totalInflow: number;
  readonly totalReversedInflow: number;
  readonly totalOutflow: number;
  readonly totalReversedOutflow: number;
  readonly netMovementAmount: number;
}

export interface FinancialAccountMovementRow {
  readonly movementId: string;
  readonly date: string;
  readonly movementType: FinancialMovementKind;
  readonly referenceNumber: string;
  readonly description: string;
  readonly partyId: string | null;
  readonly partyDisplayName: string | null;
  readonly expenseId: string | null;
  readonly expenseNumber: string | null;
  /**
   * Authoritative related-record ids. When one is absent the UI renders plain text
   * rather than inferring a destination from the reference-number prefix.
   */
  readonly supplierPaymentId?: string | null;
  readonly customerReceivableId?: string | null;
  readonly customerCollectionId?: string | null;
  readonly signedAmount: number;
  readonly inflow: number;
  readonly reversedInflow: number;
  readonly outflow: number;
  readonly reversedOutflow: number;
}

export interface FinancialAccountMovementList {
  readonly financialAccountId: string;
  readonly currency: string;
  readonly fromDate: string | null;
  readonly toDate: string | null;
  readonly rows: PagedResult<FinancialAccountMovementRow>;
}

export interface FinancialAccountMovementParams {
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function getPartyStatement(
  partyId: string,
  params: PartyStatementParams = {},
): Promise<PartyStatement> {
  return apiGet<PartyStatement>(`/api/parties/${partyId}/statement${toQueryString({ ...params })}`);
}

export function getProjectCostSummary(
  projectId: string,
  params: ProjectCostSummaryParams = {},
): Promise<ProjectCostSummary> {
  return apiGet<ProjectCostSummary>(
    `/api/projects/${projectId}/cost-summary${toQueryString({ ...params })}`,
  );
}

export function getFinancialAccountSummary(accountId: string): Promise<FinancialAccountSummary> {
  return apiGet<FinancialAccountSummary>(`/api/financial-accounts/${accountId}/summary`);
}

export function listFinancialAccountMovements(
  accountId: string,
  params: FinancialAccountMovementParams = {},
): Promise<FinancialAccountMovementList> {
  return apiGet<FinancialAccountMovementList>(
    `/api/financial-accounts/${accountId}/movements${toQueryString({ ...params })}`,
  );
}

/* ---------------------------------------------------------------------------
   Customer receivable statement and project receivable summary.

   These are the receivable-side counterparts of the supplier statement and the
   project cost summary. They are kept separate on purpose: a Cari that is both a
   supplier and a customer holds two positions, and merging them would produce a
   single number that means neither.
   --------------------------------------------------------------------------- */

export interface ReceivableStatementRow {
  readonly movementId: string;
  readonly date: string;
  readonly movementType: FinancialMovementKind;
  readonly referenceNumber: string;
  readonly description: string;
  readonly projectId: string | null;
  readonly projectCode: string | null;
  readonly projectName: string | null;
  readonly increase: number;
  readonly decrease: number;
  readonly runningBalance: number;
  readonly customerReceivableId: string | null;
  readonly customerCollectionId: string | null;
  readonly financialAccountId: string | null;
}

export interface ReceivableStatement {
  readonly partyId: string;
  readonly partyDisplayName: string;
  readonly currency: string;
  readonly fromDate: string | null;
  readonly toDate: string | null;
  readonly projectId: string | null;
  readonly openingBalance: number;
  readonly totalReceivableIncrease: number;
  readonly totalCollections: number;
  readonly closingBalance: number;
  readonly rows: PagedResult<ReceivableStatementRow>;
}

export interface ReceivableStatementParams {
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly projectId?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export interface ProjectRevenueSummary {
  readonly projectId: string;
  readonly projectCode: string;
  readonly projectName: string;
  readonly currency: string;
  readonly postedReceivableAmount: number;
  readonly reversedReceivableAmount: number;
  readonly netReceivableAmount: number;
  readonly collectedAmount: number;
  readonly outstandingAmount: number;
  readonly receivableCount: number;
}

export function getReceivableStatement(
  partyId: string,
  params: ReceivableStatementParams = {},
): Promise<ReceivableStatement> {
  return apiGet<ReceivableStatement>(
    `/api/parties/${partyId}/receivable-statement${toQueryString({ ...params })}`,
  );
}

export function getProjectRevenueSummary(projectId: string): Promise<ProjectRevenueSummary> {
  return apiGet<ProjectRevenueSummary>(`/api/projects/${projectId}/revenue-summary`);
}
