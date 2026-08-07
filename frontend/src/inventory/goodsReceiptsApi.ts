import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { FINANCIAL_STATUS_LABELS_TR } from '../ui/statusLabels';

export const GOODS_RECEIPT_STATUSES = ['Draft', 'Posted', 'Reversed'] as const;
export type GoodsReceiptStatus = (typeof GOODS_RECEIPT_STATUSES)[number];

export interface GoodsReceiptLine {
  readonly id: string;
  readonly productId: string;
  readonly productCode: string;
  readonly productName: string;
  readonly unitOfMeasureId: string;
  readonly unitOfMeasureCode: string;
  readonly quantityScale: number;
  readonly quantity: number;
  readonly unitPrice: number;
  readonly lineTotal: number;
  readonly alreadyReturnedQuantity: number;
  readonly remainingReturnableQuantity: number;
}

export interface GoodsReceipt {
  readonly id: string;
  readonly receiptNumber: string;
  readonly supplierPartyId: string;
  readonly supplierDisplayName: string;
  readonly warehouseId: string;
  readonly warehouseCode: string;
  readonly warehouseName: string;
  readonly receiptDate: string;
  readonly currency: string;
  readonly externalInvoiceNumber: string | null;
  readonly externalDispatchNumber: string | null;
  readonly externalOrderReference: string | null;
  readonly note: string | null;
  readonly status: GoodsReceiptStatus;
  readonly totalAmount: number;
  readonly expenseId: string | null;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
  readonly lines: readonly GoodsReceiptLine[];
}

export interface GoodsReceiptLineWriteRequest {
  readonly productId: string;
  readonly quantity: number;
  readonly unitPrice: number;
}

export interface GoodsReceiptWriteRequest {
  readonly supplierPartyId: string;
  readonly warehouseId: string;
  readonly receiptDate: string;
  readonly currency: string;
  readonly externalInvoiceNumber?: string | null;
  readonly externalDispatchNumber?: string | null;
  readonly externalOrderReference?: string | null;
  readonly note?: string | null;
  readonly lines: readonly GoodsReceiptLineWriteRequest[];
}

export interface GoodsReceiptListParams {
  readonly status?: GoodsReceiptStatus | '';
  readonly supplierPartyId?: string;
  readonly warehouseId?: string;
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listGoodsReceipts(
  params: GoodsReceiptListParams,
): Promise<PagedResult<GoodsReceipt>> {
  return apiGet<PagedResult<GoodsReceipt>>(
    `/api/inventory/goods-receipts${toQueryString({ ...params })}`,
  );
}

export function getGoodsReceipt(id: string): Promise<GoodsReceipt> {
  return apiGet<GoodsReceipt>(`/api/inventory/goods-receipts/${id}`);
}

export function createGoodsReceipt(request: GoodsReceiptWriteRequest): Promise<GoodsReceipt> {
  return apiPost<GoodsReceipt>('/api/inventory/goods-receipts', request);
}

export function updateGoodsReceipt(
  id: string,
  request: GoodsReceiptWriteRequest,
): Promise<GoodsReceipt> {
  return apiPut<GoodsReceipt>(`/api/inventory/goods-receipts/${id}`, request);
}

export function postGoodsReceipt(id: string): Promise<GoodsReceipt> {
  return apiPost<GoodsReceipt>(`/api/inventory/goods-receipts/${id}/post`);
}

export function reverseGoodsReceipt(id: string): Promise<GoodsReceipt> {
  return apiPost<GoodsReceipt>(`/api/inventory/goods-receipts/${id}/reverse`);
}

/** Shares the Draft -> Posted -> Reversed lifecycle labels with the rest of the product. */
export const GOODS_RECEIPT_STATUS_LABELS: Record<GoodsReceiptStatus, string> =
  FINANCIAL_STATUS_LABELS_TR;
