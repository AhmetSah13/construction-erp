import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { FINANCIAL_STATUS_LABELS_TR } from '../ui/statusLabels';

export const RECEIVABLE_STATUSES = ['Draft', 'Posted', 'Reversed'] as const;
export type ReceivableStatus = (typeof RECEIVABLE_STATUSES)[number];

/**
 * The label shown for a status; the wire value stays the enum name. Receivables
 * share the Draft -> Posted -> Reversed lifecycle with expenses and payments, so
 * they reuse the design system's wording rather than inventing their own.
 */
export const RECEIVABLE_STATUS_LABELS: Record<ReceivableStatus, string> =
  FINANCIAL_STATUS_LABELS_TR;

/**
 * An operational customer receivable. It is not an invoice and not a legal
 * accounting document — see ADR-009 and the note shown on every receivable screen.
 */
export interface CustomerReceivable {
  readonly id: string;
  readonly receivableNumber: string;
  readonly customerPartyId: string;
  readonly customerDisplayName: string | null;
  readonly projectId: string | null;
  readonly projectCode: string | null;
  readonly projectName: string | null;
  readonly receivableDate: string;
  readonly dueDate: string | null;
  readonly description: string;
  readonly amount: number;
  readonly currency: string;
  readonly status: ReceivableStatus;
  readonly reversalOfReceivableId: string | null;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
}

export interface CustomerReceivableWriteRequest {
  readonly customerPartyId: string;
  readonly projectId?: string | null;
  readonly receivableDate: string;
  readonly dueDate?: string | null;
  readonly description: string;
  readonly amount: number;
  readonly currency?: string;
}

/** Authoritative settlement figures. Never recomputed in React. */
export interface ReceivableSettlementSummary {
  readonly customerReceivableId: string;
  readonly receivableAmount: number;
  readonly postedCollectionAmount: number;
  readonly remainingAmount: number;
  readonly isFullyCollected: boolean;
  readonly currency: string;
}

export interface CustomerReceivableListParams {
  readonly search?: string;
  readonly customerPartyId?: string;
  readonly projectId?: string;
  readonly status?: ReceivableStatus | '';
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly dueFromDate?: string;
  readonly dueToDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listCustomerReceivables(
  params: CustomerReceivableListParams,
): Promise<PagedResult<CustomerReceivable>> {
  return apiGet<PagedResult<CustomerReceivable>>(
    `/api/customer-receivables${toQueryString({ ...params })}`,
  );
}

export function getCustomerReceivable(id: string): Promise<CustomerReceivable> {
  return apiGet<CustomerReceivable>(`/api/customer-receivables/${id}`);
}

export function getReceivableSettlementSummary(id: string): Promise<ReceivableSettlementSummary> {
  return apiGet<ReceivableSettlementSummary>(`/api/customer-receivables/${id}/settlement-summary`);
}

export function createCustomerReceivable(
  request: CustomerReceivableWriteRequest,
): Promise<CustomerReceivable> {
  return apiPost<CustomerReceivable>('/api/customer-receivables', request);
}

export function updateCustomerReceivable(
  id: string,
  request: CustomerReceivableWriteRequest,
): Promise<CustomerReceivable> {
  return apiPut<CustomerReceivable>(`/api/customer-receivables/${id}`, request);
}

export function postCustomerReceivable(id: string): Promise<CustomerReceivable> {
  return apiPost<CustomerReceivable>(`/api/customer-receivables/${id}/post`);
}

export function reverseCustomerReceivable(id: string): Promise<CustomerReceivable> {
  return apiPost<CustomerReceivable>(`/api/customer-receivables/${id}/reverse`);
}

/** A receivable that may still be collected against: posted, and not itself a reversal. */
export function isCollectible(receivable: CustomerReceivable): boolean {
  return receivable.status === 'Posted' && receivable.reversalOfReceivableId === null;
}
