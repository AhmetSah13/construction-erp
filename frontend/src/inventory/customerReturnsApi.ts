import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import type { SalesDocumentStatus } from './materialSalesApi';
import { SALES_DOCUMENT_STATUS_LABELS } from './materialSalesApi';

export interface CustomerReturnLine {
  readonly id: string;
  readonly materialSaleLineId: string;
  readonly productId: string;
  readonly productCode: string;
  readonly productName: string;
  readonly unitOfMeasureId: string;
  readonly unitOfMeasureCode: string;
  readonly quantityScale: number;
  readonly soldQuantity: number;
  readonly alreadyReturnedQuantity: number;
  readonly remainingReturnableQuantity: number;
  readonly quantity: number;
  readonly unitPrice: number;
  readonly unitCost: number;
  /**
   * Indicative while Draft; once Posted these are the server-allocated residual amounts
   * (ADR-011 INV-07), never a client recomputation.
   */
  readonly creditedAmount: number | null;
  readonly creditedCost: number | null;
}

export interface CustomerReturn {
  readonly id: string;
  readonly returnNumber: string;
  readonly materialSaleId: string;
  readonly saleNumber: string;
  readonly customerPartyId: string;
  readonly customerName: string;
  readonly warehouseId: string;
  readonly warehouseCode: string;
  readonly warehouseName: string;
  readonly returnDate: string;
  readonly note: string | null;
  readonly status: SalesDocumentStatus;
  readonly creditedTotal: number;
  readonly creditedCostTotal: number;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
  readonly lines: readonly CustomerReturnLine[];
}

export interface CustomerReturnLineWriteRequest {
  readonly materialSaleLineId: string;
  readonly quantity: number;
}

export interface CustomerReturnWriteRequest {
  readonly materialSaleId: string;
  readonly returnDate: string;
  readonly note?: string | null;
  readonly lines: readonly CustomerReturnLineWriteRequest[];
}

export interface CustomerReturnListParams {
  readonly status?: SalesDocumentStatus | '';
  readonly materialSaleId?: string;
  readonly customerPartyId?: string;
  readonly warehouseId?: string;
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listCustomerReturns(params: CustomerReturnListParams): Promise<PagedResult<CustomerReturn>> {
  return apiGet<PagedResult<CustomerReturn>>(`/api/inventory/customer-returns${toQueryString({ ...params })}`);
}

export function getCustomerReturn(id: string): Promise<CustomerReturn> {
  return apiGet<CustomerReturn>(`/api/inventory/customer-returns/${id}`);
}

export function createCustomerReturn(request: CustomerReturnWriteRequest): Promise<CustomerReturn> {
  return apiPost<CustomerReturn>('/api/inventory/customer-returns', request);
}

export function updateCustomerReturn(id: string, request: CustomerReturnWriteRequest): Promise<CustomerReturn> {
  return apiPut<CustomerReturn>(`/api/inventory/customer-returns/${id}`, request);
}

export function postCustomerReturn(id: string): Promise<CustomerReturn> {
  return apiPost<CustomerReturn>(`/api/inventory/customer-returns/${id}/post`);
}

export function reverseCustomerReturn(id: string): Promise<CustomerReturn> {
  return apiPost<CustomerReturn>(`/api/inventory/customer-returns/${id}/reverse`);
}

export const CUSTOMER_RETURN_STATUS_LABELS = SALES_DOCUMENT_STATUS_LABELS;
