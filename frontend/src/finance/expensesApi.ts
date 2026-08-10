import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { FINANCIAL_STATUS_LABELS_TR } from '../ui/statusLabels';

export const EXPENSE_STATUSES = ['Draft', 'Posted', 'Reversed'] as const;
export type ExpenseStatus = (typeof EXPENSE_STATUSES)[number];

/**
 * The label shown for a status; the wire value stays the enum name. The Turkish
 * wording lives in the design system, so the same lifecycle reads identically
 * on an expense, on a payment and inside a `StatusBadge`.
 */
export const EXPENSE_STATUS_LABELS: Record<ExpenseStatus, string> = FINANCIAL_STATUS_LABELS_TR;

/**
 * Where an expense came from.
 *
 * `Manual` is one somebody typed into Giderler. `PurchaseReceipt` is the debt a
 * posted goods receipt raised, and its `sourceDocumentId` is that receipt — the
 * authoritative link, never inferred from the description text. `GET /api/expenses`
 * deliberately lists only `Manual` ones (see {@link listExpenses}), so a
 * purchase-linked expense is reachable one at a time through {@link getExpense}.
 */
export const EXPENSE_SOURCE_TYPES = [
  'Manual',
  'PurchaseReceipt',
  'PurchaseReceiptReversal',
] as const;

export type ExpenseSourceType = (typeof EXPENSE_SOURCE_TYPES)[number];

export interface Expense {
  readonly id: string;
  readonly expenseNumber: string;
  readonly supplierPartyId: string;
  readonly supplierDisplayName: string | null;
  readonly projectId: string | null;
  readonly projectCode: string | null;
  readonly projectName: string | null;
  readonly expenseDate: string;
  readonly description: string;
  readonly amount: number;
  readonly currency: string;
  readonly status: ExpenseStatus;
  readonly sourceType: ExpenseSourceType;
  /** The goods receipt behind a `PurchaseReceipt` expense; `null` for a manual one. */
  readonly sourceDocumentId: string | null;
  readonly reversalOfExpenseId: string | null;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
}

export interface ExpenseWriteRequest {
  readonly supplierPartyId: string;
  readonly projectId?: string | null;
  readonly expenseDate: string;
  readonly description: string;
  readonly amount: number;
  readonly currency?: string;
}

export interface ExpenseSettlementSummary {
  readonly expenseId: string;
  readonly expenseAmount: number;
  readonly postedPaymentAmount: number;
  /**
   * Net posted, non-reversed supplier-return credit against this expense (ADR-011
   * INV-05C). `expenseAmount - postedPaymentAmount - supplierReturnCreditAmount =
   * remainingAmount` (before the zero clamp).
   */
  readonly supplierReturnCreditAmount: number;
  readonly remainingAmount: number;
  readonly isFullySettled: boolean;
  readonly currency: string;
}

export interface ExpenseListParams {
  readonly search?: string;
  readonly supplierPartyId?: string;
  readonly projectId?: string;
  readonly status?: ExpenseStatus | '';
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

/**
 * Manually entered expenses only. The server scopes this endpoint to
 * `SourceType == Manual`, so a goods receipt's own expense never appears here —
 * which is why anything that has to offer "what can I pay?" also has to offer
 * posted goods receipts (see `SupplierPaymentFormPage`).
 */
export function listExpenses(params: ExpenseListParams): Promise<PagedResult<Expense>> {
  return apiGet<PagedResult<Expense>>(`/api/expenses${toQueryString({ ...params })}`);
}

export function getExpense(id: string): Promise<Expense> {
  return apiGet<Expense>(`/api/expenses/${id}`);
}

export function getExpenseSettlementSummary(id: string): Promise<ExpenseSettlementSummary> {
  return apiGet<ExpenseSettlementSummary>(`/api/expenses/${id}/settlement-summary`);
}

export function createExpense(request: ExpenseWriteRequest): Promise<Expense> {
  return apiPost<Expense>('/api/expenses', request);
}

export function updateExpense(id: string, request: ExpenseWriteRequest): Promise<Expense> {
  return apiPut<Expense>(`/api/expenses/${id}`, request);
}

export function postExpense(id: string): Promise<Expense> {
  return apiPost<Expense>(`/api/expenses/${id}/post`);
}

export function reverseExpense(id: string): Promise<Expense> {
  return apiPost<Expense>(`/api/expenses/${id}/reverse`);
}
