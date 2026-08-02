import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';

/**
 * @param baseUnitOfMeasureCode Denormalised for display only, resolved by the API. It is
 * never sent back on write.
 */
export interface Product {
  readonly id: string;
  readonly code: string;
  readonly name: string;
  readonly baseUnitOfMeasureId: string;
  readonly baseUnitOfMeasureCode: string | null;
  readonly barcode: string | null;
  readonly isArchived: boolean;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
}

/** The body of both `POST /api/inventory/products` and its `PUT .../{id}`. */
export interface ProductWriteRequest {
  readonly code: string;
  readonly name: string;
  readonly baseUnitOfMeasureId: string;
  readonly barcode?: string | null;
}

export interface ProductListParams {
  readonly search?: string;
  readonly baseUnitOfMeasureId?: string;
  readonly includeArchived?: boolean;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listProducts(params: ProductListParams): Promise<PagedResult<Product>> {
  return apiGet<PagedResult<Product>>(`/api/inventory/products${toQueryString({ ...params })}`);
}

export function getProduct(id: string): Promise<Product> {
  return apiGet<Product>(`/api/inventory/products/${id}`);
}

export function createProduct(request: ProductWriteRequest): Promise<Product> {
  return apiPost<Product>('/api/inventory/products', request);
}

export function updateProduct(id: string, request: ProductWriteRequest): Promise<Product> {
  return apiPut<Product>(`/api/inventory/products/${id}`, request);
}

export function archiveProduct(id: string): Promise<Product> {
  return apiPost<Product>(`/api/inventory/products/${id}/archive`);
}

export function restoreProduct(id: string): Promise<Product> {
  return apiPost<Product>(`/api/inventory/products/${id}/restore`);
}
