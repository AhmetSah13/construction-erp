import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { formatTry } from '../finance/money';
import { Badge, StatusBadge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { LoadingBlock } from '../ui/Feedback';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import { getSupplierReturn, postSupplierReturn, reverseSupplierReturn } from './supplierReturnsApi';

type ConfirmKind = 'post' | 'reverse' | null;

export default function SupplierReturnDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [confirmKind, setConfirmKind] = useState<ConfirmKind>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const supplierReturn = useQuery({
    queryKey: ['supplier-return', id],
    queryFn: () => getSupplierReturn(id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setConfirmKind(null);
    setDialogError(null);
    await queryClient.invalidateQueries({ queryKey: ['supplier-return', id] });
    await queryClient.invalidateQueries({ queryKey: ['supplier-returns'] });
    if (supplierReturn.data !== undefined) {
      await queryClient.invalidateQueries({
        queryKey: ['goods-receipt', supplierReturn.data.goodsReceiptId],
      });
    }
    await queryClient.invalidateQueries({ queryKey: ['goods-receipts'] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    await queryClient.invalidateQueries({ queryKey: ['expense-settlement'] });
  };

  const post = useMutation({
    mutationFn: () => postSupplierReturn(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: () => reverseSupplierReturn(id!),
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

  if (supplierReturn.isPending) {
    return <LoadingBlock label="Tedarikçi iadesi yükleniyor..." rows={6} />;
  }

  if (supplierReturn.isError) {
    return (
      <PageError title="Tedarikçi iadesi yüklenemedi">{toMessage(supplierReturn.error)}</PageError>
    );
  }

  const data = supplierReturn.data;

  return (
    <section>
      <PageHeader
        title={data.returnNumber}
        description="Tedarikçi İadesi Detayı"
        actions={
          <>
            {data.status === 'Draft' && (
              <>
                <ButtonLink to={`/inventory/supplier-returns/${data.id}/edit`} variant="outline">
                  Düzenle
                </ButtonLink>
                <Button variant="primary" onClick={() => openConfirm('post')}>
                  Kesinleştir
                </Button>
              </>
            )}
            {data.status === 'Posted' && (
              <Button variant="destructive-outline" onClick={() => openConfirm('reverse')}>
                Ters Çevir
              </Button>
            )}
          </>
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <StatusBadge status={data.status} />
        {data.status === 'Draft' && (
          <Badge tone="neutral">Taslak tutar henüz stok ve borç kredisi oluşturmaz</Badge>
        )}
      </div>

      <Card className="mb-4">
        <CardHeader title="Özet" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Mal Girişi</dt>
              <dd className="mt-1 text-sm">
                <Link
                  to={`/inventory/goods-receipts/${data.goodsReceiptId}`}
                  className="text-accent-700 hover:underline"
                >
                  {data.goodsReceiptNumber}
                </Link>
              </dd>
            </div>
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
              <dt className="text-xs font-medium text-neutral-500">İade Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.returnDate}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">
                {data.status === 'Draft' ? 'Gösterge Tutar' : 'Toplam Kredi'}
              </dt>
              <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                {formatTry(data.totalAmount)}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Referans</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.externalReference ?? '—'}</dd>
            </div>
            {data.note !== null && data.note !== '' && (
              <div className="sm:col-span-2 lg:col-span-3">
                <dt className="text-xs font-medium text-neutral-500">Açıklama</dt>
                <dd className="mt-1 text-sm text-neutral-900">{data.note}</dd>
              </div>
            )}
          </dl>
        </CardBody>
      </Card>

      <Card className="mb-4">
        <CardHeader title="Geri Gönderilen Malzemeler" />
        <div className="overflow-x-auto">
          <table className="w-full min-w-[52rem] border-collapse text-left text-sm">
            <thead>
              <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                <th className="px-4 py-2.5" scope="col">
                  Ürün
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Alınan Miktar
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  İade Miktarı
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Birim Fiyat
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  {data.status === 'Draft' ? 'Gösterge Tutar' : 'Kredi Tutarı'}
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
                    {line.receivedQuantity} {line.unitOfMeasureCode}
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
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>

      <nav className="mb-4 flex flex-wrap gap-x-4 gap-y-2 text-sm" aria-label="İlgili kayıtlar">
        <Link
          className="text-accent-700 hover:underline"
          to={`/inventory/goods-receipts/${data.goodsReceiptId}`}
        >
          İlgili mal girişine git
        </Link>
        <Link className="text-accent-700 hover:underline" to={`/parties/${data.supplierPartyId}`}>
          Tedarikçi cari hesabına git
        </Link>
      </nav>

      <ConfirmDialog
        open={confirmKind === 'post'}
        title={`${data.returnNumber} kesinleştirilsin mi?`}
        description={
          <p>
            Bu tedarikçi iadesi kesinleştirilecek; stok çıkışı yapılacak ve tedarikçi borcuna iade
            kredisi işlenecek. Kesinleşen belge doğrudan düzenlenemez.
          </p>
        }
        confirmLabel="İadeyi Kesinleştir"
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
        title={`${data.returnNumber} ters çevrilsin mi?`}
        description={
          <p>
            Bu tedarikçi iadesi için eşit tutarda ters stok ve borç kredisi kaydı oluşturulacak.
            Kredi, mal girişinin kalan borcuna geri eklenir.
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
