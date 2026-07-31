import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { FINANCIAL_STATUS_LABELS_TR } from '../ui/statusLabels';

export const OPENING_ENTRY_TYPES = [
  'SupplierPayable',
  'CustomerReceivable',
  'FinancialAccountBalance',
] as const;

export type OpeningEntryType = (typeof OPENING_ENTRY_TYPES)[number];

/**
 * What the user reads for each opening type. The wire value stays the enum name;
 * no screen ever shows `SupplierPayable`.
 */
export const OPENING_ENTRY_TYPE_LABELS: Record<OpeningEntryType, string> = {
  SupplierPayable: 'Tedarikçi Açılış Borcu',
  CustomerReceivable: 'Müşteri Açılış Alacağı',
  FinancialAccountBalance: 'Kasa / Banka Açılış Tutarı',
};

export const OPENING_ENTRY_STATUSES = ['Draft', 'Posted', 'Reversed'] as const;
export type OpeningEntryStatus = (typeof OPENING_ENTRY_STATUSES)[number];

/** Opening entries share the Draft → Posted → Reversed lifecycle wording. */
export const OPENING_ENTRY_STATUS_LABELS: Record<OpeningEntryStatus, string> =
  FINANCIAL_STATUS_LABELS_TR;

/**
 * A financial position the company already held before it started using the
 * application, carried into the ledger as an explicit auditable entry (ADR-010).
 *
 * Exactly one target is populated per type: a party for supplier and customer
 * openings, a financial account for account openings.
 */
export interface OpeningEntry {
  readonly id: string;
  readonly openingNumber: string;
  readonly type: OpeningEntryType;
  readonly partyId: string | null;
  readonly partyDisplayName: string | null;
  readonly financialAccountId: string | null;
  readonly financialAccountCode: string | null;
  readonly financialAccountName: string | null;
  readonly projectId: string | null;
  readonly projectCode: string | null;
  readonly projectName: string | null;
  readonly openingDate: string;
  readonly description: string;
  readonly amount: number;
  readonly currency: string;
  readonly status: OpeningEntryStatus;
  readonly reversalOfOpeningEntryId: string | null;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
}

/**
 * The create and update body. The target fields are nullable because which one
 * applies depends on `type`; the form clears the others when the type changes so
 * a stale identifier can never be submitted.
 */
export interface OpeningEntryWriteRequest {
  readonly type: OpeningEntryType;
  readonly partyId?: string | null;
  readonly financialAccountId?: string | null;
  readonly projectId?: string | null;
  readonly openingDate: string;
  readonly description: string;
  readonly amount: number;
  readonly currency?: string;
}

/**
 * Authoritative settlement figures for a supplier or customer opening. Never
 * recomputed in React. Account balance openings are not settlement targets and
 * the endpoint refuses them.
 */
export interface OpeningEntrySettlementSummary {
  readonly financialOpeningEntryId: string;
  readonly type: OpeningEntryType;
  readonly openingAmount: number;
  readonly postedPaymentAmount: number;
  readonly postedCollectionAmount: number;
  readonly remainingAmount: number;
  readonly isFullySettled: boolean;
  readonly currency: string;
}

export interface OpeningEntryListParams {
  readonly search?: string;
  readonly type?: OpeningEntryType | '';
  readonly partyId?: string;
  readonly financialAccountId?: string;
  readonly projectId?: string;
  readonly status?: OpeningEntryStatus | '';
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listOpeningEntries(
  params: OpeningEntryListParams,
): Promise<PagedResult<OpeningEntry>> {
  return apiGet<PagedResult<OpeningEntry>>(
    `/api/financial-opening-entries${toQueryString({ ...params })}`,
  );
}

export function getOpeningEntry(id: string): Promise<OpeningEntry> {
  return apiGet<OpeningEntry>(`/api/financial-opening-entries/${id}`);
}

export function getOpeningEntrySettlementSummary(
  id: string,
): Promise<OpeningEntrySettlementSummary> {
  return apiGet<OpeningEntrySettlementSummary>(
    `/api/financial-opening-entries/${id}/settlement-summary`,
  );
}

export function createOpeningEntry(request: OpeningEntryWriteRequest): Promise<OpeningEntry> {
  return apiPost<OpeningEntry>('/api/financial-opening-entries', request);
}

export function updateOpeningEntry(
  id: string,
  request: OpeningEntryWriteRequest,
): Promise<OpeningEntry> {
  return apiPut<OpeningEntry>(`/api/financial-opening-entries/${id}`, request);
}

export function postOpeningEntry(id: string): Promise<OpeningEntry> {
  return apiPost<OpeningEntry>(`/api/financial-opening-entries/${id}/post`);
}

export function reverseOpeningEntry(id: string): Promise<OpeningEntry> {
  return apiPost<OpeningEntry>(`/api/financial-opening-entries/${id}/reverse`);
}

/** Whether this entry currently holds a position: posted, and not a counter-record. */
export function isActivePostedOpening(entry: OpeningEntry): boolean {
  return entry.status === 'Posted' && entry.reversalOfOpeningEntryId === null;
}

/** Only supplier and customer openings can be settled with cash. */
export function isSettleable(entry: OpeningEntry): boolean {
  return isActivePostedOpening(entry) && entry.type !== 'FinancialAccountBalance';
}

/** The party or account an entry points at, for the list's "İlgili Cari / Hesap" column. */
export function openingTargetLabel(entry: OpeningEntry): string {
  if (entry.type === 'FinancialAccountBalance') {
    const code = entry.financialAccountCode ?? entry.financialAccountId ?? '—';

    return entry.financialAccountName === null ? code : `${code} · ${entry.financialAccountName}`;
  }

  return entry.partyDisplayName ?? entry.partyId ?? '—';
}

/** In-app destination for the entry's target, or `null` when there is nothing to link to. */
export function openingTargetHref(entry: OpeningEntry): string | null {
  if (entry.type === 'FinancialAccountBalance') {
    return entry.financialAccountId === null
      ? null
      : `/financial-accounts/${entry.financialAccountId}`;
  }

  return entry.partyId === null ? null : `/parties/${entry.partyId}`;
}
