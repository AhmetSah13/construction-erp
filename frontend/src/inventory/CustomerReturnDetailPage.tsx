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
import { getCustomerReturn, postCustomerReturn, reverseCustomerReturn } from './customerReturnsApi';

type ConfirmKind = 'post' | 'reverse' | null;

export default function CustomerReturnDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [confirmKind, setConfirmKind] = useState<ConfirmKind>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const customerReturn = useQuery({
    queryKey: ['customer-return', id],
    queryFn: () => getCustomerReturn(id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setConfirmKind(null);
    setDialogError(null);
    await queryClient.invalidateQueries({ queryKey: ['customer-return', id] });
    await queryClient.invalidateQueries({ queryKey: ['customer-returns'] });
    if (customerReturn.data !== undefined) {
      await queryClient.invalidateQueries({
        queryKey: ['material-sale', customerReturn.data.materialSaleId],
      });
    }
    await queryClient.invalidateQueries({ queryKey: ['material-sales'] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    await queryClient.invalidateQueries({ queryKey: ['customer-receivables'] });
  };

  const post = useMutation({
    mutationFn: () => postCustomerReturn(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: () => reverseCustomerReturn(id!),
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

  if (customerReturn.isPending) {
    return <LoadingBlock label="Müşteri iadesi yükleniyor..." rows={6} />;
  }

  if (customerReturn.isError) {
    return (
      <PageError title="Müşteri iadesi yüklenemedi">{toMessage(customerReturn.error)}</PageError>
    );
  }

  const data = customerReturn.data;

  return (
    <section>
      <PageHeader
        title={data.customerName}
        description={`Müşteri İadesi · ${data.returnNumber}`}
        actions={
          <>
            {data.status === 'Draft' && (
              <>
                <ButtonLink to={`/inventory/customer-returns/${data.id}/edit`} variant="outline">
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
          <Badge tone="neutral">Taslak, henüz stok girişi veya alacak kredisi oluşturmaz</Badge>
        )}
      </div>

      <Card className="mb-4">
        <CardHeader title="Belge Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Malzeme Satışı</dt>
              <dd className="mt-1 text-sm">
                <Link
                  to={`/inventory/material-sales/${data.materialSaleId}`}
                  className="text-accent-700 hover:underline"
                >
                  {data.saleNumber}
                </Link>
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Müşteri</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.customerName}</dd>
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
                {data.status === 'Draft' ? 'Gösterge Alacak Kredisi' : 'Toplam Alacak Kredisi'}
              </dt>
              <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                {formatTry(data.creditedTotal)}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">
                {data.status === 'Draft' ? 'Gösterge Stok Değeri' : 'Toplam Stok Değeri'}
              </dt>
              <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                {formatTry(data.creditedCostTotal)}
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
          <table className="w-full min-w-[56rem] border-collapse text-left text-sm">
            <thead>
              <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                <th className="px-4 py-2.5" scope="col">
                  Ürün
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Satılan Miktar
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  İade Miktarı
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Birim Fiyat
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  {data.status === 'Draft' ? 'Gösterge Alacak' : 'Alacak Kredisi'}
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  {data.status === 'Draft' ? 'Gösterge Stok Değeri' : 'Stok Değeri'}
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
                    {line.soldQuantity} {line.unitOfMeasureCode}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {line.quantity} {line.unitOfMeasureCode}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {formatTry(line.unitPrice)}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {formatTry(line.creditedAmount ?? line.quantity * line.unitPrice)}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {line.creditedCost === null ? '—' : formatTry(line.creditedCost)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>

      <ConfirmDialog
        open={confirmKind === 'post'}
        title={`${data.returnNumber} kesinleştirilsin mi?`}
        description={
          <p>
            Bu müşteri iadesi kesinleştirilecek; stok geri girecek ve müşterinin alacağı, satışın
            kalan tutarıyla sınırlı olacak şekilde azalacak. Nakit iade yapılmaz.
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
          <p>Bu müşteri iadesi için eşit tutarda ters stok ve alacak kaydı oluşturulacak.</p>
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
