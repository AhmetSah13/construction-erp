import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';

export interface Warehouse {
  readonly id: string;
  readonly code: string;
  readonly name: string;
  readonly isArchived: boolean;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
}

/** The body of both `POST /api/inventory/warehouses` and its `PUT .../{id}`. */
export interface WarehouseWriteRequest {
  readonly code: string;
  readonly name: string;
}

export interface WarehouseListParams {
  readonly search?: string;
  readonly includeArchived?: boolean;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listWarehouses(params: WarehouseListParams): Promise<PagedResult<Warehouse>> {
  return apiGet<PagedResult<Warehouse>>(`/api/inventory/warehouses${toQueryString({ ...params })}`);
}

export function getWarehouse(id: string): Promise<Warehouse> {
  return apiGet<Warehouse>(`/api/inventory/warehouses/${id}`);
}

export function createWarehouse(request: WarehouseWriteRequest): Promise<Warehouse> {
  return apiPost<Warehouse>('/api/inventory/warehouses', request);
}

export function updateWarehouse(id: string, request: WarehouseWriteRequest): Promise<Warehouse> {
  return apiPut<Warehouse>(`/api/inventory/warehouses/${id}`, request);
}

export function archiveWarehouse(id: string): Promise<Warehouse> {
  return apiPost<Warehouse>(`/api/inventory/warehouses/${id}/archive`);
}

export function restoreWarehouse(id: string): Promise<Warehouse> {
  return apiPost<Warehouse>(`/api/inventory/warehouses/${id}/restore`);
}
