import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, ReceiptText } from 'lucide-react';
import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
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
import { expensePartyOptionLabel, mergeAssignableExpenseParties } from './expenseAssignableParties';
import { toExpenseActionMessage } from './expenseActionMessage';
import {
  EXPENSE_STATUS_LABELS,
  EXPENSE_STATUSES,
  listExpenses,
  postExpense,
  reverseExpense,
  type Expense,
  type ExpenseListParams,
  type ExpenseStatus,
} from './expensesApi';
import { formatListDate, formatTry } from './money';

type PendingConfirm =
  | { readonly kind: 'post'; readonly expense: Expense }
  | { readonly kind: 'reverse'; readonly expense: Expense }
  | null;

export default function ExpensesListPage() {
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const [supplierPartyId, setSupplierPartyId] = useState('');
  const [projectId, setProjectId] = useState('');
  const [status, setStatus] = useState<ExpenseStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const [actionError, setActionError] = useState<string | null>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: ExpenseListParams = {
    search,
    supplierPartyId,
    projectId,
    status,
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const expenses = useQuery({
    queryKey: ['expenses', params],
    queryFn: () => listExpenses(params),
  });

  const suppliers = useQuery({
    queryKey: ['parties', { role: 'Supplier', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Supplier', pageSize: 200 }),
  });

  const subcontractors = useQuery({
    queryKey: ['parties', { role: 'Subcontractor', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Subcontractor', pageSize: 200 }),
  });

  const projects = useQuery({
    queryKey: ['projects', { pageSize: 200 }],
    queryFn: () => listProjects({ pageSize: 200 }),
  });

  const assignableParties = useMemo(
    () => mergeAssignableExpenseParties(suppliers.data?.items, subcontractors.data?.items),
    [suppliers.data?.items, subcontractors.data?.items],
  );

  const refreshLists = async () => {
    setActionError(null);
    setDialogError(null);
    setPendingConfirm(null);
    await queryClient.invalidateQueries({ queryKey: ['expenses'] });
  };

  const post = useMutation({
    mutationFn: (expenseId: string) => postExpense(expenseId),
    onSuccess: refreshLists,
    onError: (error: unknown) => setDialogError(toExpenseActionMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: (expenseId: string) => reverseExpense(expenseId),
    onSuccess: refreshLists,
    onError: (error: unknown) => setDialogError(toExpenseActionMessage(error)),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  function openConfirm(next: PendingConfirm): void {
    setActionError(null);
    setDialogError(null);
    setPendingConfirm(next);
  }

  const confirmPending = post.isPending || reverse.isPending;

  function closeConfirm(): void {
    if (!confirmPending) {
      setDialogError(null);
      setPendingConfirm(null);
    }
  }

  const activeFilterCount = [
    search,
    supplierPartyId,
    projectId,
    status,
    fromDate,
    toDate,
  ].filter((value) => value !== '').length;
  const hasActiveFilters = activeFilterCount > 0;

  return (
    <section>
      <PageHeader
        title="Giderler"
        description="Tedarikçi giderlerini oluşturun, kesinleştirin ve izleyin."
        actions={
          <ButtonLink to="/expenses/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Gider
          </ButtonLink>
        }
      />

      <CollapsibleListFilters
        activeFilterCount={activeFilterCount}
        activeSummary="Aktif filtreler sonuçları daraltıyor."
        fieldsClassName="grid gap-4 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-6"
      >
          <Input
            type="search"
            label="Ara"
            placeholder="Gider numarası veya açıklama"
            value={search}
            className="min-w-0 sm:col-span-2 lg:col-span-2"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />

          <Select
            label="Tedarikçi"
            value={supplierPartyId}
            onChange={(event) => replaceFilter(() => setSupplierPartyId(event.target.value))}
          >
            <option value="">Tüm Tedarikçiler</option>
            {assignableParties.map((party) => (
              <option key={party.id} value={party.id}>
                {expensePartyOptionLabel(party)}
              </option>
            ))}
          </Select>

          <Select
            label="Proje"
            value={projectId}
            onChange={(event) => replaceFilter(() => setProjectId(event.target.value))}
          >
            <option value="">Tüm Projeler</option>
            {projects.data?.items
              .filter((project) => !project.isArchived)
              .map((project) => (
                <option key={project.id} value={project.id}>
                  {project.code} · {project.name}
                </option>
              ))}
          </Select>

          <Select
            label="Durum"
            value={status}
            onChange={(event) =>
              replaceFilter(() => setStatus(event.target.value as ExpenseStatus | ''))
            }
          >
            <option value="">Tüm Durumlar</option>
            {EXPENSE_STATUSES.map((value) => (
              <option key={value} value={value}>
                {EXPENSE_STATUS_LABELS[value]}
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

      {actionError !== null && (
        <Alert tone="danger" className="mb-4" title="İşlem başarısız">
          {actionError}
        </Alert>
      )}

      {expenses.isPending && <LoadingBlock label="Giderler yükleniyor…" rows={6} />}
      {expenses.isError && (
        <Alert tone="danger" title="Giderler yüklenemedi">
          {toMessage(expenses.error)}
        </Alert>
      )}

      {/* The empty state carries no duplicate "Yeni Gider": that action already
          sits in the page header. Demo-empty means purchases live under Satın Alma. */}
      {expenses.isSuccess &&
        (expenses.data.items.length === 0 ? (
          <EmptyState
            icon={ReceiptText}
            title={hasActiveFilters ? 'Gider bulunamadı' : 'Manuel gider kaydı yok'}
            description={
              hasActiveFilters
                ? 'Bu filtreye uyan gider yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Gider düğmesiyle yeni bir gider oluşturabilirsiniz.'
                : 'Mal alımlarından oluşan borçlar Satın Alma ve Mal Girişleri üzerinden takip edilir. El ile girilen diğer giderlerinizi buradan kaydedebilirsiniz.'
            }
            action={
              hasActiveFilters ? undefined : (
                <div className="flex flex-wrap items-center justify-center gap-2">
                  <ButtonLink to="/purchasing" variant="outline">
                    Satın Alma
                  </ButtonLink>
                  <ButtonLink to="/inventory/goods-receipts" variant="outline">
                    Mal Girişleri
                  </ButtonLink>
                </div>
              )
            }
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[52rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Gider Numarası
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tarih
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tedarikçi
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
                  {expenses.data.items.map((expense) => (
                    <tr key={expense.id} className="border-b border-border hover:bg-neutral-25">
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/expenses/${expense.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {expense.expenseNumber}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{formatListDate(expense.expenseDate)}</td>
                      <td className="px-4 py-2.5">{expense.supplierDisplayName ?? '—'}</td>
                      <td className="px-4 py-2.5">{expense.projectCode ?? '—'}</td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(expense.amount)}
                      </td>
                      <td className="px-4 py-2.5">
                        <StatusBadge status={expense.status} />
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${expense.expenseNumber} işlemleri`}>
                          <ActionMenuItem to={`/expenses/${expense.id}`}>İncele</ActionMenuItem>
                          {expense.status === 'Draft' && (
                            <>
                              <ActionMenuItem to={`/expenses/${expense.id}/edit`}>
                                Düzenle
                              </ActionMenuItem>
                              <ActionMenuItem
                                onSelect={() => openConfirm({ kind: 'post', expense })}
                              >
                                Kesinleştir
                              </ActionMenuItem>
                            </>
                          )}
                          {expense.status === 'Posted' && expense.reversalOfExpenseId === null && (
                            <ActionMenuItem
                              destructive
                              onSelect={() => openConfirm({ kind: 'reverse', expense })}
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

      {expenses.isSuccess && (
        <Pager
          page={expenses.data.page}
          pageSize={expenses.data.pageSize}
          totalCount={expenses.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={pendingConfirm?.kind === 'post'}
        title={`${pendingConfirm?.expense.expenseNumber ?? ''} kesinleştirilsin mi?`}
        description={
          <p>
            Bu gider kesinleştirilecek ve tedarikçiye borç hareketi oluşturulacak. Kesinleşen gider
            doğrudan düzenlenemez.
          </p>
        }
        confirmLabel="Gideri Kesinleştir"
        pendingLabel="Kesinleştiriliyor…"
        pending={post.isPending}
        error={pendingConfirm?.kind === 'post' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'post' && !post.isPending) {
            setDialogError(null);
            post.mutate(pendingConfirm.expense.id);
          }
        }}
      />

      <ConfirmDialog
        open={pendingConfirm?.kind === 'reverse'}
        title={`${pendingConfirm?.expense.expenseNumber ?? ''} ters çevrilsin mi?`}
        description={
          <p>
            Bu gider için eşit tutarda ters kayıt oluşturulacak. Orijinal gider silinmeyecek ve
            finansal geçmiş korunacaktır.
          </p>
        }
        confirmLabel="Ters Çevir"
        pendingLabel="Ters çevriliyor…"
        pending={reverse.isPending}
        tone="destructive"
        error={pendingConfirm?.kind === 'reverse' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'reverse' && !reverse.isPending) {
            setDialogError(null);
            reverse.mutate(pendingConfirm.expense.id);
          }
        }}
      />
    </section>
  );
}
