import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';

export interface UnitOfMeasure {
  readonly id: string;
  readonly code: string;
  readonly name: string;
  readonly quantityScale: number;
  readonly isArchived: boolean;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
}

/** The body of both `POST /api/inventory/units-of-measure` and its `PUT .../{id}`. */
export interface UnitOfMeasureWriteRequest {
  readonly code: string;
  readonly name: string;
  readonly quantityScale: number;
}

export interface UnitOfMeasureListParams {
  readonly search?: string;
  readonly includeArchived?: boolean;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listUnitsOfMeasure(
  params: UnitOfMeasureListParams,
): Promise<PagedResult<UnitOfMeasure>> {
  return apiGet<PagedResult<UnitOfMeasure>>(
    `/api/inventory/units-of-measure${toQueryString({ ...params })}`,
  );
}

export function getUnitOfMeasure(id: string): Promise<UnitOfMeasure> {
  return apiGet<UnitOfMeasure>(`/api/inventory/units-of-measure/${id}`);
}

export function createUnitOfMeasure(request: UnitOfMeasureWriteRequest): Promise<UnitOfMeasure> {
  return apiPost<UnitOfMeasure>('/api/inventory/units-of-measure', request);
}

export function updateUnitOfMeasure(
  id: string,
  request: UnitOfMeasureWriteRequest,
): Promise<UnitOfMeasure> {
  return apiPut<UnitOfMeasure>(`/api/inventory/units-of-measure/${id}`, request);
}

export function archiveUnitOfMeasure(id: string): Promise<UnitOfMeasure> {
  return apiPost<UnitOfMeasure>(`/api/inventory/units-of-measure/${id}/archive`);
}

export function restoreUnitOfMeasure(id: string): Promise<UnitOfMeasure> {
  return apiPost<UnitOfMeasure>(`/api/inventory/units-of-measure/${id}/restore`);
}
