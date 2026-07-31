import { apiGet, apiPost, apiPut, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { FINANCIAL_STATUS_LABELS_TR } from '../ui/statusLabels';

export const COLLECTION_STATUSES = ['Draft', 'Posted', 'Reversed'] as const;
export type CollectionStatus = (typeof COLLECTION_STATUSES)[number];

export const COLLECTION_STATUS_LABELS: Record<CollectionStatus, string> =
  FINANCIAL_STATUS_LABELS_TR;

/**
 * A collection settles exactly one receivable source: a posted receivable, or a
 * posted customer opening receivable (ADR-010). Both authoritative identifiers
 * are exposed and exactly one is populated.
 */
export interface CustomerCollection {
  readonly id: string;
  readonly collectionNumber: string;
  readonly customerReceivableId: string | null;
  readonly receivableNumber: string | null;
  readonly customerOpeningEntryId: string | null;
  readonly customerOpeningNumber: string | null;
  readonly customerPartyId: string;
  readonly customerDisplayName: string | null;
  readonly financialAccountId: string;
  readonly financialAccountCode: string | null;
  readonly collectionDate: string;
  readonly description: string | null;
  readonly amount: number;
  readonly currency: string;
  readonly status: CollectionStatus;
  readonly reversalOfCollectionId: string | null;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly postedAtUtc: string | null;
  readonly reversedAtUtc: string | null;
}

/** Exactly one of `customerReceivableId` and `customerOpeningEntryId` must be supplied. */
export interface CustomerCollectionWriteRequest {
  readonly customerReceivableId?: string | null;
  readonly customerOpeningEntryId?: string | null;
  readonly customerPartyId: string;
  readonly financialAccountId: string;
  readonly collectionDate: string;
  readonly description?: string | null;
  readonly amount: number;
  readonly currency?: string;
}

export interface CustomerCollectionListParams {
  readonly search?: string;
  readonly customerReceivableId?: string;
  readonly customerOpeningEntryId?: string;
  readonly customerPartyId?: string;
  readonly financialAccountId?: string;
  readonly status?: CollectionStatus | '';
  readonly fromDate?: string;
  readonly toDate?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listCustomerCollections(
  params: CustomerCollectionListParams,
): Promise<PagedResult<CustomerCollection>> {
  return apiGet<PagedResult<CustomerCollection>>(
    `/api/customer-collections${toQueryString({ ...params })}`,
  );
}

export function getCustomerCollection(id: string): Promise<CustomerCollection> {
  return apiGet<CustomerCollection>(`/api/customer-collections/${id}`);
}

export function createCustomerCollection(
  request: CustomerCollectionWriteRequest,
): Promise<CustomerCollection> {
  return apiPost<CustomerCollection>('/api/customer-collections', request);
}

export function updateCustomerCollection(
  id: string,
  request: CustomerCollectionWriteRequest,
): Promise<CustomerCollection> {
  return apiPut<CustomerCollection>(`/api/customer-collections/${id}`, request);
}

export function postCustomerCollection(id: string): Promise<CustomerCollection> {
  return apiPost<CustomerCollection>(`/api/customer-collections/${id}/post`);
}

export function reverseCustomerCollection(id: string): Promise<CustomerCollection> {
  return apiPost<CustomerCollection>(`/api/customer-collections/${id}/reverse`);
}

/**
 * Whether a posted, non-reversed collection exists in the list — the state that
 * blocks reversing the receivable it belongs to. Draft collections do not block it.
 */
export function hasActivePostedCollection(
  collections: readonly CustomerCollection[] | undefined,
): boolean {
  return (collections ?? []).some(
    (item) => item.status === 'Posted' && item.reversalOfCollectionId === null,
  );
}

/** Whether this collection settles an opening receivable rather than a receivable. */
export function targetsOpeningEntry(collection: CustomerCollection): boolean {
  return collection.customerOpeningEntryId !== null;
}

/** What the collection is settling, for list and detail screens. */
export const COLLECTION_TARGET_LABELS = {
  receivable: 'Müşteri alacağı tahsilatı',
  opening: 'Açılış alacağı tahsilatı',
} as const;

export function collectionTargetLabel(collection: CustomerCollection): string {
  return targetsOpeningEntry(collection)
    ? COLLECTION_TARGET_LABELS.opening
    : COLLECTION_TARGET_LABELS.receivable;
}
