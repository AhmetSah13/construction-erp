import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { Badge, StatusBadge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { toExpenseActionMessage } from './expenseActionMessage';
import {
  getExpense,
  getExpenseSettlementSummary,
  postExpense,
  reverseExpense,
} from './expensesApi';
import { formatTry } from './money';
import { listSupplierPayments, PAYMENT_STATUS_LABELS } from './supplierPaymentsApi';

type ConfirmKind = 'post' | 'reverse' | null;

export default function ExpenseDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [actionError, setActionError] = useState<string | null>(null);
  const [confirmKind, setConfirmKind] = useState<ConfirmKind>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const expense = useQuery({
    queryKey: ['expense', id],
    queryFn: () => getExpense(id!),
    enabled: id !== undefined,
  });

  const settlement = useQuery({
    queryKey: ['expense-settlement', id],
    queryFn: () => getExpenseSettlementSummary(id!),
    enabled: id !== undefined && expense.data?.status === 'Posted',
    staleTime: 0,
  });

  const relatedPayments = useQuery({
    queryKey: ['payments', { expenseId: id, pageSize: 50 }],
    queryFn: () => listSupplierPayments({ expenseId: id!, pageSize: 50 }),
    enabled: id !== undefined,
    staleTime: 0,
  });

  const refresh = async () => {
    setActionError(null);
    setDialogError(null);
    setConfirmKind(null);
    await queryClient.invalidateQueries({ queryKey: ['expense', id] });
    await queryClient.invalidateQueries({ queryKey: ['expenses'] });
    await queryClient.invalidateQueries({ queryKey: ['expense-settlement', id] });
    await queryClient.invalidateQueries({ queryKey: ['payments'] });
  };

  const post = useMutation({
    mutationFn: () => postExpense(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toExpenseActionMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: () => reverseExpense(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toExpenseActionMessage(error)),
  });

  if (expense.isPending) {
    return <LoadingBlock label="Gider yükleniyor…" rows={5} />;
  }

  if (expense.isError) {
    return (
      <Alert tone="danger" title="Gider yüklenemedi">
        {toMessage(expense.error)}
      </Alert>
    );
  }

  const data = expense.data;
  const canEdit = data.status === 'Draft';
  const canPost = data.status === 'Draft';
  const canReverse = data.status === 'Posted' && data.reversalOfExpenseId === null;
  const canRecordPayment = data.status === 'Posted' && data.reversalOfExpenseId === null;
  const confirmPending = post.isPending || reverse.isPending;

  function openConfirm(kind: Exclude<ConfirmKind, null>): void {
    setActionError(null);
    setDialogError(null);
    setConfirmKind(kind);
  }

  function closeConfirm(): void {
    if (!confirmPending) {
      setDialogError(null);
      setConfirmKind(null);
    }
  }

  return (
    <section>
      <PageHeader
        title={data.expenseNumber}
        description="Gider Detayı"
        actions={
          <>
            {canEdit && (
              <ButtonLink to={`/expenses/${data.id}/edit`} variant="primary">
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
            {canRecordPayment && (
              <ButtonLink to={`/payments/new?expenseId=${data.id}`} variant="outline">
                Ödeme Kaydet
              </ButtonLink>
            )}
          </>
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <StatusBadge status={data.status} />
        {data.status === 'Draft' && (
          <Badge tone="neutral">Taslak tutar henüz borç hareketi oluşturmaz</Badge>
        )}
      </div>

      {actionError !== null && (
        <Alert tone="danger" className="mb-4" title="İşlem başarısız">
          {actionError}
        </Alert>
      )}

      <Card className="mb-4">
        <CardHeader title="Gider Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Gider Numarası</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.expenseNumber}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Durum</dt>
              <dd className="mt-1">
                <StatusBadge status={data.status} />
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Tedarikçi</dt>
              <dd className="mt-1 text-sm">
                <Link
                  to={`/parties/${data.supplierPartyId}`}
                  className="text-accent-700 hover:underline"
                >
                  {data.supplierDisplayName ?? data.supplierPartyId}
                </Link>
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Proje</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {data.projectId === null ? (
                  '—'
                ) : (
                  <Link
                    to={`/projects/${data.projectId}`}
                    className="text-accent-700 hover:underline"
                  >
                    {data.projectCode ?? data.projectId}
                    {data.projectName !== null ? ` · ${data.projectName}` : ''}
                  </Link>
                )}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Gider Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.expenseDate}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Tutar</dt>
              <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                {formatTry(data.amount)}
                <span className="ml-1 text-xs font-sans text-neutral-500">{data.currency}</span>
              </dd>
            </div>
            <div className="sm:col-span-2">
              <dt className="text-xs font-medium text-neutral-500">Açıklama</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.description}</dd>
            </div>
            {data.postedAtUtc !== null && (
              <div>
                <dt className="text-xs font-medium text-neutral-500">Kesinleşme zamanı</dt>
                <dd className="mt-1 text-sm text-neutral-900">
                  {new Date(data.postedAtUtc).toLocaleString('tr-TR')}
                </dd>
              </div>
            )}
            {data.reversedAtUtc !== null && (
              <div>
                <dt className="text-xs font-medium text-neutral-500">Ters çevirme zamanı</dt>
                <dd className="mt-1 text-sm text-neutral-900">
                  {new Date(data.reversedAtUtc).toLocaleString('tr-TR')}
                </dd>
              </div>
            )}
          </dl>
        </CardBody>
      </Card>

      {data.status === 'Posted' && (
        <section className="settlement-panel finance-panel mb-4" aria-label="Ödeme Özeti">
          <Card>
            <CardHeader
              title="Ödeme Özeti"
              description="Özet, sunucunun settlement-summary yanıtından gelir; React tarafında hesaplanmaz."
            />
            <CardBody>
              <p className="mb-4 text-sm text-neutral-600">
                Ödemeler tedarikçi borcunu azaltır; giderin proje maliyetini değiştirmez.
              </p>

              {settlement.isPending && <LoadingBlock label="Ödeme özeti yükleniyor…" rows={3} />}
              {settlement.isError && (
                <Alert tone="danger" title="Özet yüklenemedi">
                  {toMessage(settlement.error)}
                </Alert>
              )}

              {settlement.isSuccess && (
                <>
                  <dl className="grid gap-3 sm:grid-cols-3">
                    <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                      <dt className="text-xs font-medium text-neutral-500">Gider Tutarı</dt>
                      <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                        {formatTry(settlement.data.expenseAmount)}
                      </dd>
                    </div>
                    <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                      <dt className="text-xs font-medium text-neutral-500">Ödenen Tutar</dt>
                      <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                        {formatTry(settlement.data.postedPaymentAmount)}
                      </dd>
                    </div>
                    <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                      <dt className="text-xs font-medium text-neutral-500">Kalan Borç</dt>
                      <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                        {formatTry(settlement.data.remainingAmount)}
                      </dd>
                    </div>
                  </dl>

                  <div className="mt-3">
                    {settlement.data.isFullySettled ? (
                      <Badge tone="success">Tamamen Ödendi</Badge>
                    ) : (
                      <Badge tone="warning">Kısmen veya henüz ödenmedi</Badge>
                    )}
                  </div>
                </>
              )}
            </CardBody>
          </Card>
        </section>
      )}

      <Card className="mb-4">
        <CardHeader title="İlgili Tedarikçi Ödemeleri" />
        <CardBody>
          {relatedPayments.isPending && <LoadingBlock label="Ödemeler yükleniyor…" rows={3} />}
          {relatedPayments.isError && (
            <Alert tone="danger" title="Ödemeler yüklenemedi">
              {toMessage(relatedPayments.error)}
            </Alert>
          )}

          {relatedPayments.isSuccess &&
            (relatedPayments.data.items.length === 0 ? (
              <EmptyState
                title="Ödeme yok"
                description="Bu gider için henüz tedarikçi ödemesi kaydedilmedi. Üstteki Ödeme Kaydet ile yeni bir ödeme başlatabilirsiniz."
              />
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full min-w-[40rem] border-collapse text-left text-sm">
                  <thead>
                    <tr className="border-b border-border text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                      <th scope="col" className="py-2 pr-3">
                        Ödeme Numarası
                      </th>
                      <th scope="col" className="py-2 pr-3">
                        Tarih
                      </th>
                      <th scope="col" className="py-2 pr-3">
                        Finansal Hesap
                      </th>
                      <th scope="col" className="py-2 pr-3 text-right">
                        Tutar
                      </th>
                      <th scope="col" className="py-2">
                        Durum
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {relatedPayments.data.items.map((payment) => (
                      <tr key={payment.id} className="border-b border-border">
                        <th scope="row" className="py-2 pr-3 font-medium">
                          <Link
                            to={`/payments/${payment.id}`}
                            className="text-accent-700 hover:underline"
                          >
                            {payment.paymentNumber}
                          </Link>
                        </th>
                        <td className="py-2 pr-3">{payment.paymentDate}</td>
                        <td className="py-2 pr-3">{payment.financialAccountCode ?? '—'}</td>
                        <td className="py-2 pr-3 text-right font-mono tabular-nums">
                          {formatTry(payment.amount)}
                        </td>
                        <td className="py-2">
                          <StatusBadge status={payment.status} />
                          <span className="sr-only">{PAYMENT_STATUS_LABELS[payment.status]}</span>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            ))}
        </CardBody>
      </Card>

      <p>
        <Link to="/expenses" className="text-sm text-accent-700 hover:underline">
          Giderlere dön
        </Link>
      </p>

      <ConfirmDialog
        open={confirmKind === 'post'}
        title={`${data.expenseNumber} kesinleştirilsin mi?`}
        description={
          <p>
            Bu gider kesinleştirilecek ve tedarikçiye borç hareketi oluşturulacak. Kesinleşen gider
            doğrudan düzenlenemez.
          </p>
        }
        confirmLabel="Gideri Kesinleştir"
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
        title={`${data.expenseNumber} ters çevrilsin mi?`}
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
