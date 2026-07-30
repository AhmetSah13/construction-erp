import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';

export const PARTY_KINDS = ['Person', 'Organization'] as const;
export type PartyKind = (typeof PARTY_KINDS)[number];

export const PARTY_ROLES = ['Customer', 'Supplier', 'Subcontractor', 'Other'] as const;
export type PartyRole = (typeof PARTY_ROLES)[number];

export interface Party {
  readonly id: string;
  readonly displayName: string;
  readonly kind: PartyKind;
  readonly roles: readonly PartyRole[];
  readonly taxNumber: string | null;
  readonly taxOffice: string | null;
  readonly email: string | null;
  readonly phone: string | null;
  readonly address: string | null;
  readonly isArchived: boolean;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
}

/** The body of both `POST /api/parties` and `PUT /api/parties/{id}`. */
export interface PartyWriteRequest {
  readonly displayName: string;
  readonly kind: PartyKind;
  readonly roles: readonly PartyRole[];
  readonly taxNumber?: string | null;
  readonly taxOffice?: string | null;
  readonly email?: string | null;
  readonly phone?: string | null;
  readonly address?: string | null;
}

export interface PartyListParams {
  readonly search?: string;
  readonly role?: PartyRole | '';
  readonly kind?: PartyKind | '';
  readonly includeArchived?: boolean;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listParties(params: PartyListParams): Promise<PagedResult<Party>> {
  return apiGet<PagedResult<Party>>(`/api/parties${toQueryString({ ...params })}`);
}

export function getParty(id: string): Promise<Party> {
  return apiGet<Party>(`/api/parties/${id}`);
}

export function createParty(request: PartyWriteRequest): Promise<Party> {
  return apiPost<Party>('/api/parties', request);
}

export function updateParty(id: string, request: PartyWriteRequest): Promise<Party> {
  return apiPut<Party>(`/api/parties/${id}`, request);
}

export function archiveParty(id: string): Promise<Party> {
  return apiPost<Party>(`/api/parties/${id}/archive`);
}

export function restoreParty(id: string): Promise<Party> {
  return apiPost<Party>(`/api/parties/${id}/restore`);
}
