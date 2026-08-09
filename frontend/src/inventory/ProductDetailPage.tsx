import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { Badge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { archiveProduct, getProduct, restoreProduct } from './productsApi';

export default function ProductDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [actionError, setActionError] = useState<string | null>(null);
  const [confirmKind, setConfirmKind] = useState<'archive' | 'restore' | null>(null);

  const product = useQuery({
    queryKey: ['product', id],
    queryFn: () => getProduct(id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setActionError(null);
    setConfirmKind(null);
    await queryClient.invalidateQueries({ queryKey: ['product', id] });
    await queryClient.invalidateQueries({ queryKey: ['products'] });
  };

  const archive = useMutation({
    mutationFn: () => archiveProduct(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const restore = useMutation({
    mutationFn: () => restoreProduct(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  if (product.isPending) {
    return <LoadingBlock label="Ürün yükleniyor…" rows={5} />;
  }

  if (product.isError) {
    return (
      <Alert tone="danger" title="Ürün yüklenemedi">
        {toMessage(product.error)}
      </Alert>
    );
  }

  const data = product.data;
  const confirmPending = archive.isPending || restore.isPending;

  return (
    <section>
      <PageHeader
        title={`${data.code} · ${data.name}`}
        description="Ürün Detayı"
        actions={
          !data.isArchived ? (
            <>
              <ButtonLink to={`/inventory/products/${data.id}/edit`} variant="primary">
                Düzenle
              </ButtonLink>
              <Button variant="outline" onClick={() => setConfirmKind('archive')}>
                Arşivle
              </Button>
            </>
          ) : (
            <Button variant="primary" onClick={() => setConfirmKind('restore')}>
              Geri Yükle
            </Button>
          )
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        {data.isArchived ? (
          <Badge tone="neutral">Arşivlendi</Badge>
        ) : (
          <Badge tone="success">Aktif</Badge>
        )}
      </div>

      {actionError !== null && (
        <Alert tone="danger" className="mb-4" title="İşlem başarısız">
          {actionError}
        </Alert>
      )}

      <Card className="mb-4">
        <CardHeader title="Ürün Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Ürün Kodu</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.code}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Ürün Adı</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.name}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Temel Ölçü Birimi</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                <Link
                  to={`/inventory/units-of-measure/${data.baseUnitOfMeasureId}`}
                  className="text-accent-700 hover:underline"
                >
                  {data.baseUnitOfMeasureCode ?? data.baseUnitOfMeasureId}
                </Link>
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Barkod</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.barcode ?? '—'}</dd>
            </div>
          </dl>
        </CardBody>
      </Card>

      <p className="mt-4">
        <Link to="/inventory/products" className="text-sm text-accent-700 hover:underline">
          Ürünlere dön
        </Link>
      </p>

      <ConfirmDialog
        open={confirmKind === 'archive'}
        title={`${data.code} arşivlensin mi?`}
        description={
          <p>
            Bu ürün arşivlenecek. Arşivlenen ürün yeni işlemlerde kullanılamaz ancak kayıtlı
            verilerde görünmeye devam eder.
          </p>
        }
        confirmLabel="Arşivle"
        pendingLabel="Arşivleniyor…"
        pending={confirmPending}
        tone="destructive"
        onCancel={() => {
          if (!confirmPending) {
            setConfirmKind(null);
          }
        }}
        onConfirm={() => archive.mutate()}
      />

      <ConfirmDialog
        open={confirmKind === 'restore'}
        title={`${data.code} geri yüklensin mi?`}
        description={<p>Bu ürün yeniden aktif kullanıma açılacak.</p>}
        confirmLabel="Geri Yükle"
        pendingLabel="Geri yükleniyor…"
        pending={confirmPending}
        onCancel={() => {
          if (!confirmPending) {
            setConfirmKind(null);
          }
        }}
        onConfirm={() => restore.mutate()}
      />
    </section>
  );
}
