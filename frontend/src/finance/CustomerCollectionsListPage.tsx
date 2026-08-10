import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Wallet } from 'lucide-react';
import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';

import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { listParties } from '../parties/partiesApi';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import CollapsibleListFilters from './CollapsibleListFilters';
import {
  collectionTargetLabel,
  COLLECTION_STATUS_LABELS,
  COLLECTION_STATUSES,
  listCustomerCollections,
  postCustomerCollection,
  reverseCustomerCollection,
  type CollectionStatus,
  type CustomerCollection,
  type CustomerCollectionListParams,
} from './customerCollectionsApi';
import {
  COLLECTION_POST_CONFIRMATION,
  COLLECTION_REVERSE_CONFIRMATION,
} from './customerFinanceCopy';
import { listCustomerReceivables } from './customerReceivablesApi';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { FINANCIAL_ACCOUNT_TYPE_LABELS, listFinancialAccounts } from './financialAccountsApi';
import { formatListDate, formatTry } from './money';

type PendingConfirm =
  | { readonly kind: 'post'; readonly collection: CustomerCollection }
  | { readonly kind: 'reverse'; readonly collection: CustomerCollection }
  | null;

export default function CustomerCollectionsListPage() {
  const queryClient = useQueryClient();
  const [search, setSearch] = useState('');
  const [customerReceivableId, setCustomerReceivableId] = useState('');
  const [customerPartyId, setCustomerPartyId] = useState('');
  const [financialAccountId, setFinancialAccountId] = useState('');
  const [status, setStatus] = useState<CollectionStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const params: CustomerCollectionListParams = {
    search,
    customerReceivableId,
    customerPartyId,
    financialAccountId,
    status,
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const collections = useQuery({
    queryKey: ['customer-collections', params],
    queryFn: () => listCustomerCollections(params),
  });
  const receivables = useQuery({
    queryKey: ['customer-receivables', { pageSize: 200 }],
    queryFn: () => listCustomerReceivables({ pageSize: 200 }),
  });
  const customers = useQuery({
    queryKey: ['parties', { role: 'Customer', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Customer', pageSize: 200 }),
  });
  const accounts = useQuery({
    queryKey: ['financial-accounts', { pageSize: 200, includeArchived: true }],
    queryFn: () => listFinancialAccounts({ pageSize: 200, includeArchived: true }),
  });

  const customerOptions = useMemo(
    () => (customers.data?.items ?? []).filter((party) => !party.isArchived),
    [customers.data?.items],
  );

  const refresh = async () => {
    setDialogError(null);
    setPendingConfirm(null);
    await queryClient.invalidateQueries({ queryKey: ['customer-collections'] });
    await queryClient.invalidateQueries({ queryKey: ['receivable-settlement'] });
    await queryClient.invalidateQueries({ queryKey: ['financial-account-summary'] });
  };

  const post = useMutation({
    mutationFn: postCustomerCollection,
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });
  const reverse = useMutation({
    mutationFn: reverseCustomerCollection,
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  function openConfirm(next: PendingConfirm): void {
    setDialogError(null);
    setPendingConfirm(next);
  }

  const pending = post.isPending || reverse.isPending;

  function closeConfirm(): void {
    if (!pending) {
      setDialogError(null);
      setPendingConfirm(null);
    }
  }

  const activeFilterCount = [
    search,
    customerReceivableId,
    customerPartyId,
    financialAccountId,
    status,
    fromDate,
    toDate,
  ].filter((value) => value !== '').length;

  return (
    <section>
      <PageHeader
        title="Müşteri Tahsilatları"
        description="Müşteri alacaklarına karşılık alınan tahsilatları oluşturun, kesinleştirin ve izleyin."
        actions={
          <ButtonLink to="/customer-collections/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Tahsilat
          </ButtonLink>
        }
      />

      <CollapsibleListFilters
        activeFilterCount={activeFilterCount}
        activeSummary="Aktif filtreler sonuçları daraltıyor."
        fieldsClassName="grid gap-4 sm:grid-cols-2 lg:grid-cols-4"
      >
          <Input
            type="search"
            label="Ara"
            placeholder="Tahsilat numarası veya açıklama"
            value={search}
            className="sm:col-span-2"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />
          <Select
            label="Alacak"
            value={customerReceivableId}
            onChange={(event) => replaceFilter(() => setCustomerReceivableId(event.target.value))}
          >
            <option value="">Tüm Alacaklar</option>
            {receivables.data?.items.map((receivable) => (
              <option key={receivable.id} value={receivable.id}>
                {receivable.receivableNumber}
              </option>
            ))}
          </Select>
          <Select
            label="Müşteri"
            value={customerPartyId}
            onChange={(event) => replaceFilter(() => setCustomerPartyId(event.target.value))}
          >
            <option value="">Tüm Müşteriler</option>
            {customerOptions.map((party) => (
              <option key={party.id} value={party.id}>
                {party.displayName}
              </option>
            ))}
          </Select>
          <Select
            label="Finansal Hesap"
            value={financialAccountId}
            onChange={(event) => replaceFilter(() => setFinancialAccountId(event.target.value))}
          >
            <option value="">Tüm Hesaplar</option>
            {accounts.data?.items.map((account) => (
              <option key={account.id} value={account.id}>
                {account.code} · {account.name} ({FINANCIAL_ACCOUNT_TYPE_LABELS[account.type]})
              </option>
            ))}
          </Select>
          <Select
            label="Durum"
            value={status}
            onChange={(event) =>
              replaceFilter(() => setStatus(event.target.value as CollectionStatus | ''))
            }
          >
            <option value="">Tüm Durumlar</option>
            {COLLECTION_STATUSES.map((value) => (
              <option key={value} value={value}>
                {COLLECTION_STATUS_LABELS[value]}
              </option>
            ))}
          </Select>
          <Input
            type="date"
            label="Başlangıç tarihi"
            value={fromDate}
            onChange={(event) => replaceFilter(() => setFromDate(event.target.value))}
          />
          <Input
            type="date"
            label="Bitiş tarihi"
            value={toDate}
            onChange={(event) => replaceFilter(() => setToDate(event.target.value))}
          />
      </CollapsibleListFilters>

      {collections.isPending && <LoadingBlock label="Müşteri tahsilatları yükleniyor…" rows={6} />}
      {collections.isError && (
        <Alert tone="danger" title="Tahsilatlar yüklenemedi">
          {toFinanceErrorMessage(collections.error)}
        </Alert>
      )}
      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {collections.isSuccess &&
        (collections.data.items.length === 0 ? (
          <EmptyState
            icon={Wallet}
            title="Tahsilat bulunamadı"
            description="Bu filtreye uyan müşteri tahsilatı yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Tahsilat düğmesiyle yeni bir tahsilat oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[64rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Tahsilat Numarası
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tarih
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Müşteri
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Alacak
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Finansal Hesap
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-right">
                      Tutar
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Durum
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-right">
                      İşlemler
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {collections.data.items.map((collection) => (
                    <tr key={collection.id} className="border-b border-border hover:bg-neutral-25">
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          className="text-accent-700 hover:underline"
                          to={`/customer-collections/${collection.id}`}
                        >
                          {collection.collectionNumber}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{formatListDate(collection.collectionDate)}</td>
                      <td className="px-4 py-2.5">{collection.customerDisplayName ?? '—'}</td>
                      {/* The target is read from the authoritative id, never from the
                          reference number's prefix. */}
                      <td className="px-4 py-2.5">
                        {collection.customerOpeningEntryId !== null ? (
                          <>
                            <Link
                              className="text-accent-700 hover:underline"
                              to={`/opening-entries/${collection.customerOpeningEntryId}`}
                            >
                              {collection.customerOpeningNumber ??
                                collection.customerOpeningEntryId}
                            </Link>
                            <div className="text-xs text-neutral-500">
                              {collectionTargetLabel(collection)}
                            </div>
                          </>
                        ) : collection.customerReceivableId !== null ? (
                          <>
                            <Link
                              className="text-accent-700 hover:underline"
                              to={`/customer-receivables/${collection.customerReceivableId}`}
                            >
                              {collection.receivableNumber ?? collection.customerReceivableId}
                            </Link>
                            <div className="text-xs text-neutral-500">
                              {collectionTargetLabel(collection)}
                            </div>
                          </>
                        ) : (
                          '—'
                        )}
                      </td>
                      <td className="px-4 py-2.5">{collection.financialAccountCode ?? '—'}</td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(collection.amount)}
                      </td>
                      <td className="px-4 py-2.5">
                        <StatusBadge status={collection.status} />
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${collection.collectionNumber} işlemleri`}>
                          <ActionMenuItem to={`/customer-collections/${collection.id}`}>
                            İncele
                          </ActionMenuItem>
                          {collection.status === 'Draft' && (
                            <>
                              <ActionMenuItem to={`/customer-collections/${collection.id}/edit`}>
                                Düzenle
                              </ActionMenuItem>
                              <ActionMenuItem
                                onSelect={() => openConfirm({ kind: 'post', collection })}
                              >
                                Kesinleştir
                              </ActionMenuItem>
                            </>
                          )}
                          {collection.status === 'Posted' &&
                            collection.reversalOfCollectionId === null && (
                              <ActionMenuItem
                                destructive
                                onSelect={() => openConfirm({ kind: 'reverse', collection })}
                              >
                                Ters Çevir
                              </ActionMenuItem>
                            )}
                        </ActionMenu>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        ))}
      {collections.isSuccess && (
        <Pager
          page={collections.data.page}
          pageSize={collections.data.pageSize}
          totalCount={collections.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={pendingConfirm?.kind === 'post'}
        title={`${pendingConfirm?.collection.collectionNumber ?? ''} kesinleştirilsin mi?`}
        description={<p>{COLLECTION_POST_CONFIRMATION}</p>}
        confirmLabel="Tahsilatı Kesinleştir"
        pendingLabel="Kesinleştiriliyor…"
        pending={post.isPending}
        error={pendingConfirm?.kind === 'post' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'post' && !post.isPending) {
            setDialogError(null);
            post.mutate(pendingConfirm.collection.id);
          }
        }}
      />
      <ConfirmDialog
        open={pendingConfirm?.kind === 'reverse'}
        title={`${pendingConfirm?.collection.collectionNumber ?? ''} ters çevrilsin mi?`}
        description={<p>{COLLECTION_REVERSE_CONFIRMATION}</p>}
        confirmLabel="Tahsilatı Ters Çevir"
        pendingLabel="Ters çevriliyor…"
        pending={reverse.isPending}
        tone="destructive"
        error={pendingConfirm?.kind === 'reverse' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'reverse' && !reverse.isPending) {
            setDialogError(null);
            reverse.mutate(pendingConfirm.collection.id);
          }
        }}
      />
    </section>
  );
}
