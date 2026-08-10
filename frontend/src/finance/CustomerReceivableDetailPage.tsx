import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { Badge, StatusBadge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import {
  hasActivePostedCollection,
  listCustomerCollections,
  COLLECTION_STATUS_LABELS,
} from './customerCollectionsApi';
import {
  RECEIVABLE_NATURE_NOTE,
  RECEIVABLE_POST_CONFIRMATION,
  RECEIVABLE_REVERSE_BLOCKED_NOTE,
  RECEIVABLE_REVERSE_CONFIRMATION,
} from './customerFinanceCopy';
import {
  getCustomerReceivable,
  getReceivableSettlementSummary,
  isCollectible,
  postCustomerReceivable,
  reverseCustomerReceivable,
} from './customerReceivablesApi';
import { getReceivableStatement } from './financeSummariesApi';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { formatListDate, formatTry } from './money';

type ConfirmKind = 'post' | 'reverse' | null;

export default function CustomerReceivableDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [confirmKind, setConfirmKind] = useState<ConfirmKind>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const receivable = useQuery({
    queryKey: ['customer-receivable', id],
    queryFn: () => getCustomerReceivable(id!),
    enabled: id !== undefined,
  });

  const settlement = useQuery({
    queryKey: ['receivable-settlement', id],
    queryFn: () => getReceivableSettlementSummary(id!),
    enabled: id !== undefined && receivable.data?.status === 'Posted',
    staleTime: 0,
  });

  const partyReceivableStatement = useQuery({
    queryKey: ['receivable-statement', receivable.data?.customerPartyId, { pageSize: 1 }],
    queryFn: () =>
      getReceivableStatement(receivable.data!.customerPartyId, { pageSize: 1 }),
    enabled:
      id !== undefined &&
      receivable.data?.status === 'Posted' &&
      receivable.data.customerPartyId !== '',
    staleTime: 0,
  });

  const relatedCollections = useQuery({
    queryKey: ['customer-collections', { customerReceivableId: id, pageSize: 50 }],
    queryFn: () => listCustomerCollections({ customerReceivableId: id!, pageSize: 50 }),
    enabled: id !== undefined,
    staleTime: 0,
  });

  const refresh = async () => {
    setDialogError(null);
    setConfirmKind(null);
    await queryClient.invalidateQueries({ queryKey: ['customer-receivable', id] });
    await queryClient.invalidateQueries({ queryKey: ['customer-receivables'] });
    await queryClient.invalidateQueries({ queryKey: ['receivable-settlement', id] });
    await queryClient.invalidateQueries({ queryKey: ['receivable-statement'] });
    await queryClient.invalidateQueries({ queryKey: ['customer-collections'] });
  };

  const post = useMutation({
    mutationFn: () => postCustomerReceivable(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });
  const reverse = useMutation({
    mutationFn: () => reverseCustomerReceivable(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });

  if (receivable.isPending) {
    return <LoadingBlock label="Müşteri alacağı yükleniyor…" rows={5} />;
  }

  if (receivable.isError) {
    return (
      <PageError title="Alacak yüklenemedi">{toFinanceErrorMessage(receivable.error)}</PageError>
    );
  }

  const data = receivable.data;
  const canEdit = data.status === 'Draft';
  const canPost = data.status === 'Draft';
  const canCollect = isCollectible(data);
  const canReverse = isCollectible(data);
  const reversalBlocked = hasActivePostedCollection(relatedCollections.data?.items);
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

  return (
    <section>
      <PageHeader
        title={data.customerDisplayName ?? 'Müşteri alacağı'}
        description={`Müşteri Alacağı · ${data.receivableNumber}`}
        actions={
          <>
            {canEdit && (
              <ButtonLink to={`/customer-receivables/${data.id}/edit`} variant="primary">
                Alacağı Düzenle
              </ButtonLink>
            )}
            {canPost && (
              <Button variant="primary" onClick={() => openConfirm('post')}>
                Kesinleştir
              </Button>
            )}
            {canCollect && (
              <ButtonLink
                to={`/customer-collections/new?receivableId=${data.id}`}
                variant="outline"
              >
                Tahsilat Kaydet
              </ButtonLink>
            )}
            {canReverse && (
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
          <Badge tone="neutral">Taslak alacak henüz müşteri alacağı hareketi oluşturmaz</Badge>
        )}
      </div>

      <Alert tone="info" className="mb-4">
        {RECEIVABLE_NATURE_NOTE}
      </Alert>

      {reversalBlocked && (
        <Alert tone="warning" className="mb-4" title="Ters çevirme engellendi">
          {RECEIVABLE_REVERSE_BLOCKED_NOTE}
        </Alert>
      )}

      <Card className="mb-4">
        <CardHeader title="Alacak Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Alacak Numarası</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.receivableNumber}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Durum</dt>
              <dd className="mt-1">
                <StatusBadge status={data.status} />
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
              <dt className="text-xs font-medium text-neutral-500">Proje</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {data.projectId === null ? (
                  '—'
                ) : (
                  <Link
                    className="text-accent-700 hover:underline"
                    to={`/projects/${data.projectId}`}
                  >
                    {data.projectCode ?? data.projectId}
                    {data.projectName !== null ? ` · ${data.projectName}` : ''}
                  </Link>
                )}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Alacak Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{formatListDate(data.receivableDate)}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Vade Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{formatListDate(data.dueDate)}</dd>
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
        <section className="settlement-panel finance-panel mb-4" aria-label="Tahsilat Özeti">
          <Card>
            <CardHeader
              title="Tahsilat Özeti"
              description="Bu özet kayıtlı tahsilatlardan hesaplanır."
            />
            <CardBody>
              <p className="mb-4 text-sm text-neutral-600">
                Tahsilatlar müşterinin kalan alacağını azaltır; alacak kaydının tutarını
                değiştirmez.
              </p>

              {settlement.isPending && <LoadingBlock label="Tahsilat özeti yükleniyor…" rows={3} />}
              {settlement.isError && (
                <Alert tone="danger" title="Özet yüklenemedi">
                  {toFinanceErrorMessage(settlement.error)}
                </Alert>
              )}

              {settlement.isSuccess && (
                <>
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
                      <dt className="text-xs font-medium text-neutral-500">
                        Tahsilat sonrası kalan (iadeler hariç)
                      </dt>
                      <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                        {formatTry(settlement.data.remainingAmount)}
                      </dd>
                    </div>
                  </dl>

                  <div className="mt-3">
                    {settlement.data.isFullyCollected ? (
                      <Badge tone="success">Tamamen Tahsil Edildi</Badge>
                    ) : (
                      <Badge tone="warning">Kısmen veya henüz tahsil edilmedi</Badge>
                    )}
                  </div>

                  {partyReceivableStatement.isSuccess && (
                    <div className="mt-4 rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                      <p className="text-xs font-medium text-neutral-500">Güncel cari alacak</p>
                      <p className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                        {formatTry(partyReceivableStatement.data.closingBalance)}
                      </p>
                      <p className="mt-2 text-sm text-neutral-600">
                        Müşteri iadeleri cari alacak bakiyesine ayrıca yansır.
                      </p>
                      <p className="mt-2 text-sm">
                        <Link
                          className="text-accent-700 hover:underline"
                          to={`/parties/${data.customerPartyId}`}
                        >
                          Müşteri cari alacak ekstresine git
                        </Link>
                      </p>
                    </div>
                  )}
                  {partyReceivableStatement.isError && (
                    <Alert tone="info" className="mt-4">
                      Müşteri iadeleri cari alacak bakiyesine ayrıca yansır.{' '}
                      <Link
                        className="font-medium text-accent-700 hover:underline"
                        to={`/parties/${data.customerPartyId}`}
                      >
                        Cari alacak ekstresine bakın
                      </Link>
                      .
                    </Alert>
                  )}
                </>
              )}
            </CardBody>
          </Card>
        </section>
      )}

      <Card className="mb-4">
        <CardHeader title="İlgili Müşteri Tahsilatları" />
        <CardBody>
          {relatedCollections.isPending && (
            <LoadingBlock label="Tahsilatlar yükleniyor…" rows={3} />
          )}
          {relatedCollections.isError && (
            <Alert tone="danger" title="Tahsilatlar yüklenemedi">
              {toFinanceErrorMessage(relatedCollections.error)}
            </Alert>
          )}

          {relatedCollections.isSuccess &&
            (relatedCollections.data.items.length === 0 ? (
              <EmptyState
                title="Tahsilat yok"
                description="Bu alacak için henüz tahsilat kaydedilmedi. Üstteki Tahsilat Kaydet ile yeni bir tahsilat başlatabilirsiniz."
              />
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full min-w-[40rem] border-collapse text-left text-sm">
                  <thead>
                    <tr className="border-b border-border text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                      <th scope="col" className="py-2 pr-3">
                        Tahsilat Numarası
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
                    {relatedCollections.data.items.map((collection) => (
                      <tr key={collection.id} className="border-b border-border">
                        <th scope="row" className="py-2 pr-3 font-medium">
                          {/* The link uses the authoritative CustomerCollectionId, never the number. */}
                          <Link
                            className="text-accent-700 hover:underline"
                            to={`/customer-collections/${collection.id}`}
                          >
                            {collection.collectionNumber}
                          </Link>
                        </th>
                        <td className="py-2 pr-3">
                          {formatListDate(collection.collectionDate)}
                        </td>
                        <td className="py-2 pr-3">{collection.financialAccountCode ?? '—'}</td>
                        <td className="py-2 pr-3 text-right font-mono tabular-nums">
                          {formatTry(collection.amount)}
                        </td>
                        <td className="py-2">
                          <StatusBadge status={collection.status} />
                          <span className="sr-only">
                            {COLLECTION_STATUS_LABELS[collection.status]}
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

      <nav className="flex flex-wrap gap-x-4 gap-y-2 text-sm" aria-label="İlgili kayıtlar">
        <Link className="text-accent-700 hover:underline" to={`/parties/${data.customerPartyId}`}>
          İlgili müşteriye git
        </Link>
        {data.projectId !== null && (
          <Link className="text-accent-700 hover:underline" to={`/projects/${data.projectId}`}>
            İlgili projeye git
          </Link>
        )}
      </nav>

      <ConfirmDialog
        open={confirmKind === 'post'}
        title={`${data.receivableNumber} kesinleştirilsin mi?`}
        description={<p>{RECEIVABLE_POST_CONFIRMATION}</p>}
        confirmLabel="Alacağı Kesinleştir"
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
        title={`${data.receivableNumber} ters çevrilsin mi?`}
        description={
          <>
            <p>{RECEIVABLE_REVERSE_CONFIRMATION}</p>
            {reversalBlocked && <p className="mt-2">{RECEIVABLE_REVERSE_BLOCKED_NOTE}</p>}
          </>
        }
        confirmLabel="Alacağı Ters Çevir"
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
