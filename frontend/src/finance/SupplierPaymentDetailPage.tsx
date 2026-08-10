import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { Badge, StatusBadge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { LoadingBlock } from '../ui/Feedback';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import { getExpense } from './expensesApi';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { formatTry } from './money';
import {
  getSupplierPayment,
  paymentTargetLabel,
  postSupplierPayment,
  reverseSupplierPayment,
  type SupplierPayment,
} from './supplierPaymentsApi';

type ConfirmKind = 'post' | 'reverse' | null;

export default function SupplierPaymentDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [confirmKind, setConfirmKind] = useState<ConfirmKind>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const payment = useQuery({
    queryKey: ['payment', id],
    queryFn: () => getSupplierPayment(id!),
    enabled: id !== undefined,
  });

  /**
   * What this payment actually paid for, in the reader's terms.
   *
   * The payment itself only knows an expense id, and an expense raised by a
   * delivery is not something a purchasing user has any word for. The expense
   * carries `sourceType` / `sourceDocumentId`, so the goods receipt behind it is
   * read from an authoritative id rather than guessed from the description.
   */
  const settledExpense = useQuery({
    queryKey: ['expense', payment.data?.expenseId],
    queryFn: () => getExpense(payment.data!.expenseId!),
    enabled: payment.data?.expenseId != null,
  });

  // Only the settlement summary of the target this payment actually has is
  // invalidated; the other id is null and would key nothing.
  const refresh = async (updated: SupplierPayment) => {
    setDialogError(null);
    setConfirmKind(null);
    await queryClient.invalidateQueries({ queryKey: ['payment', id] });
    await queryClient.invalidateQueries({ queryKey: ['payments'] });

    if (updated.expenseId !== null) {
      await queryClient.invalidateQueries({ queryKey: ['expense', updated.expenseId] });
      await queryClient.invalidateQueries({ queryKey: ['expense-settlement', updated.expenseId] });
    }

    if (updated.supplierOpeningEntryId !== null) {
      await queryClient.invalidateQueries({
        queryKey: ['opening-entry', updated.supplierOpeningEntryId],
      });
      await queryClient.invalidateQueries({
        queryKey: ['opening-entry-settlement', updated.supplierOpeningEntryId],
      });
    }

    await queryClient.invalidateQueries({
      queryKey: ['financial-account-summary', updated.financialAccountId],
    });
    await queryClient.invalidateQueries({
      queryKey: ['financial-account-movements', updated.financialAccountId],
    });
  };

  const post = useMutation({
    mutationFn: () => postSupplierPayment(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });
  const reverse = useMutation({
    mutationFn: () => reverseSupplierPayment(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });

  if (payment.isPending) return <LoadingBlock label="Ödeme yükleniyor…" rows={5} />;
  if (payment.isError)
    return <PageError title="Ödeme yüklenemedi">{toFinanceErrorMessage(payment.error)}</PageError>;

  const data = payment.data;
  const canEdit = data.status === 'Draft';
  const canPost = data.status === 'Draft';
  const canReverse = data.status === 'Posted' && data.reversalOfPaymentId === null;
  const pending = post.isPending || reverse.isPending;
  // The goods receipt this payment settled, or `null` for a manually entered
  // expense and while the expense is still loading.
  const purchase =
    settledExpense.data?.sourceType === 'PurchaseReceipt'
      ? settledExpense.data.sourceDocumentId
      : null;

  function openConfirm(kind: Exclude<ConfirmKind, null>): void {
    setDialogError(null);
    setConfirmKind(kind);
  }

  function closeConfirm(): void {
    if (!pending) {
      setDialogError(null);
      setConfirmKind(null);
    }
  }

  return (
    <section>
      <PageHeader
        title={data.paymentNumber}
        description="Ödeme Detayı"
        actions={
          <>
            {canEdit && (
              <ButtonLink to={`/payments/${data.id}/edit`} variant="outline">
                Düzenle
              </ButtonLink>
            )}
            {canPost && (
              <Button variant="primary" onClick={() => openConfirm('post')}>
                Kesinleştir
              </Button>
            )}
            {canReverse && (
              <Button variant="destructive" onClick={() => openConfirm('reverse')}>
                Ters Çevir
              </Button>
            )}
          </>
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <StatusBadge status={data.status} />
        {data.status === 'Draft' && (
          <Badge tone="neutral">Taslak ödeme henüz borcu veya hesap hareketlerini etkilemez</Badge>
        )}
      </div>

      <Card className="mb-4">
        <CardHeader title="Ödeme Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Ödeme Numarası</dt>
              <dd className="mt-1 text-sm">{data.paymentNumber}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Durum</dt>
              <dd className="mt-1">
                <StatusBadge status={data.status} />
              </dd>
            </div>
            {/* Which payable this settles, read from the authoritative id. */}
            <div>
              <dt className="text-xs font-medium text-neutral-500">Ödeme Türü</dt>
              <dd className="mt-1 text-sm">{paymentTargetLabel(data)}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Kapatılan Borç</dt>
              <dd className="mt-1 text-sm">
                {data.supplierOpeningEntryId !== null ? (
                  <Link
                    className="text-accent-700 hover:underline"
                    to={`/opening-entries/${data.supplierOpeningEntryId}`}
                  >
                    {data.supplierOpeningNumber ?? data.supplierOpeningEntryId}
                  </Link>
                ) : purchase !== null ? (
                  <Link
                    className="text-accent-700 hover:underline"
                    to={`/inventory/goods-receipts/${purchase}`}
                  >
                    Mal girişi
                  </Link>
                ) : data.expenseId !== null ? (
                  <Link
                    className="text-accent-700 hover:underline"
                    to={`/expenses/${data.expenseId}`}
                  >
                    {data.expenseNumber ?? data.expenseId}
                  </Link>
                ) : (
                  '—'
                )}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Tedarikçi</dt>
              <dd className="mt-1 text-sm">
                <Link
                  className="text-accent-700 hover:underline"
                  to={`/parties/${data.supplierPartyId}`}
                >
                  {data.supplierDisplayName ?? data.supplierPartyId}
                </Link>
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Finansal Hesap</dt>
              <dd className="mt-1 text-sm">
                <Link
                  className="text-accent-700 hover:underline"
                  to={`/financial-accounts/${data.financialAccountId}`}
                >
                  {data.financialAccountCode ?? data.financialAccountId}
                </Link>
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Ödeme Tarihi</dt>
              <dd className="mt-1 text-sm">{data.paymentDate}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Tutar</dt>
              <dd className="mt-1 font-mono text-sm tabular-nums">
                {formatTry(data.amount)}{' '}
                <span className="font-sans text-xs text-neutral-500">{data.currency}</span>
              </dd>
            </div>
            <div className="sm:col-span-2">
              <dt className="text-xs font-medium text-neutral-500">Açıklama</dt>
              <dd className="mt-1 text-sm">{data.description ?? '—'}</dd>
            </div>
            {data.postedAtUtc !== null && (
              <div>
                <dt className="text-xs font-medium text-neutral-500">Kesinleşme zamanı</dt>
                <dd className="mt-1 text-sm">
                  {new Date(data.postedAtUtc).toLocaleString('tr-TR')}
                </dd>
              </div>
            )}
            {data.reversedAtUtc !== null && (
              <div>
                <dt className="text-xs font-medium text-neutral-500">Ters çevirme zamanı</dt>
                <dd className="mt-1 text-sm">
                  {new Date(data.reversedAtUtc).toLocaleString('tr-TR')}
                </dd>
              </div>
            )}
          </dl>
        </CardBody>
      </Card>

      <nav className="flex flex-wrap gap-x-4 gap-y-2 text-sm" aria-label="İlgili kayıtlar">
        {data.supplierOpeningEntryId !== null ? (
          <Link
            className="text-accent-700 hover:underline"
            to={`/opening-entries/${data.supplierOpeningEntryId}`}
          >
            İlgili açılış kaydına git
          </Link>
        ) : purchase !== null ? (
          <Link
            className="text-accent-700 hover:underline"
            to={`/inventory/goods-receipts/${purchase}`}
          >
            İlgili mal girişine git
          </Link>
        ) : (
          data.expenseId !== null && (
            <Link className="text-accent-700 hover:underline" to={`/expenses/${data.expenseId}`}>
              İlgili gidere git
            </Link>
          )
        )}
        <Link className="text-accent-700 hover:underline" to={`/parties/${data.supplierPartyId}`}>
          İlgili tedarikçiye git
        </Link>
        <Link
          className="text-accent-700 hover:underline"
          to={`/financial-accounts/${data.financialAccountId}`}
        >
          İlgili finansal hesaba git
        </Link>
      </nav>

      <ConfirmDialog
        open={confirmKind === 'post'}
        title={`${data.paymentNumber} kesinleştirilsin mi?`}
        description={
          <p>
            Bu ödeme kesinleştirilecek. Tedarikçi borcu azalacak ve seçilen finansal hesap üzerinde
            çıkış hareketi oluşacaktır. Kesinleşen ödeme doğrudan düzenlenemez.
          </p>
        }
        confirmLabel="Ödemeyi Kesinleştir"
        pendingLabel="Kesinleştiriliyor…"
        pending={post.isPending}
        error={confirmKind === 'post' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (!post.isPending) {
            setDialogError(null);
            post.mutate();
          }
        }}
      />
      <ConfirmDialog
        open={confirmKind === 'reverse'}
        title={`${data.paymentNumber} ters çevrilsin mi?`}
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
        error={confirmKind === 'reverse' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (!reverse.isPending) {
            setDialogError(null);
            reverse.mutate();
          }
        }}
      />
    </section>
  );
}
