import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { getExpenseSettlementSummary } from '../finance/expensesApi';
import { formatTry } from '../finance/money';
import { Badge, StatusBadge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import { getGoodsReceipt, postGoodsReceipt, reverseGoodsReceipt } from './goodsReceiptsApi';
import { listSupplierReturns, SUPPLIER_RETURN_STATUS_LABELS } from './supplierReturnsApi';

type ConfirmKind = 'post' | 'reverse' | null;

export default function GoodsReceiptDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [confirmKind, setConfirmKind] = useState<ConfirmKind>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const receipt = useQuery({
    queryKey: ['goods-receipt', id],
    queryFn: () => getGoodsReceipt(id!),
    enabled: id !== undefined,
  });

  const settlement = useQuery({
    queryKey: ['expense-settlement', receipt.data?.expenseId],
    queryFn: () => getExpenseSettlementSummary(receipt.data!.expenseId!),
    enabled: receipt.data?.expenseId != null && receipt.data.status === 'Posted',
    staleTime: 0,
  });

  const relatedReturns = useQuery({
    queryKey: ['supplier-returns', { goodsReceiptId: id, pageSize: 50 }],
    queryFn: () => listSupplierReturns({ goodsReceiptId: id!, pageSize: 50 }),
    enabled: id !== undefined,
    staleTime: 0,
  });

  const refresh = async () => {
    setConfirmKind(null);
    setDialogError(null);
    await queryClient.invalidateQueries({ queryKey: ['goods-receipt', id] });
    await queryClient.invalidateQueries({ queryKey: ['goods-receipts'] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    await queryClient.invalidateQueries({ queryKey: ['expense-settlement'] });
  };

  const post = useMutation({
    mutationFn: () => postGoodsReceipt(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: () => reverseGoodsReceipt(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const confirmPending = post.isPending || reverse.isPending;

  function openConfirm(kind: Exclude<ConfirmKind, null>): void {
    setDialogError(null);
    setConfirmKind(kind);
  }

  function closeConfirm(): void {
    if (!confirmPending) {
      setDialogError(null);
      setConfirmKind(null);
    }
  }

  if (receipt.isPending) {
    return <LoadingBlock label="Mal girişi yükleniyor..." rows={6} />;
  }

  if (receipt.isError) {
    return <PageError title="Mal girişi yüklenemedi">{toMessage(receipt.error)}</PageError>;
  }

  const data = receipt.data;

  return (
    <section>
      <PageHeader
        title={data.receiptNumber}
        description="Mal Girişi Detayı"
        actions={
          <>
            {data.status === 'Draft' && (
              <>
                <ButtonLink to={`/inventory/goods-receipts/${data.id}/edit`} variant="outline">
                  Düzenle
                </ButtonLink>
                <Button variant="primary" onClick={() => openConfirm('post')}>
                  Kesinleştir
                </Button>
              </>
            )}
            {data.status === 'Posted' && (
              <Button variant="destructive" onClick={() => openConfirm('reverse')}>
                Ters Çevir
              </Button>
            )}
            {data.status === 'Posted' && (
              <ButtonLink
                to={`/inventory/supplier-returns/new?goodsReceiptId=${data.id}`}
                variant="outline"
              >
                Tedarikçi İadesi Oluştur
              </ButtonLink>
            )}
          </>
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <StatusBadge status={data.status} />
        {data.status === 'Draft' && (
          <Badge tone="neutral">Taslak tutar henüz stok ve borç hareketi oluşturmaz</Badge>
        )}
      </div>

      <Card className="mb-4">
        <CardHeader title="Belge Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Tedarikçi</dt>
              <dd className="mt-1 text-sm">
                <Link
                  to={`/parties/${data.supplierPartyId}`}
                  className="text-accent-700 hover:underline"
                >
                  {data.supplierDisplayName}
                </Link>
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Depo</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {data.warehouseCode} - {data.warehouseName}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Belge Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.receiptDate}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Toplam Tutar</dt>
              <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                {formatTry(data.totalAmount)}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Fatura No</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.externalInvoiceNumber ?? '—'}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">İrsaliye No</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {data.externalDispatchNumber ?? '—'}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Sipariş Referansı</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {data.externalOrderReference ?? '—'}
              </dd>
            </div>
            {data.note !== null && data.note !== '' && (
              <div className="sm:col-span-2">
                <dt className="text-xs font-medium text-neutral-500">Açıklama</dt>
                <dd className="mt-1 text-sm text-neutral-900">{data.note}</dd>
              </div>
            )}
          </dl>
        </CardBody>
      </Card>

      <Card className="mb-4">
        <div className="overflow-x-auto">
          <table className="w-full min-w-[52rem] border-collapse text-left text-sm">
            <thead>
              <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                <th className="px-4 py-2.5" scope="col">
                  Ürün
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Miktar
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Birim Fiyat
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Satır Toplamı
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  İade Edilen
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Kalan İade Edilebilir
                </th>
              </tr>
            </thead>
            <tbody>
              {data.lines.map((line) => (
                <tr key={line.id} className="border-b border-border">
                  <td className="px-4 py-2.5">
                    {line.productCode} - {line.productName}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {line.quantity} {line.unitOfMeasureCode}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {formatTry(line.unitPrice)}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {formatTry(line.lineTotal)}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {line.alreadyReturnedQuantity} {line.unitOfMeasureCode}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {line.remainingReturnableQuantity} {line.unitOfMeasureCode}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>

      {data.status === 'Posted' && data.expenseId !== null && (
        <section className="settlement-panel finance-panel mb-4" aria-label="Ödeme Özeti">
          <Card>
            <CardHeader
              title="Ödeme Özeti"
              description="Özet, sunucunun settlement-summary yanıtından gelir; React tarafında hesaplanmaz."
              action={
                settlement.isSuccess &&
                !settlement.data.isFullySettled && (
                  <ButtonLink to={`/payments/new?expenseId=${data.expenseId}`} variant="outline">
                    Ödeme Kaydet
                  </ButtonLink>
                )
              }
            />
            <CardBody>
              {settlement.isPending && <LoadingBlock label="Ödeme özeti yükleniyor…" rows={3} />}
              {settlement.isError && (
                <Alert tone="danger" title="Özet yüklenemedi">
                  {toMessage(settlement.error)}
                </Alert>
              )}

              {settlement.isSuccess && (
                <>
                  <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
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
                      <dt className="text-xs font-medium text-neutral-500">İade Kredisi</dt>
                      <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                        {formatTry(settlement.data.supplierReturnCreditAmount)}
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
        <CardHeader title="İlgili Tedarikçi İadeleri" />
        <CardBody>
          {relatedReturns.isPending && <LoadingBlock label="İadeler yükleniyor…" rows={3} />}
          {relatedReturns.isError && (
            <Alert tone="danger" title="İadeler yüklenemedi">
              {toMessage(relatedReturns.error)}
            </Alert>
          )}

          {relatedReturns.isSuccess &&
            (relatedReturns.data.items.length === 0 ? (
              <EmptyState
                title="İade yok"
                description="Bu mal girişi için henüz tedarikçi iadesi kaydedilmedi."
              />
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full min-w-[36rem] border-collapse text-left text-sm">
                  <thead>
                    <tr className="border-b border-border text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                      <th scope="col" className="py-2 pr-3">
                        İade Numarası
                      </th>
                      <th scope="col" className="py-2 pr-3">
                        Tarih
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
                    {relatedReturns.data.items.map((supplierReturn) => (
                      <tr key={supplierReturn.id} className="border-b border-border">
                        <th scope="row" className="py-2 pr-3 font-medium">
                          <Link
                            to={`/inventory/supplier-returns/${supplierReturn.id}`}
                            className="text-accent-700 hover:underline"
                          >
                            {supplierReturn.returnNumber}
                          </Link>
                        </th>
                        <td className="py-2 pr-3">{supplierReturn.returnDate}</td>
                        <td className="py-2 pr-3 text-right font-mono tabular-nums">
                          {formatTry(supplierReturn.totalAmount)}
                        </td>
                        <td className="py-2">
                          <StatusBadge status={supplierReturn.status} />
                          <span className="sr-only">
                            {SUPPLIER_RETURN_STATUS_LABELS[supplierReturn.status]}
                          </span>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            ))}
        </CardBody>
      </Card>

      <ConfirmDialog
        open={confirmKind === 'post'}
        title={`${data.receiptNumber} kesinleştirilsin mi?`}
        description={
          <p>
            Bu mal girişi kesinleştirilecek; stok girişi yapılacak ve tedarikçiye borç hareketi
            oluşturulacak. Kesinleşen belge doğrudan düzenlenemez.
          </p>
        }
        confirmLabel="Mal Girişini Kesinleştir"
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
        title={`${data.receiptNumber} ters çevrilsin mi?`}
        description={
          <p>
            Bu mal girişi için eşit tutarda ters stok ve borç kaydı oluşturulacak. Açık bir
            tedarikçi iadesi veya ters çevrilmemiş ödeme varsa işlem reddedilir.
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
