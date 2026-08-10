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
import { getMaterialSale, postMaterialSale, reverseMaterialSale } from './materialSalesApi';

type ConfirmKind = 'post' | 'reverse' | null;

export default function MaterialSaleDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [confirmKind, setConfirmKind] = useState<ConfirmKind>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const sale = useQuery({
    queryKey: ['material-sale', id],
    queryFn: () => getMaterialSale(id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setConfirmKind(null);
    setDialogError(null);
    await queryClient.invalidateQueries({ queryKey: ['material-sale', id] });
    await queryClient.invalidateQueries({ queryKey: ['material-sales'] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    await queryClient.invalidateQueries({ queryKey: ['customer-receivables'] });
    await queryClient.invalidateQueries({ queryKey: ['customer-collections'] });
  };

  const post = useMutation({
    mutationFn: () => postMaterialSale(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: () => reverseMaterialSale(id!),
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

  if (sale.isPending) {
    return <LoadingBlock label="Malzeme satışı yükleniyor..." rows={6} />;
  }

  if (sale.isError) {
    return <PageError title="Malzeme satışı yüklenemedi">{toMessage(sale.error)}</PageError>;
  }

  const data = sale.data;

  return (
    <section>
      <PageHeader
        title={data.customerName}
        description={`Malzeme Satışı · ${data.saleNumber}`}
        actions={
          <>
            {data.status === 'Draft' && (
              <>
                <ButtonLink to={`/inventory/material-sales/${data.id}/edit`} variant="outline">
                  Düzenle
                </ButtonLink>
                <Button variant="primary" onClick={() => openConfirm('post')}>
                  Kesinleştir
                </Button>
              </>
            )}
            {data.status === 'Posted' && (
              <>
                <ButtonLink
                  to={`/inventory/customer-returns/new?materialSaleId=${data.id}`}
                  variant="outline"
                >
                  Müşteri İadesi Oluştur
                </ButtonLink>
                <Button variant="destructive-outline" onClick={() => openConfirm('reverse')}>
                  Ters Çevir
                </Button>
              </>
            )}
          </>
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <StatusBadge status={data.status} />
        {data.status === 'Draft' && (
          <Badge tone="neutral">Taslak, henüz stok azaltmaz veya alacak oluşturmaz</Badge>
        )}
      </div>

      <Card className="mb-4">
        <CardHeader title="Belge Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Müşteri</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.customerName}</dd>
            </div>
            {data.projectId !== null && (
              <div>
                <dt className="text-xs font-medium text-neutral-500">Proje</dt>
                <dd className="mt-1 text-sm">
                  <Link
                    to={`/projects/${data.projectId}`}
                    className="text-accent-700 hover:underline"
                  >
                    {data.projectCode} · {data.projectName}
                  </Link>
                </dd>
              </div>
            )}
            <div>
              <dt className="text-xs font-medium text-neutral-500">Depo</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {data.warehouseCode} - {data.warehouseName}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Satış Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.saleDate}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Toplam Tutar</dt>
              <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                {formatTry(data.totalAmount)}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Nakit / Veresiye</dt>
              <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                {formatTry(data.cashAmount)} / {formatTry(data.creditAmount)}
              </dd>
            </div>
            {data.financialAccountName !== null && (
              <div>
                <dt className="text-xs font-medium text-neutral-500">Tahsilat Hesabı</dt>
                <dd className="mt-1 text-sm text-neutral-900">{data.financialAccountName}</dd>
              </div>
            )}
            <div>
              <dt className="text-xs font-medium text-neutral-500">
                {data.status === 'Draft'
                  ? 'Satış Maliyeti (henüz belirlenmedi)'
                  : 'Toplam Satış Maliyeti'}
              </dt>
              <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                {data.status === 'Draft' ? '—' : formatTry(data.totalCost)}
              </dd>
            </div>
            {data.externalReference !== null && data.externalReference !== '' && (
              <div>
                <dt className="text-xs font-medium text-neutral-500">Dış Referans</dt>
                <dd className="mt-1 text-sm text-neutral-900">{data.externalReference}</dd>
              </div>
            )}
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
        <div className="overflow-x-auto">
          <table className="w-full min-w-[56rem] border-collapse text-left text-sm">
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
                  Satır Tutarı
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Satış Maliyeti
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  İade Edilebilir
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
                    {line.lineCost === null ? '—' : formatTry(line.lineCost)}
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

      <ConfirmDialog
        open={confirmKind === 'post'}
        title={`${data.saleNumber} kesinleştirilsin mi?`}
        description={
          <p>
            Bu malzeme satışı kesinleştirilecek; stok azalacak, müşteri alacağı oluşacak ve nakit
            tutar varsa aynı anda tahsilat kaydedilecek. Değerleme başlatılmadıysa işlem reddedilir.
          </p>
        }
        confirmLabel="Satışı Kesinleştir"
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
        title={`${data.saleNumber} ters çevrilsin mi?`}
        description={
          <p>
            Bu satışın stoğu, alacağı ve varsa tahsilatı ters çevrilecek. Post edilmiş bir müşteri
            iadesi veya satışın kendisinin oluşturmadığı bir tahsilat varsa işlem reddedilir.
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
