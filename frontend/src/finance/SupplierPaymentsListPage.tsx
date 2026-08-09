import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CreditCard, Plus } from 'lucide-react';
import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';

import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { listParties } from '../parties/partiesApi';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { expensePartyOptionLabel, mergeAssignableExpenseParties } from './expenseAssignableParties';
import { listExpenses } from './expensesApi';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { listFinancialAccounts } from './financialAccountsApi';
import { formatTry } from './money';
import {
  listSupplierPayments,
  paymentTargetLabel,
  PAYMENT_STATUS_LABELS,
  PAYMENT_STATUSES,
  postSupplierPayment,
  reverseSupplierPayment,
  type PaymentStatus,
  type SupplierPayment,
  type SupplierPaymentListParams,
} from './supplierPaymentsApi';

type PendingConfirm =
  | { readonly kind: 'post'; readonly payment: SupplierPayment }
  | { readonly kind: 'reverse'; readonly payment: SupplierPayment }
  | null;

export default function SupplierPaymentsListPage() {
  const queryClient = useQueryClient();
  const [search, setSearch] = useState('');
  const [expenseId, setExpenseId] = useState('');
  const [supplierPartyId, setSupplierPartyId] = useState('');
  const [financialAccountId, setFinancialAccountId] = useState('');
  const [status, setStatus] = useState<PaymentStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const params: SupplierPaymentListParams = {
    search,
    expenseId,
    supplierPartyId,
    financialAccountId,
    status,
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const payments = useQuery({
    queryKey: ['payments', params],
    queryFn: () => listSupplierPayments(params),
  });
  const expenses = useQuery({
    queryKey: ['expenses', { pageSize: 200 }],
    queryFn: () => listExpenses({ pageSize: 200 }),
  });
  const suppliers = useQuery({
    queryKey: ['parties', { role: 'Supplier', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Supplier', pageSize: 200 }),
  });
  const subcontractors = useQuery({
    queryKey: ['parties', { role: 'Subcontractor', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Subcontractor', pageSize: 200 }),
  });
  const accounts = useQuery({
    queryKey: ['financial-accounts', { pageSize: 200, includeArchived: true }],
    queryFn: () => listFinancialAccounts({ pageSize: 200, includeArchived: true }),
  });
  const assignableParties = useMemo(
    () => mergeAssignableExpenseParties(suppliers.data?.items, subcontractors.data?.items),
    [suppliers.data?.items, subcontractors.data?.items],
  );

  const refresh = async () => {
    setDialogError(null);
    setPendingConfirm(null);
    await queryClient.invalidateQueries({ queryKey: ['payments'] });
    await queryClient.invalidateQueries({ queryKey: ['expense-settlement'] });
    await queryClient.invalidateQueries({ queryKey: ['financial-account'] });
  };
  const post = useMutation({
    mutationFn: postSupplierPayment,
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });
  const reverse = useMutation({
    mutationFn: reverseSupplierPayment,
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

  return (
    <section>
      <PageHeader
        title="Tedarikçi Ödemeleri"
        description="Tedarikçi borçlarına yapılan ödemeleri oluşturun, kesinleştirin ve izleyin."
        actions={
          <ButtonLink to="/payments/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Ödeme
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader
          title="Filtreler"
          description="Numara, gider, tedarikçi, hesap, durum veya tarihe göre daraltın."
        />
        <CardBody className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <Input
            type="search"
            label="Ara"
            placeholder="Ödeme numarası veya açıklama"
            value={search}
            className="sm:col-span-2"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />
          <Select
            label="Gider"
            value={expenseId}
            onChange={(event) => replaceFilter(() => setExpenseId(event.target.value))}
          >
            <option value="">Tüm Giderler</option>
            {expenses.data?.items.map((expense) => (
              <option key={expense.id} value={expense.id}>
                {expense.expenseNumber}
              </option>
            ))}
          </Select>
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
            label="Finansal Hesap"
            value={financialAccountId}
            onChange={(event) => replaceFilter(() => setFinancialAccountId(event.target.value))}
          >
            <option value="">Tüm Hesaplar</option>
            {accounts.data?.items.map((account) => (
              <option key={account.id} value={account.id}>
                {account.code} · {account.name}
              </option>
            ))}
          </Select>
          <Select
            label="Durum"
            value={status}
            onChange={(event) =>
              replaceFilter(() => setStatus(event.target.value as PaymentStatus | ''))
            }
          >
            <option value="">Tüm Durumlar</option>
            {PAYMENT_STATUSES.map((value) => (
              <option key={value} value={value}>
                {PAYMENT_STATUS_LABELS[value]}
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
        </CardBody>
      </Card>

      {payments.isPending && <LoadingBlock label="Tedarikçi ödemeleri yükleniyor…" rows={6} />}
      {payments.isError && (
        <Alert tone="danger" title="Ödemeler yüklenemedi">
          {toFinanceErrorMessage(payments.error)}
        </Alert>
      )}
      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {payments.isSuccess &&
        (payments.data.items.length === 0 ? (
          <EmptyState
            icon={CreditCard}
            title="Ödeme bulunamadı"
            description="Bu filtreye uyan tedarikçi ödemesi yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Ödeme düğmesiyle yeni bir ödeme oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[64rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th className="px-4 py-2.5">Ödeme Numarası</th>
                    <th className="px-4 py-2.5">Tarih</th>
                    <th className="px-4 py-2.5">Tedarikçi</th>
                    <th className="px-4 py-2.5">Kapatılan Kayıt</th>
                    <th className="px-4 py-2.5">Finansal Hesap</th>
                    <th className="px-4 py-2.5 text-right">Tutar</th>
                    <th className="px-4 py-2.5">Durum</th>
                    <th className="px-4 py-2.5 text-right">İşlemler</th>
                  </tr>
                </thead>
                <tbody>
                  {payments.data.items.map((payment) => (
                    <tr key={payment.id} className="border-b border-border hover:bg-neutral-25">
                      <th className="px-4 py-2.5 font-medium">
                        <Link
                          className="text-accent-700 hover:underline"
                          to={`/payments/${payment.id}`}
                        >
                          {payment.paymentNumber}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{payment.paymentDate}</td>
                      <td className="px-4 py-2.5">{payment.supplierDisplayName ?? '—'}</td>
                      {/* The target is read from the authoritative id, never from the
                          reference number's prefix. */}
                      <td className="px-4 py-2.5">
                        {payment.supplierOpeningEntryId !== null ? (
                          <>
                            <Link
                              className="text-accent-700 hover:underline"
                              to={`/opening-entries/${payment.supplierOpeningEntryId}`}
                            >
                              {payment.supplierOpeningNumber ?? payment.supplierOpeningEntryId}
                            </Link>
                            <div className="text-xs text-neutral-500">
                              {paymentTargetLabel(payment)}
                            </div>
                          </>
                        ) : payment.expenseId !== null ? (
                          <>
                            <Link
                              className="text-accent-700 hover:underline"
                              to={`/expenses/${payment.expenseId}`}
                            >
                              {payment.expenseNumber ?? payment.expenseId}
                            </Link>
                            <div className="text-xs text-neutral-500">
                              {paymentTargetLabel(payment)}
                            </div>
                          </>
                        ) : (
                          '—'
                        )}
                      </td>
                      <td className="px-4 py-2.5">{payment.financialAccountCode ?? '—'}</td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(payment.amount)}
                      </td>
                      <td className="px-4 py-2.5">
                        <StatusBadge status={payment.status} />
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${payment.paymentNumber} işlemleri`}>
                          <ActionMenuItem to={`/payments/${payment.id}`}>İncele</ActionMenuItem>
                          {payment.status === 'Draft' && (
                            <>
                              <ActionMenuItem to={`/payments/${payment.id}/edit`}>
                                Düzenle
                              </ActionMenuItem>
                              <ActionMenuItem
                                onSelect={() => openConfirm({ kind: 'post', payment })}
                              >
                                Kesinleştir
                              </ActionMenuItem>
                            </>
                          )}
                          {payment.status === 'Posted' && payment.reversalOfPaymentId === null && (
                            <ActionMenuItem
                              destructive
                              onSelect={() => openConfirm({ kind: 'reverse', payment })}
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
      {payments.isSuccess && (
        <Pager
          page={payments.data.page}
          pageSize={payments.data.pageSize}
          totalCount={payments.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={pendingConfirm?.kind === 'post'}
        title={`${pendingConfirm?.payment.paymentNumber ?? ''} kesinleştirilsin mi?`}
        description={
          <p>
            Bu ödeme kesinleştirilecek. Tedarikçi borcu azalacak ve seçilen finansal hesap üzerinde
            çıkış hareketi oluşacaktır. Kesinleşen ödeme doğrudan düzenlenemez.
          </p>
        }
        confirmLabel="Ödemeyi Kesinleştir"
        pendingLabel="Kesinleştiriliyor…"
        pending={post.isPending}
        error={pendingConfirm?.kind === 'post' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'post' && !post.isPending) {
            setDialogError(null);
            post.mutate(pendingConfirm.payment.id);
          }
        }}
      />
      <ConfirmDialog
        open={pendingConfirm?.kind === 'reverse'}
        title={`${pendingConfirm?.payment.paymentNumber ?? ''} ters çevrilsin mi?`}
        description={
          <p>
            Bu ödeme için eşit tutarda ters kayıt oluşturulacak. Tedarikçi borcu yeniden artacak ve
            finansal geçmiş korunacaktır.
          </p>
        }
        confirmLabel="Ödemeyi Ters Çevir"
        pendingLabel="Ters çevriliyor…"
        pending={reverse.isPending}
        tone="destructive"
        error={pendingConfirm?.kind === 'reverse' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'reverse' && !reverse.isPending) {
            setDialogError(null);
            reverse.mutate(pendingConfirm.payment.id);
          }
        }}
      />
    </section>
  );
}
