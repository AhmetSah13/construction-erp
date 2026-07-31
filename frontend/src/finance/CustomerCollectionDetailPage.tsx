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
  collectionTargetLabel,
  getCustomerCollection,
  postCustomerCollection,
  reverseCustomerCollection,
  type CustomerCollection,
} from './customerCollectionsApi';
import {
  COLLECTION_POST_CONFIRMATION,
  COLLECTION_REVERSE_CONFIRMATION,
} from './customerFinanceCopy';
import { getReceivableSettlementSummary } from './customerReceivablesApi';
import { getOpeningEntrySettlementSummary } from './openingEntriesApi';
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

  const receivableId = collection.data?.customerReceivableId ?? null;
  const openingEntryId = collection.data?.customerOpeningEntryId ?? null;

  const settlement = useQuery({
    queryKey: ['receivable-settlement', receivableId],
    queryFn: () => getReceivableSettlementSummary(receivableId!),
    enabled: receivableId !== null,
    staleTime: 0,
  });
  const openingSettlement = useQuery({
    queryKey: ['opening-entry-settlement', openingEntryId],
    queryFn: () => getOpeningEntrySettlementSummary(openingEntryId!),
    enabled: openingEntryId !== null,
    staleTime: 0,
  });

  // Only the settlement summary of the target this collection actually has is
  // invalidated; the other id is null and would key nothing.
  const refresh = async (updated: CustomerCollection) => {
    setDialogError(null);
    setConfirmKind(null);
    await queryClient.invalidateQueries({ queryKey: ['customer-collection', id] });
    await queryClient.invalidateQueries({ queryKey: ['customer-collections'] });

    if (updated.customerReceivableId !== null) {
      await queryClient.invalidateQueries({
        queryKey: ['customer-receivable', updated.customerReceivableId],
      });
      await queryClient.invalidateQueries({
        queryKey: ['receivable-settlement', updated.customerReceivableId],
      });
    }

    if (updated.customerOpeningEntryId !== null) {
      await queryClient.invalidateQueries({
        queryKey: ['opening-entry', updated.customerOpeningEntryId],
      });
      await queryClient.invalidateQueries({
        queryKey: ['opening-entry-settlement', updated.customerOpeningEntryId],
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
    mutationFn: () => postCustomerCollection(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });
  const reverse = useMutation({
    mutationFn: () => reverseCustomerCollection(id!),
    onSuccess: refresh,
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

  const targetsOpening = data.customerOpeningEntryId !== null;
  const activeSettlement = targetsOpening ? openingSettlement : settlement;

  // Both summaries carry the same three figures under different field names.
  const settlementFigures =
    targetsOpening && openingSettlement.isSuccess
      ? {
          totalLabel: 'Açılış Tutarı',
          total: openingSettlement.data.openingAmount,
          collected: openingSettlement.data.postedCollectionAmount,
          remainingLabel: 'Kalan Tutar',
          remaining: openingSettlement.data.remainingAmount,
        }
      : !targetsOpening && settlement.isSuccess
        ? {
            totalLabel: 'Alacak Tutarı',
            total: settlement.data.receivableAmount,
            collected: settlement.data.postedCollectionAmount,
            remainingLabel: 'Kalan Alacak',
            remaining: settlement.data.remainingAmount,
          }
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
            {/* Which receivable this settles, read from the authoritative id. */}
            <div>
              <dt className="text-xs font-medium text-neutral-500">Tahsilat Türü</dt>
              <dd className="mt-1 text-sm">{collectionTargetLabel(data)}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">
                {data.customerOpeningEntryId !== null ? 'Açılış Kaydı' : 'Müşteri Alacağı'}
              </dt>
              <dd className="mt-1 text-sm">
                {data.customerOpeningEntryId !== null ? (
                  <Link
                    className="text-accent-700 hover:underline"
                    to={`/opening-entries/${data.customerOpeningEntryId}`}
                  >
                    {data.customerOpeningNumber ?? data.customerOpeningEntryId}
                  </Link>
                ) : data.customerReceivableId !== null ? (
                  <Link
                    className="text-accent-700 hover:underline"
                    to={`/customer-receivables/${data.customerReceivableId}`}
                  >
                    {data.receivableNumber ?? data.customerReceivableId}
                  </Link>
                ) : (
                  '—'
                )}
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
            {/* One panel, two sources: the receivable's summary or the opening
                entry's, depending on which target the collection settles. */}
            {activeSettlement.isPending && (
              <LoadingBlock label="Tahsilat özeti yükleniyor…" rows={3} />
            )}
            {activeSettlement.isError && (
              <Alert tone="danger" title="Özet yüklenemedi">
                {toFinanceErrorMessage(activeSettlement.error)}
              </Alert>
            )}

            {settlementFigures !== null && (
              <dl className="grid gap-3 sm:grid-cols-3">
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">
                    {settlementFigures.totalLabel}
                  </dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(settlementFigures.total)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Tahsil Edilen</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(settlementFigures.collected)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">
                    {settlementFigures.remainingLabel}
                  </dt>
                  <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                    {formatTry(settlementFigures.remaining)}
                  </dd>
                </div>
              </dl>
            )}
          </CardBody>
        </Card>
      </section>

      <nav className="flex flex-wrap gap-x-4 gap-y-2 text-sm" aria-label="İlgili kayıtlar">
        {data.customerOpeningEntryId !== null ? (
          <Link
            className="text-accent-700 hover:underline"
            to={`/opening-entries/${data.customerOpeningEntryId}`}
          >
            İlgili açılış kaydına git
          </Link>
        ) : (
          data.customerReceivableId !== null && (
            <Link
              className="text-accent-700 hover:underline"
              to={`/customer-receivables/${data.customerReceivableId}`}
            >
              İlgili alacağa git
            </Link>
          )
        )}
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
