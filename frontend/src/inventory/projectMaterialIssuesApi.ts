import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { FINANCIAL_STATUS_LABELS_TR } from '../ui/statusLabels';

export const PROJECT_MATERIAL_DOCUMENT_STATUSES = ['Draft', 'Posted', 'Reversed'] as const;
export type ProjectMaterialDocumentStatus = (typeof PROJECT_MATERIAL_DOCUMENT_STATUSES)[number];

export interface ProjectMaterialIssueLine {
  readonly id: string;
  readonly productId: string;
  readonly productCode: string;
  readonly productName: string;
  readonly unitOfMeasureId: string;
  readonly unitOfMeasureCode: string;
  readonly quantityScale: number;
  readonly quantity: number;
  /** Six-decimal informational average; null until the issue posts. */
  readonly unitCost: number | null;
  /** The authoritative frozen project cost of this line; null until posted. */
  readonly lineCost: number | null;
  readonly alreadyReturnedQuantity: number;
  readonly remainingReturnableQuantity: number;
}

export interface ProjectMaterialIssue {
  readonly id: string;
  readonly issueNumber: string;
  readonly projectId: string;
  readonly projectCode: string;
  readonly projectName: string;
  readonly warehouseId: string;
  readonly warehouseCode: string;
  readonly warehouseName: string;
  readonly issueDate: string;
  readonly note: string | null;
  readonly status: ProjectMaterialDocumentStatus;
  /** Sum of frozen line costs; zero while still Draft. */
  readonly totalCost: number;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
  readonly lines: readonly ProjectMaterialIssueLine[];
}

export interface ProjectMaterialIssueLineWriteRequest {
  readonly productId: string;
  readonly quantity: number;
}

export interface ProjectMaterialIssueWriteRequest {
  readonly projectId: string;
  readonly warehouseId: string;
  readonly issueDate: string;
  readonly note?: string | null;
  readonly lines: readonly ProjectMaterialIssueLineWriteRequest[];
}

export interface ProjectMaterialIssueListParams {
  readonly status?: ProjectMaterialDocumentStatus | '';
  readonly projectId?: string;
  readonly warehouseId?: string;
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listProjectMaterialIssues(
  params: ProjectMaterialIssueListParams,
): Promise<PagedResult<ProjectMaterialIssue>> {
  return apiGet<PagedResult<ProjectMaterialIssue>>(
    `/api/inventory/project-material-issues${toQueryString({ ...params })}`,
  );
}

export function getProjectMaterialIssue(id: string): Promise<ProjectMaterialIssue> {
  return apiGet<ProjectMaterialIssue>(`/api/inventory/project-material-issues/${id}`);
}

export function createProjectMaterialIssue(
  request: ProjectMaterialIssueWriteRequest,
): Promise<ProjectMaterialIssue> {
  return apiPost<ProjectMaterialIssue>('/api/inventory/project-material-issues', request);
}

export function updateProjectMaterialIssue(
  id: string,
  request: ProjectMaterialIssueWriteRequest,
): Promise<ProjectMaterialIssue> {
  return apiPut<ProjectMaterialIssue>(`/api/inventory/project-material-issues/${id}`, request);
}

export function postProjectMaterialIssue(id: string): Promise<ProjectMaterialIssue> {
  return apiPost<ProjectMaterialIssue>(`/api/inventory/project-material-issues/${id}/post`);
}

export function reverseProjectMaterialIssue(id: string): Promise<ProjectMaterialIssue> {
  return apiPost<ProjectMaterialIssue>(`/api/inventory/project-material-issues/${id}/reverse`);
}

/** Shares the Draft -> Posted -> Reversed lifecycle labels with the rest of the product. */
export const PROJECT_MATERIAL_DOCUMENT_STATUS_LABELS: Record<ProjectMaterialDocumentStatus, string> =
  FINANCIAL_STATUS_LABELS_TR;
