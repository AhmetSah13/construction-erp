import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';

export const FINANCIAL_ACCOUNT_TYPES = ['Cash', 'Bank'] as const;
export type FinancialAccountType = (typeof FINANCIAL_ACCOUNT_TYPES)[number];

export const FINANCIAL_ACCOUNT_TYPE_LABELS: Record<FinancialAccountType, string> = {
  Cash: 'Kasa',
  Bank: 'Banka',
};

export interface FinancialAccount {
  readonly id: string;
  readonly code: string;
  readonly name: string;
  readonly type: FinancialAccountType;
  readonly currency: string;
  readonly isArchived: boolean;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
}

export interface FinancialAccountWriteRequest {
  readonly code: string;
  readonly name: string;
  readonly type: FinancialAccountType;
  readonly currency?: string;
}

export interface FinancialAccountListParams {
  readonly search?: string;
  readonly type?: FinancialAccountType | '';
  readonly includeArchived?: boolean;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listFinancialAccounts(
  params: FinancialAccountListParams,
): Promise<PagedResult<FinancialAccount>> {
  return apiGet<PagedResult<FinancialAccount>>(
    `/api/financial-accounts${toQueryString({ ...params })}`,
  );
}

export function getFinancialAccount(id: string): Promise<FinancialAccount> {
  return apiGet<FinancialAccount>(`/api/financial-accounts/${id}`);
}

export function createFinancialAccount(
  request: FinancialAccountWriteRequest,
): Promise<FinancialAccount> {
  return apiPost<FinancialAccount>('/api/financial-accounts', request);
}

export function updateFinancialAccount(
  id: string,
  request: FinancialAccountWriteRequest,
): Promise<FinancialAccount> {
  return apiPut<FinancialAccount>(`/api/financial-accounts/${id}`, request);
}

export function archiveFinancialAccount(id: string): Promise<FinancialAccount> {
  return apiPost<FinancialAccount>(`/api/financial-accounts/${id}/archive`);
}
