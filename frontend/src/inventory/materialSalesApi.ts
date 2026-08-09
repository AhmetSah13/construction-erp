import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { FINANCIAL_STATUS_LABELS_TR } from '../ui/statusLabels';

export const SALES_DOCUMENT_STATUSES = ['Draft', 'Posted', 'Reversed'] as const;
export type SalesDocumentStatus = (typeof SALES_DOCUMENT_STATUSES)[number];

export interface MaterialSaleLine {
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
  /** Six-decimal informational cost of goods sold average; null until the sale posts. */
  readonly unitCost: number | null;
  /** The authoritative frozen cost of goods sold for this line; null until posted. */
  readonly lineCost: number | null;
  readonly alreadyReturnedQuantity: number;
  readonly remainingReturnableQuantity: number;
}

export interface MaterialSale {
  readonly id: string;
  readonly saleNumber: string;
  readonly customerPartyId: string;
  readonly customerName: string;
  readonly projectId: string | null;
  readonly projectCode: string | null;
  readonly projectName: string | null;
  readonly warehouseId: string;
  readonly warehouseCode: string;
  readonly warehouseName: string;
  readonly saleDate: string;
  readonly externalReference: string | null;
  readonly note: string | null;
  readonly status: SalesDocumentStatus;
  readonly totalAmount: number;
  readonly cashAmount: number;
  readonly creditAmount: number;
  readonly financialAccountId: string | null;
  readonly financialAccountName: string | null;
  /** Sum of frozen line costs (cost of goods sold); zero while still Draft. */
  readonly totalCost: number;
  readonly customerReceivableId: string | null;
  readonly customerCollectionId: string | null;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
  readonly lines: readonly MaterialSaleLine[];
}

export interface MaterialSaleLineWriteRequest {
  readonly productId: string;
  readonly quantity: number;
  readonly unitPrice: number;
}

export interface MaterialSaleWriteRequest {
  readonly customerPartyId: string;
  readonly projectId?: string | null;
  readonly warehouseId: string;
  readonly saleDate: string;
  readonly externalReference?: string | null;
  readonly note?: string | null;
  readonly cashAmount: number;
  readonly financialAccountId?: string | null;
  readonly lines: readonly MaterialSaleLineWriteRequest[];
}

export interface MaterialSaleListParams {
  readonly status?: SalesDocumentStatus | '';
  readonly customerPartyId?: string;
  readonly projectId?: string;
  readonly warehouseId?: string;
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listMaterialSales(params: MaterialSaleListParams): Promise<PagedResult<MaterialSale>> {
  return apiGet<PagedResult<MaterialSale>>(`/api/inventory/material-sales${toQueryString({ ...params })}`);
}

export function getMaterialSale(id: string): Promise<MaterialSale> {
  return apiGet<MaterialSale>(`/api/inventory/material-sales/${id}`);
}

export function createMaterialSale(request: MaterialSaleWriteRequest): Promise<MaterialSale> {
  return apiPost<MaterialSale>('/api/inventory/material-sales', request);
}

export function updateMaterialSale(id: string, request: MaterialSaleWriteRequest): Promise<MaterialSale> {
  return apiPut<MaterialSale>(`/api/inventory/material-sales/${id}`, request);
}

export function postMaterialSale(id: string): Promise<MaterialSale> {
  return apiPost<MaterialSale>(`/api/inventory/material-sales/${id}/post`);
}

export function reverseMaterialSale(id: string): Promise<MaterialSale> {
  return apiPost<MaterialSale>(`/api/inventory/material-sales/${id}/reverse`);
}

/** Shares the Draft -> Posted -> Reversed lifecycle labels with the rest of the product. */
export const SALES_DOCUMENT_STATUS_LABELS: Record<SalesDocumentStatus, string> = FINANCIAL_STATUS_LABELS_TR;
