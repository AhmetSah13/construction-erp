import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { FINANCIAL_STATUS_LABELS_TR } from '../ui/statusLabels';

export const PAYMENT_STATUSES = ['Draft', 'Posted', 'Reversed'] as const;
export type PaymentStatus = (typeof PAYMENT_STATUSES)[number];

/**
 * The label shown for a status; the wire value stays the enum name. The Turkish
 * wording lives in the design system, so the same lifecycle reads identically
 * on an expense, on a payment and inside a `StatusBadge`.
 */
export const PAYMENT_STATUS_LABELS: Record<PaymentStatus, string> = FINANCIAL_STATUS_LABELS_TR;

export interface SupplierPayment {
  readonly id: string;
  readonly paymentNumber: string;
  readonly expenseId: string;
  readonly expenseNumber: string | null;
  readonly supplierPartyId: string;
  readonly supplierDisplayName: string | null;
  readonly financialAccountId: string;
  readonly financialAccountCode: string | null;
  readonly paymentDate: string;
  readonly description: string | null;
  readonly amount: number;
  readonly currency: string;
  readonly status: PaymentStatus;
  readonly reversalOfPaymentId: string | null;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
}

export interface SupplierPaymentWriteRequest {
  readonly expenseId: string;
  readonly supplierPartyId: string;
  readonly financialAccountId: string;
  readonly paymentDate: string;
  readonly description?: string | null;
  readonly amount: number;
  readonly currency?: string;
}

export interface SupplierPaymentListParams {
  readonly search?: string;
  readonly expenseId?: string;
  readonly supplierPartyId?: string;
  readonly financialAccountId?: string;
  readonly status?: PaymentStatus | '';
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listSupplierPayments(
  params: SupplierPaymentListParams,
): Promise<PagedResult<SupplierPayment>> {
  return apiGet<PagedResult<SupplierPayment>>(`/api/payments${toQueryString({ ...params })}`);
}

export function getSupplierPayment(id: string): Promise<SupplierPayment> {
  return apiGet<SupplierPayment>(`/api/payments/${id}`);
}

export function createSupplierPayment(
  request: SupplierPaymentWriteRequest,
): Promise<SupplierPayment> {
  return apiPost<SupplierPayment>('/api/payments', request);
}

export function updateSupplierPayment(
  id: string,
  request: SupplierPaymentWriteRequest,
): Promise<SupplierPayment> {
  return apiPut<SupplierPayment>(`/api/payments/${id}`, request);
}

export function postSupplierPayment(id: string): Promise<SupplierPayment> {
  return apiPost<SupplierPayment>(`/api/payments/${id}/post`);
}

export function reverseSupplierPayment(id: string): Promise<SupplierPayment> {
  return apiPost<SupplierPayment>(`/api/payments/${id}/reverse`);
}
