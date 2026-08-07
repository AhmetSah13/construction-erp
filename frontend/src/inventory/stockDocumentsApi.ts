import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';

export type StockDocumentType = 'OpeningStock' | 'Adjustment';
export type StockDocumentStatus = 'Draft' | 'Posted' | 'Reversed';
export type StockAdjustmentReasonCode =
  | 'OpeningBalance'
  | 'Damage'
  | 'Loss'
  | 'FoundStock'
  | 'Correction'
  | 'PhysicalCountCorrection'
  | 'Other';
export type StockMovementDirection = 'In' | 'Out';

export interface StockDocumentLine {
  readonly id: string;
  readonly productId: string;
  readonly productCode: string;
  readonly productName: string;
  readonly unitOfMeasureId: string;
  readonly unitOfMeasureCode: string;
  readonly quantityScale: number;
  readonly warehouseId: string;
  readonly warehouseCode: string;
  readonly warehouseName: string;
  readonly quantity: number;
  readonly direction: StockMovementDirection;
  /**
   * What one base unit of this inbound line costs. Null on lines written before stock valuation
   * existed; those are never backfilled.
   */
  readonly unitCost: number | null;
}

export interface StockDocument {
  readonly id: string;
  readonly documentNumber: string;
  readonly type: StockDocumentType;
  readonly documentDate: string;
  readonly reasonCode: StockAdjustmentReasonCode;
  readonly note: string;
  readonly status: StockDocumentStatus;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
  readonly lines: readonly StockDocumentLine[];
}

export interface StockDocumentLineWriteRequest {
  readonly productId: string;
  readonly warehouseId: string;
  readonly quantity: number;
  readonly direction: StockMovementDirection;
  /**
   * Required on every opening-stock line. Optional on an inbound adjustment line: whether it is
   * needed depends on whether valuation is active when the document posts, which the server
   * decides under its valuation lock. Omitted on outbound lines, which consume the warehouse
   * average.
   */
  readonly unitCost?: number | null;
}

export interface StockDocumentWriteRequest {
  readonly documentDate: string;
  readonly reasonCode: StockAdjustmentReasonCode;
  readonly note: string;
  readonly lines: readonly StockDocumentLineWriteRequest[];
}

export interface StockDocumentListParams {
  readonly status?: StockDocumentStatus;
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function stockDocumentBasePath(type: StockDocumentType): string {
  return type === 'OpeningStock'
    ? '/api/inventory/opening-stock-documents'
    : '/api/inventory/adjustments';
}

export function stockDocumentPagePath(type: StockDocumentType): string {
  return type === 'OpeningStock' ? '/inventory/opening-stock' : '/inventory/adjustments';
}

export function listStockDocuments(
  type: StockDocumentType,
  params: StockDocumentListParams,
): Promise<PagedResult<StockDocument>> {
  return apiGet<PagedResult<StockDocument>>(`${stockDocumentBasePath(type)}${toQueryString({ ...params })}`);
}

export function getStockDocument(type: StockDocumentType, id: string): Promise<StockDocument> {
  return apiGet<StockDocument>(`${stockDocumentBasePath(type)}/${id}`);
}

export function createStockDocument(
  type: StockDocumentType,
  request: StockDocumentWriteRequest,
): Promise<StockDocument> {
  return apiPost<StockDocument>(stockDocumentBasePath(type), request);
}

export function updateStockDocument(
  type: StockDocumentType,
  id: string,
  request: StockDocumentWriteRequest,
): Promise<StockDocument> {
  return apiPut<StockDocument>(`${stockDocumentBasePath(type)}/${id}`, request);
}

export function postStockDocument(type: StockDocumentType, id: string): Promise<StockDocument> {
  return apiPost<StockDocument>(`${stockDocumentBasePath(type)}/${id}/post`);
}

export function reverseStockDocument(type: StockDocumentType, id: string): Promise<StockDocument> {
  return apiPost<StockDocument>(`${stockDocumentBasePath(type)}/${id}/reverse`);
}

export function stockDocumentTypeLabel(type: StockDocumentType): string {
  return type === 'OpeningStock' ? 'Açılış Stoku' : 'Stok Düzeltmesi';
}

export function stockDocumentStatusLabel(status: StockDocumentStatus): string {
  switch (status) {
    case 'Draft':
      return 'Taslak';
    case 'Posted':
      return 'Post Edildi';
    case 'Reversed':
      return 'Ters Çevrildi';
  }
}

export function reasonLabel(reason: StockAdjustmentReasonCode): string {
  switch (reason) {
    case 'OpeningBalance':
      return 'Açılış bakiyesi';
    case 'Damage':
      return 'Hasar';
    case 'Loss':
      return 'Kayıp';
    case 'FoundStock':
      return 'Bulunan stok';
    case 'Correction':
      return 'Düzeltme';
    case 'PhysicalCountCorrection':
      return 'Fiziki sayım düzeltmesi';
    case 'Other':
      return 'Diğer';
  }
}
