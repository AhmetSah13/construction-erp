import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { fromHere } from '../app/backTarget';
import { getExpenseSettlementSummary } from '../finance/expensesApi';
import { formatTry } from '../finance/money';
import { Badge, StatusBadge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import { getGoodsReceipt, postGoodsReceipt, reverseGoodsReceipt } from './goodsReceiptsApi';
import { listSupplierReturns, SUPPLIER_RETURN_STATUS_LABELS } from './supplierReturnsApi';

type ConfirmKind = 'post' | 'reverse' | null;

/**
 * One purchase, from delivery to settled debt.
 *
 * This is the screen the purchasing job actually runs on, so it is ordered by
 * the questions somebody arrives with rather than by the shape of the record:
 * who and what and how much (Özet), how much of it is still owed (Ödeme Özeti),
 * then the detail — the lines, and any returns raised against them.
 *
 * Every figure in the settlement panel is the server's
 * `/api/expenses/{id}/settlement-summary` response verbatim. Nothing here adds
 * up amounts in the browser: a remaining debt computed in React would be a
 * second opinion about a number the ledger already owns.
 */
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
  const settled = settlement.isSuccess && settlement.data.isFullySettled;
  // Only a posted receipt has a debt to pay, and only an unpaid one has
  // anything for the reader to do about it. An action the document's state
  // would refuse is not shown at all, rather than shown and then rejected.
  const canPay = data.status === 'Posted' && data.expenseId !== null && !settled;
  // Recording a payment or a return is a detour from this purchase, so both
  // forms come back here rather than to a list the reader was never on.
  const origin = fromHere({
    to: `/inventory/goods-receipts/${data.id}`,
    label: 'Mal girişi detayına dön',
  });
  const hasReferences =
    data.externalInvoiceNumber !== null ||
    data.externalDispatchNumber !== null ||
    data.externalOrderReference !== null ||
    (data.note !== null && data.note !== '');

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
              <>
                <Button variant="destructive-outline" onClick={() => openConfirm('reverse')}>
                  Ters Çevir
                </Button>
                <ButtonLink
                  to={`/inventory/supplier-returns/new?goodsReceiptId=${data.id}`}
                  variant="outline"
                  {...origin}
                >
                  Tedarikçiye İade
                </ButtonLink>
              </>
            )}
            {/* The one thing the page wants done, and the only accented button
                on it. Absent once the purchase is fully paid. */}
            {canPay && (
              <ButtonLink
                to={`/payments/new?expenseId=${data.expenseId}`}
                variant="primary"
                {...origin}
              >
                Ödeme Kaydet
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
        <CardHeader title="Özet" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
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
              <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                {formatTry(data.totalAmount)}
              </dd>
            </div>
          </dl>
        </CardBody>
      </Card>

      {data.status === 'Posted' && data.expenseId !== null && (
        // `App.css` paints `.settlement-panel` / `.finance-panel` as a bordered
        // card for the pages that predate the design system; wearing those here
        // would put this Card inside a second one. The data attribute keeps a
        // stable hook for the E2E settlement assertions without the chrome.
        <section className="mb-4" aria-label="Ödeme Özeti" data-settlement-summary="true">
          <Card>
            <CardHeader
              title="Ödeme Özeti"
              description="Bu alışın ne kadarının ödendiğini ve ne kadarının kaldığını gösterir."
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
                      {/* "Alış Tutarı" here, not "Gider Tutarı": the reader is
                          looking at a delivery they bought, and the expense is
                          the accounting record behind it. UI vocabulary only —
                          the API, the domain and the ledger still call it an
                          expense. */}
                      <dt className="text-xs font-medium text-neutral-500">Alış Tutarı</dt>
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

                  <div className="mt-3 flex flex-wrap items-center gap-3">
                    {settlement.data.isFullySettled ? (
                      <Badge tone="success">Tamamen Ödendi</Badge>
                    ) : (
                      <Badge tone="warning">Kısmen veya henüz ödenmedi</Badge>
                    )}

                    <Link
                      to={`/payments?tedarikci=${data.supplierPartyId}`}
                      className="focus-ring rounded-sm text-xs font-medium text-accent-700 hover:underline"
                    >
                      Bu tedarikçiye yapılan ödemeler
                    </Link>
                    <Link
                      to={`/parties/${data.supplierPartyId}`}
                      className="focus-ring rounded-sm text-xs font-medium text-accent-700 hover:underline"
                    >
                      Tedarikçi cari hesabı
                    </Link>
                  </div>
                </>
              )}
            </CardBody>
          </Card>
        </section>
      )}

      <Card className="mb-4">
        <CardHeader title="Gelen Malzemeler" />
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
                <tr key={line.id} className="border-b border-border last:border-0">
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

      {/* Only rendered when the supplier actually gave us one of these. A grid of
          four em-dashes is a panel that says nothing, on every ordinary receipt. */}
      {hasReferences && (
        <Card className="mb-4">
          <CardHeader title="Fatura, İrsaliye ve Açıklama" />
          <CardBody>
            <dl className="grid gap-4 sm:grid-cols-3">
              {data.externalInvoiceNumber !== null && (
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Fatura No</dt>
                  <dd className="mt-1 text-sm text-neutral-900">{data.externalInvoiceNumber}</dd>
                </div>
              )}
              {data.externalDispatchNumber !== null && (
                <div>
                  <dt className="text-xs font-medium text-neutral-500">İrsaliye No</dt>
                  <dd className="mt-1 text-sm text-neutral-900">{data.externalDispatchNumber}</dd>
                </div>
              )}
              {data.externalOrderReference !== null && (
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Sipariş Referansı</dt>
                  <dd className="mt-1 text-sm text-neutral-900">{data.externalOrderReference}</dd>
                </div>
              )}
              {data.note !== null && data.note !== '' && (
                <div className="sm:col-span-3">
                  <dt className="text-xs font-medium text-neutral-500">Açıklama</dt>
                  <dd className="mt-1 text-sm text-neutral-900">{data.note}</dd>
                </div>
              )}
            </dl>
          </CardBody>
        </Card>
      )}

      <Card className="mb-4">
        <CardHeader
          title="Tedarikçiye İadeler"
          description="Bu alıştan tedarikçiye geri gönderilen malzemeler."
        />
        <CardBody>
          {relatedReturns.isPending && <LoadingBlock label="İadeler yükleniyor…" rows={3} />}
          {relatedReturns.isError && (
            <Alert tone="danger" title="İadeler yüklenemedi">
              {toMessage(relatedReturns.error)}
            </Alert>
          )}

          {relatedReturns.isSuccess &&
            (relatedReturns.data.items.length === 0 ? (
              // A sentence, not a dashed box: there is nothing to fix here, and
              // the action that would create one is already in the page header.
              <p className="text-sm text-neutral-600">
                Bu mal girişi için henüz tedarikçiye iade kaydedilmedi.
              </p>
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
