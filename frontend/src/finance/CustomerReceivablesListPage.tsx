import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { HandCoins, Plus } from 'lucide-react';
import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';

import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { listParties } from '../parties/partiesApi';
import { listProjects } from '../projects/projectsApi';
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
  RECEIVABLE_NATURE_NOTE,
  RECEIVABLE_POST_CONFIRMATION,
  RECEIVABLE_REVERSE_CONFIRMATION,
} from './customerFinanceCopy';
import {
  isCollectible,
  listCustomerReceivables,
  postCustomerReceivable,
  RECEIVABLE_STATUS_LABELS,
  RECEIVABLE_STATUSES,
  reverseCustomerReceivable,
  type CustomerReceivable,
  type CustomerReceivableListParams,
  type ReceivableStatus,
} from './customerReceivablesApi';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { formatListDate, formatTry } from './money';

type PendingConfirm =
  | { readonly kind: 'post'; readonly receivable: CustomerReceivable }
  | { readonly kind: 'reverse'; readonly receivable: CustomerReceivable }
  | null;

export default function CustomerReceivablesListPage() {
  const queryClient = useQueryClient();
  const [search, setSearch] = useState('');
  const [customerPartyId, setCustomerPartyId] = useState('');
  const [projectId, setProjectId] = useState('');
  const [status, setStatus] = useState<ReceivableStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [dueFromDate, setDueFromDate] = useState('');
  const [dueToDate, setDueToDate] = useState('');
  const [page, setPage] = useState(1);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const params: CustomerReceivableListParams = {
    search,
    customerPartyId,
    projectId,
    status,
    fromDate,
    toDate,
    dueFromDate,
    dueToDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const receivables = useQuery({
    queryKey: ['customer-receivables', params],
    queryFn: () => listCustomerReceivables(params),
  });
  const customers = useQuery({
    queryKey: ['parties', { role: 'Customer', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Customer', pageSize: 200 }),
  });
  const projects = useQuery({
    queryKey: ['projects', { pageSize: 200, includeArchived: true }],
    queryFn: () => listProjects({ pageSize: 200, includeArchived: true }),
  });

  const customerOptions = useMemo(
    () => (customers.data?.items ?? []).filter((party) => !party.isArchived),
    [customers.data?.items],
  );

  const refresh = async () => {
    setDialogError(null);
    setPendingConfirm(null);
    await queryClient.invalidateQueries({ queryKey: ['customer-receivables'] });
    await queryClient.invalidateQueries({ queryKey: ['receivable-settlement'] });
  };

  const post = useMutation({
    mutationFn: postCustomerReceivable,
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });
  const reverse = useMutation({
    mutationFn: reverseCustomerReceivable,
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
    customerPartyId,
    projectId,
    status,
    fromDate,
    toDate,
    dueFromDate,
    dueToDate,
  ].filter((value) => value !== '').length;

  return (
    <section>
      <PageHeader
        title="Müşteri Alacakları"
        description="Müşterilerden tahsil edilecek operasyonel alacakları oluşturun, kesinleştirin ve izleyin."
        actions={
          <ButtonLink to="/customer-receivables/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Alacak Kaydı
          </ButtonLink>
        }
      />

      <Alert tone="info" className="mb-4">
        {RECEIVABLE_NATURE_NOTE}
      </Alert>

      <CollapsibleListFilters
        activeFilterCount={activeFilterCount}
        activeSummary="Aktif filtreler sonuçları daraltıyor."
        fieldsClassName="grid gap-4 sm:grid-cols-2 lg:grid-cols-4"
      >
          <Input
            type="search"
            label="Ara"
            placeholder="Alacak numarası veya açıklama"
            value={search}
            className="sm:col-span-2"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />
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
            label="Proje"
            value={projectId}
            onChange={(event) => replaceFilter(() => setProjectId(event.target.value))}
          >
            <option value="">Tüm Projeler</option>
            {projects.data?.items.map((project) => (
              <option key={project.id} value={project.id}>
                {project.code} · {project.name}
              </option>
            ))}
          </Select>
          <Select
            label="Durum"
            value={status}
            onChange={(event) =>
              replaceFilter(() => setStatus(event.target.value as ReceivableStatus | ''))
            }
          >
            <option value="">Tüm Durumlar</option>
            {RECEIVABLE_STATUSES.map((value) => (
              <option key={value} value={value}>
                {RECEIVABLE_STATUS_LABELS[value]}
              </option>
            ))}
          </Select>
          <Input
            type="date"
            label="Alacak tarihi (başlangıç)"
            value={fromDate}
            onChange={(event) => replaceFilter(() => setFromDate(event.target.value))}
          />
          <Input
            type="date"
            label="Alacak tarihi (bitiş)"
            value={toDate}
            onChange={(event) => replaceFilter(() => setToDate(event.target.value))}
          />
          <Input
            type="date"
            label="Vade tarihi (başlangıç)"
            value={dueFromDate}
            onChange={(event) => replaceFilter(() => setDueFromDate(event.target.value))}
          />
          <Input
            type="date"
            label="Vade tarihi (bitiş)"
            value={dueToDate}
            onChange={(event) => replaceFilter(() => setDueToDate(event.target.value))}
          />
      </CollapsibleListFilters>

      {receivables.isPending && <LoadingBlock label="Müşteri alacakları yükleniyor…" rows={6} />}
      {receivables.isError && (
        <Alert tone="danger" title="Alacaklar yüklenemedi">
          {toFinanceErrorMessage(receivables.error)}
        </Alert>
      )}
      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {receivables.isSuccess &&
        (receivables.data.items.length === 0 ? (
          <EmptyState
            icon={HandCoins}
            title="Alacak bulunamadı"
            description="Bu filtreye uyan müşteri alacağı yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Alacak Kaydı düğmesiyle yeni bir alacak oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[64rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Alacak Numarası
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tarih
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Vade Tarihi
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Müşteri
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Proje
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
                  {receivables.data.items.map((receivable) => (
                    <tr key={receivable.id} className="border-b border-border hover:bg-neutral-25">
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          className="text-accent-700 hover:underline"
                          to={`/customer-receivables/${receivable.id}`}
                        >
                          {receivable.receivableNumber}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{formatListDate(receivable.receivableDate)}</td>
                      <td className="px-4 py-2.5">{formatListDate(receivable.dueDate)}</td>
                      <td className="px-4 py-2.5">{receivable.customerDisplayName ?? '—'}</td>
                      <td className="px-4 py-2.5">
                        {receivable.projectId === null ? (
                          '—'
                        ) : (
                          <Link
                            className="text-accent-700 hover:underline"
                            to={`/projects/${receivable.projectId}`}
                          >
                            {receivable.projectCode ?? receivable.projectId}
                          </Link>
                        )}
                      </td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(receivable.amount)}
                      </td>
                      <td className="px-4 py-2.5">
                        <StatusBadge status={receivable.status} />
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${receivable.receivableNumber} işlemleri`}>
                          <ActionMenuItem to={`/customer-receivables/${receivable.id}`}>
                            İncele
                          </ActionMenuItem>
                          {receivable.status === 'Draft' && (
                            <>
                              <ActionMenuItem to={`/customer-receivables/${receivable.id}/edit`}>
                                Düzenle
                              </ActionMenuItem>
                              <ActionMenuItem
                                onSelect={() => openConfirm({ kind: 'post', receivable })}
                              >
                                Kesinleştir
                              </ActionMenuItem>
                            </>
                          )}
                          {isCollectible(receivable) && (
                            <>
                              <ActionMenuItem
                                to={`/customer-collections/new?receivableId=${receivable.id}`}
                              >
                                Tahsilat Kaydet
                              </ActionMenuItem>
                              <ActionMenuItem
                                destructive
                                onSelect={() => openConfirm({ kind: 'reverse', receivable })}
                              >
                                Ters Çevir
                              </ActionMenuItem>
                            </>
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
      {receivables.isSuccess && (
        <Pager
          page={receivables.data.page}
          pageSize={receivables.data.pageSize}
          totalCount={receivables.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={pendingConfirm?.kind === 'post'}
        title={`${pendingConfirm?.receivable.receivableNumber ?? ''} kesinleştirilsin mi?`}
        description={<p>{RECEIVABLE_POST_CONFIRMATION}</p>}
        confirmLabel="Alacağı Kesinleştir"
        pendingLabel="Kesinleştiriliyor…"
        pending={post.isPending}
        error={pendingConfirm?.kind === 'post' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'post' && !post.isPending) {
            setDialogError(null);
            post.mutate(pendingConfirm.receivable.id);
          }
        }}
      />
      <ConfirmDialog
        open={pendingConfirm?.kind === 'reverse'}
        title={`${pendingConfirm?.receivable.receivableNumber ?? ''} ters çevrilsin mi?`}
        description={<p>{RECEIVABLE_REVERSE_CONFIRMATION}</p>}
        confirmLabel="Alacağı Ters Çevir"
        pendingLabel="Ters çevriliyor…"
        pending={reverse.isPending}
        tone="destructive"
        error={pendingConfirm?.kind === 'reverse' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'reverse' && !reverse.isPending) {
            setDialogError(null);
            reverse.mutate(pendingConfirm.receivable.id);
          }
        }}
      />
    </section>
  );
}
