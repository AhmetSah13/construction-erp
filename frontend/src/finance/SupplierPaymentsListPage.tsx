import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CreditCard, Plus } from 'lucide-react';
import { useMemo, useState } from 'react';
import { Link, useLocation } from 'react-router-dom';

import { fromHere } from '../app/backTarget';
import { useUrlFilters } from '../app/urlFilters';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { listGoodsReceipts } from '../inventory/goodsReceiptsApi';
import { listParties } from '../parties/partiesApi';
import { SUPPLIER_PAYMENT_HELP } from '../purchasing/purchasingCopy';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { expensePartyOptionLabel, mergeAssignableExpenseParties } from './expenseAssignableParties';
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
  // Search, filters and page live in the address bar, so a payment opened from
  // here returns to the list as the reader left it — and the Satın Alma
  // workspace can link straight at "kesinleştirilmemiş ödemeler".
  const { filters, setFilters, pushFilters } = useUrlFilters([
    'q',
    'tedarikci',
    'hesap',
    'durum',
    'baslangic',
    'bitis',
    'sayfa',
  ]);

  const search = filters.q;
  const supplierPartyId = filters.tedarikci;
  const financialAccountId = filters.hesap;
  const status = filters.durum as PaymentStatus | '';
  const fromDate = filters.baslangic;
  const toDate = filters.bitis;
  const page = Number.parseInt(filters.sayfa, 10) || 1;

  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const params: SupplierPaymentListParams = {
    search,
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
  /**
   * Which purchase each payment closed, in the reader's terms.
   *
   * A payment only carries an expense id, and "EXP-20260810-0831F8933345 · Gider
   * ödemesi" tells somebody who buys cement precisely nothing. A goods receipt
   * publishes the `expenseId` it raised, so one extra list request is enough to
   * name the delivery instead — matched on the authoritative id, never on the
   * reference number's prefix.
   *
   * Bounded at 200 receipts: past that, older rows simply fall back to the
   * expense link, which is exactly what they showed before. A wrong label is
   * impossible either way; only the friendlier one can be missing.
   */
  const receipts = useQuery({
    queryKey: ['goods-receipts', { pageSize: 200 }],
    queryFn: () => listGoodsReceipts({ pageSize: 200 }),
  });

  const receiptByExpenseId = useMemo(() => {
    const byExpense = new Map<string, { readonly id: string; readonly number: string }>();

    for (const receipt of receipts.data?.items ?? []) {
      if (receipt.expenseId !== null) {
        byExpense.set(receipt.expenseId, { id: receipt.id, number: receipt.receiptNumber });
      }
    }

    return byExpense;
  }, [receipts.data?.items]);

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

  // Narrowing the list always returns to its first page.
  function replaceFilter(next: Record<string, string>): void {
    setFilters({ ...next, sayfa: '' });
  }

  const setPage = (next: number) => pushFilters({ sayfa: next === 1 ? '' : String(next) });

  const { pathname, search: queryString } = useLocation();
  const origin = fromHere({ to: `${pathname}${queryString}`, label: 'Tedarikçi Ödemelerine dön' });

  function openConfirm(next: PendingConfirm): void {
    setDialogError(null);
    setPendingConfirm(next);
  }

  const pending = post.isPending || reverse.isPending;

  /** The goods receipt this payment settled, when the map above knows it. */
  function purchaseFor(payment: SupplierPayment) {
    return payment.expenseId === null ? undefined : receiptByExpenseId.get(payment.expenseId);
  }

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
        description={`${SUPPLIER_PAYMENT_HELP} Her ödeme tek bir mal girişinin veya açılış borcunun kalanını kapatır.`}
        actions={
          <ButtonLink to="/payments/new" variant="primary" {...origin}>
            <Plus className="size-4" aria-hidden="true" />
            Yeni Ödeme
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader
          title="Filtreler"
          description="Numara, tedarikçi, kasa/banka hesabı, durum veya tarihe göre daraltın."
        />
        <CardBody className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          <Input
            type="search"
            label="Ara"
            placeholder="Ödeme numarası veya açıklama"
            value={search}
            onChange={(event) => replaceFilter({ q: event.target.value })}
          />
          <Select
            label="Tedarikçi"
            value={supplierPartyId}
            onChange={(event) => replaceFilter({ tedarikci: event.target.value })}
          >
            <option value="">Tüm Tedarikçiler</option>
            {assignableParties.map((party) => (
              <option key={party.id} value={party.id}>
                {expensePartyOptionLabel(party)}
              </option>
            ))}
          </Select>
          <Select
            label="Ödemenin çıktığı hesap"
            value={financialAccountId}
            onChange={(event) => replaceFilter({ hesap: event.target.value })}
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
            onChange={(event) => replaceFilter({ durum: event.target.value })}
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
            onChange={(event) => replaceFilter({ baslangic: event.target.value })}
          />
          <Input
            type="date"
            label="Bitiş tarihi"
            value={toDate}
            onChange={(event) => replaceFilter({ bitis: event.target.value })}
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
                    <th className="px-4 py-2.5">Kapatılan Borç</th>
                    <th className="px-4 py-2.5">Çıkan Hesap</th>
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
                          {...origin}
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
                        ) : purchaseFor(payment) !== undefined ? (
                          <>
                            <Link
                              className="text-accent-700 hover:underline"
                              to={`/inventory/goods-receipts/${purchaseFor(payment)!.id}`}
                            >
                              {purchaseFor(payment)!.number}
                            </Link>
                            <div className="text-xs text-neutral-500">Mal girişi ödemesi</div>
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
                          <ActionMenuItem to={`/payments/${payment.id}`} {...origin}>
                            İncele
                          </ActionMenuItem>
                          {payment.status === 'Draft' && (
                            <>
                              <ActionMenuItem to={`/payments/${payment.id}/edit`} {...origin}>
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
