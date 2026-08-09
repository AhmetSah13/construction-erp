import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import type { ProjectMaterialDocumentStatus } from './projectMaterialIssuesApi';
import { PROJECT_MATERIAL_DOCUMENT_STATUS_LABELS } from './projectMaterialIssuesApi';

export interface ProjectMaterialReturnLine {
  readonly id: string;
  readonly projectMaterialIssueLineId: string;
  readonly productId: string;
  readonly productCode: string;
  readonly productName: string;
  readonly unitOfMeasureId: string;
  readonly unitOfMeasureCode: string;
  readonly quantityScale: number;
  readonly issuedQuantity: number;
  readonly alreadyReturnedQuantity: number;
  readonly remainingReturnableQuantity: number;
  readonly quantity: number;
  readonly unitCost: number;
  /**
   * Indicative total while Draft; once Posted this is the server-allocated credited cost
   * (ADR-011 INV-06 section 7 residual allocation), never a client recomputation.
   */
  readonly lineTotal: number;
}

export interface ProjectMaterialReturn {
  readonly id: string;
  readonly returnNumber: string;
  readonly projectMaterialIssueId: string;
  readonly projectMaterialIssueNumber: string;
  readonly projectId: string;
  readonly projectCode: string;
  readonly projectName: string;
  readonly warehouseId: string;
  readonly warehouseCode: string;
  readonly warehouseName: string;
  readonly returnDate: string;
  readonly note: string | null;
  readonly status: ProjectMaterialDocumentStatus;
  readonly totalCost: number;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
  readonly lines: readonly ProjectMaterialReturnLine[];
}

export interface ProjectMaterialReturnLineWriteRequest {
  readonly projectMaterialIssueLineId: string;
  readonly quantity: number;
}

export interface ProjectMaterialReturnWriteRequest {
  readonly projectMaterialIssueId: string;
  readonly returnDate: string;
  readonly note?: string | null;
  readonly lines: readonly ProjectMaterialReturnLineWriteRequest[];
}

export interface ProjectMaterialReturnListParams {
  readonly status?: ProjectMaterialDocumentStatus | '';
  readonly projectMaterialIssueId?: string;
  readonly projectId?: string;
  readonly warehouseId?: string;
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listProjectMaterialReturns(
  params: ProjectMaterialReturnListParams,
): Promise<PagedResult<ProjectMaterialReturn>> {
  return apiGet<PagedResult<ProjectMaterialReturn>>(
    `/api/inventory/project-material-returns${toQueryString({ ...params })}`,
  );
}

export function getProjectMaterialReturn(id: string): Promise<ProjectMaterialReturn> {
  return apiGet<ProjectMaterialReturn>(`/api/inventory/project-material-returns/${id}`);
}

export function createProjectMaterialReturn(
  request: ProjectMaterialReturnWriteRequest,
): Promise<ProjectMaterialReturn> {
  return apiPost<ProjectMaterialReturn>('/api/inventory/project-material-returns', request);
}

export function updateProjectMaterialReturn(
  id: string,
  request: ProjectMaterialReturnWriteRequest,
): Promise<ProjectMaterialReturn> {
  return apiPut<ProjectMaterialReturn>(`/api/inventory/project-material-returns/${id}`, request);
}

export function postProjectMaterialReturn(id: string): Promise<ProjectMaterialReturn> {
  return apiPost<ProjectMaterialReturn>(`/api/inventory/project-material-returns/${id}/post`);
}

export function reverseProjectMaterialReturn(id: string): Promise<ProjectMaterialReturn> {
  return apiPost<ProjectMaterialReturn>(`/api/inventory/project-material-returns/${id}/reverse`);
}

export const PROJECT_MATERIAL_RETURN_STATUS_LABELS = PROJECT_MATERIAL_DOCUMENT_STATUS_LABELS;
