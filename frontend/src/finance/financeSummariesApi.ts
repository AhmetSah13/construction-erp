import { apiGet, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';

export const FINANCIAL_MOVEMENT_KINDS = [
  'SupplierExpenseLiability',
  'SupplierExpenseLiabilityReversal',
  'SupplierPaymentSettlement',
  'SupplierPaymentSettlementReversal',
] as const;

export type FinancialMovementKind = (typeof FINANCIAL_MOVEMENT_KINDS)[number];

export const FINANCIAL_MOVEMENT_KIND_LABELS: Record<FinancialMovementKind, string> = {
  SupplierExpenseLiability: 'Gider',
  SupplierExpenseLiabilityReversal: 'Gider ters kayıt',
  SupplierPaymentSettlement: 'Tedarikçi Ödemesi',
  SupplierPaymentSettlementReversal: 'Tedarikçi Ödemesi Ters Kaydı',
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
  readonly expenseId: string;
  readonly expenseNumber: string | null;
  /**
   * Authoritative supplier-payment id for settlement / settlement-reversal rows.
   * Not yet returned by `GET /api/financial-accounts/{id}/movements` — when absent,
   * the UI must not invent a payment destination from the reference number or expenseId.
   */
  readonly paymentId?: string | null;
  readonly signedAmount: number;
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
