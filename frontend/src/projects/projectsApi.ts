import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { PROJECT_STATUS_LABELS_TR } from '../ui/statusLabels';

export const PROJECT_STATUSES = ['Draft', 'Active', 'OnHold', 'Completed', 'Cancelled'] as const;
export type ProjectStatus = (typeof PROJECT_STATUSES)[number];

/**
 * The label shown for a status; the wire value stays the enum name.
 *
 * The Turkish wording lives in the design system, so a status reads the same
 * here as it does inside a `StatusBadge`.
 */
export const PROJECT_STATUS_LABELS: Record<ProjectStatus, string> = PROJECT_STATUS_LABELS_TR;

export interface Project {
  readonly id: string;
  readonly code: string;
  readonly name: string;
  readonly customerPartyId: string | null;
  readonly customerDisplayName: string | null;
  readonly location: string | null;
  readonly startDate: string | null;
  readonly expectedEndDate: string | null;
  readonly status: ProjectStatus;
  readonly isArchived: boolean;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
}

/** The body of both `POST /api/projects` and `PUT /api/projects/{id}`. */
export interface ProjectWriteRequest {
  readonly code: string;
  readonly name: string;
  readonly status: ProjectStatus;
  readonly customerPartyId?: string | null;
  readonly location?: string | null;
  readonly startDate?: string | null;
  readonly expectedEndDate?: string | null;
}

export interface ProjectListParams {
  readonly search?: string;
  readonly status?: ProjectStatus | '';
  readonly customerPartyId?: string;
  readonly includeArchived?: boolean;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listProjects(params: ProjectListParams): Promise<PagedResult<Project>> {
  return apiGet<PagedResult<Project>>(`/api/projects${toQueryString({ ...params })}`);
}

export function getProject(id: string): Promise<Project> {
  return apiGet<Project>(`/api/projects/${id}`);
}

export function createProject(request: ProjectWriteRequest): Promise<Project> {
  return apiPost<Project>('/api/projects', request);
}

export function updateProject(id: string, request: ProjectWriteRequest): Promise<Project> {
  return apiPut<Project>(`/api/projects/${id}`, request);
}

export function archiveProject(id: string): Promise<Project> {
  return apiPost<Project>(`/api/projects/${id}/archive`);
}

export function restoreProject(id: string): Promise<Project> {
  return apiPost<Project>(`/api/projects/${id}/restore`);
}
