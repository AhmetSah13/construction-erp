import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { Badge, StatusBadge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  getCustomerCollection,
  postCustomerCollection,
  reverseCustomerCollection,
} from './customerCollectionsApi';
import {
  COLLECTION_POST_CONFIRMATION,
  COLLECTION_REVERSE_CONFIRMATION,
} from './customerFinanceCopy';
import { getReceivableSettlementSummary } from './customerReceivablesApi';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { formatTry } from './money';

type ConfirmKind = 'post' | 'reverse' | null;

export default function CustomerCollectionDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [confirmKind, setConfirmKind] = useState<ConfirmKind>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const collection = useQuery({
    queryKey: ['customer-collection', id],
    queryFn: () => getCustomerCollection(id!),
    enabled: id !== undefined,
  });

  const receivableId = collection.data?.customerReceivableId;
  const settlement = useQuery({
    queryKey: ['receivable-settlement', receivableId],
    queryFn: () => getReceivableSettlementSummary(receivableId!),
    enabled: receivableId !== undefined,
    staleTime: 0,
  });

  const refresh = async (relatedReceivableId: string, accountId: string) => {
    setDialogError(null);
    setConfirmKind(null);
    await queryClient.invalidateQueries({ queryKey: ['customer-collection', id] });
    await queryClient.invalidateQueries({ queryKey: ['customer-collections'] });
    await queryClient.invalidateQueries({ queryKey: ['customer-receivable', relatedReceivableId] });
    await queryClient.invalidateQueries({
      queryKey: ['receivable-settlement', relatedReceivableId],
    });
    await queryClient.invalidateQueries({ queryKey: ['financial-account-summary', accountId] });
    await queryClient.invalidateQueries({ queryKey: ['financial-account-movements', accountId] });
  };

  const post = useMutation({
    mutationFn: () => postCustomerCollection(id!),
    onSuccess: (updated) => refresh(updated.customerReceivableId, updated.financialAccountId),
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });
  const reverse = useMutation({
    mutationFn: () => reverseCustomerCollection(id!),
    onSuccess: (updated) => refresh(updated.customerReceivableId, updated.financialAccountId),
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });

  if (collection.isPending) {
    return <LoadingBlock label="Tahsilat yükleniyor…" rows={5} />;
  }

  if (collection.isError) {
    return (
      <Alert tone="danger" title="Tahsilat yüklenemedi">
        {toFinanceErrorMessage(collection.error)}
      </Alert>
    );
  }

  const data = collection.data;
  const canEdit = data.status === 'Draft';
  const canPost = data.status === 'Draft';
  const canReverse = data.status === 'Posted' && data.reversalOfCollectionId === null;
  const pending = post.isPending || reverse.isPending;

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
        title={data.collectionNumber}
        description="Tahsilat Detayı"
        actions={
          <>
            {canEdit && (
              <ButtonLink to={`/customer-collections/${data.id}/edit`} variant="primary">
                Tahsilatı Düzenle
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
          <Badge tone="neutral">
            Taslak tahsilat henüz alacağı veya hesap hareketlerini etkilemez
          </Badge>
        )}
      </div>

      <Card className="mb-4">
        <CardHeader title="Tahsilat Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Tahsilat Numarası</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.collectionNumber}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Durum</dt>
              <dd className="mt-1">
                <StatusBadge status={data.status} />
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Müşteri Alacağı</dt>
              <dd className="mt-1 text-sm">
                <Link
                  className="text-accent-700 hover:underline"
                  to={`/customer-receivables/${data.customerReceivableId}`}
                >
                  {data.receivableNumber ?? data.customerReceivableId}
                </Link>
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Müşteri</dt>
              <dd className="mt-1 text-sm">
                <Link
                  className="text-accent-700 hover:underline"
                  to={`/parties/${data.customerPartyId}`}
                >
                  {data.customerDisplayName ?? data.customerPartyId}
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
              <dt className="text-xs font-medium text-neutral-500">Tahsilat Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.collectionDate}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Tutar</dt>
              <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                {formatTry(data.amount)}
                <span className="ml-1 font-sans text-xs text-neutral-500">{data.currency}</span>
              </dd>
            </div>
            <div className="sm:col-span-2">
              <dt className="text-xs font-medium text-neutral-500">Açıklama</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.description ?? '—'}</dd>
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

      <section className="settlement-panel finance-panel mb-4" aria-label="Tahsilat Özeti">
        <Card>
          <CardHeader
            title="Tahsilat Özeti"
            description="Tutarlar sunucunun settlement-summary yanıtından gelir; React tarafında hesaplanmaz."
          />
          <CardBody>
            {settlement.isPending && <LoadingBlock label="Tahsilat özeti yükleniyor…" rows={3} />}
            {settlement.isError && (
              <Alert tone="danger" title="Özet yüklenemedi">
                {toFinanceErrorMessage(settlement.error)}
              </Alert>
            )}

            {settlement.isSuccess && (
              <dl className="grid gap-3 sm:grid-cols-3">
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Alacak Tutarı</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(settlement.data.receivableAmount)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Tahsil Edilen</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(settlement.data.postedCollectionAmount)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Kalan Alacak</dt>
                  <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                    {formatTry(settlement.data.remainingAmount)}
                  </dd>
                </div>
              </dl>
            )}
          </CardBody>
        </Card>
      </section>

      <nav className="flex flex-wrap gap-x-4 gap-y-2 text-sm" aria-label="İlgili kayıtlar">
        <Link
          className="text-accent-700 hover:underline"
          to={`/customer-receivables/${data.customerReceivableId}`}
        >
          İlgili alacağa git
        </Link>
        <Link className="text-accent-700 hover:underline" to={`/parties/${data.customerPartyId}`}>
          İlgili müşteriye git
        </Link>
        <Link
          className="text-accent-700 hover:underline"
          to={`/financial-accounts/${data.financialAccountId}`}
        >
          İlgili finansal hesaba git
        </Link>
        <Link className="text-accent-700 hover:underline" to="/customer-collections">
          Müşteri tahsilatlarına dön
        </Link>
      </nav>

      <ConfirmDialog
        open={confirmKind === 'post'}
        title={`${data.collectionNumber} kesinleştirilsin mi?`}
        description={<p>{COLLECTION_POST_CONFIRMATION}</p>}
        confirmLabel="Tahsilatı Kesinleştir"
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
        title={`${data.collectionNumber} ters çevrilsin mi?`}
        description={<p>{COLLECTION_REVERSE_CONFIRMATION}</p>}
        confirmLabel="Tahsilatı Ters Çevir"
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
