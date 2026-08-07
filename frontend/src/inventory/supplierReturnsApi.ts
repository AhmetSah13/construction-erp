import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { FINANCIAL_STATUS_LABELS_TR } from '../ui/statusLabels';

export const SUPPLIER_RETURN_STATUSES = ['Draft', 'Posted', 'Reversed'] as const;
export type SupplierReturnStatus = (typeof SUPPLIER_RETURN_STATUSES)[number];

export interface SupplierReturnLine {
  readonly id: string;
  readonly goodsReceiptLineId: string;
  readonly productId: string;
  readonly productCode: string;
  readonly productName: string;
  readonly unitOfMeasureId: string;
  readonly unitOfMeasureCode: string;
  readonly quantityScale: number;
  readonly receivedQuantity: number;
  readonly alreadyReturnedQuantity: number;
  readonly remainingReturnableQuantity: number;
  readonly quantity: number;
  readonly unitPrice: number;
  /**
   * Indicative total while Draft; once Posted this is the server-allocated credited
   * amount (ADR-011 INV-05C residual allocation), never a client recomputation.
   */
  readonly lineTotal: number;
}

export interface SupplierReturn {
  readonly id: string;
  readonly returnNumber: string;
  readonly goodsReceiptId: string;
  readonly goodsReceiptNumber: string;
  readonly supplierPartyId: string;
  readonly supplierDisplayName: string;
  readonly warehouseId: string;
  readonly warehouseCode: string;
  readonly warehouseName: string;
  readonly returnDate: string;
  readonly currency: string;
  readonly externalReference: string | null;
  readonly note: string | null;
  readonly status: SupplierReturnStatus;
  readonly totalAmount: number;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
  readonly lines: readonly SupplierReturnLine[];
}

export interface SupplierReturnLineWriteRequest {
  readonly goodsReceiptLineId: string;
  readonly quantity: number;
}

export interface SupplierReturnWriteRequest {
  readonly goodsReceiptId: string;
  readonly returnDate: string;
  readonly externalReference?: string | null;
  readonly note?: string | null;
  readonly lines: readonly SupplierReturnLineWriteRequest[];
}

export interface SupplierReturnListParams {
  readonly status?: SupplierReturnStatus | '';
  readonly goodsReceiptId?: string;
  readonly supplierPartyId?: string;
  readonly warehouseId?: string;
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listSupplierReturns(
  params: SupplierReturnListParams,
): Promise<PagedResult<SupplierReturn>> {
  return apiGet<PagedResult<SupplierReturn>>(
    `/api/inventory/supplier-returns${toQueryString({ ...params })}`,
  );
}

export function getSupplierReturn(id: string): Promise<SupplierReturn> {
  return apiGet<SupplierReturn>(`/api/inventory/supplier-returns/${id}`);
}

export function createSupplierReturn(
  request: SupplierReturnWriteRequest,
): Promise<SupplierReturn> {
  return apiPost<SupplierReturn>('/api/inventory/supplier-returns', request);
}

export function updateSupplierReturn(
  id: string,
  request: SupplierReturnWriteRequest,
): Promise<SupplierReturn> {
  return apiPut<SupplierReturn>(`/api/inventory/supplier-returns/${id}`, request);
}

export function postSupplierReturn(id: string): Promise<SupplierReturn> {
  return apiPost<SupplierReturn>(`/api/inventory/supplier-returns/${id}/post`);
}

export function reverseSupplierReturn(id: string): Promise<SupplierReturn> {
  return apiPost<SupplierReturn>(`/api/inventory/supplier-returns/${id}/reverse`);
}

/** Shares the Draft -> Posted -> Reversed lifecycle labels with the rest of the product. */
export const SUPPLIER_RETURN_STATUS_LABELS: Record<SupplierReturnStatus, string> =
  FINANCIAL_STATUS_LABELS_TR;
