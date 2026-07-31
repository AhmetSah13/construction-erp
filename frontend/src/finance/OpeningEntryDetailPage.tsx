import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { Badge, StatusBadge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { formatTry } from './money';
import {
  getOpeningEntry,
  getOpeningEntrySettlementSummary,
  isActivePostedOpening,
  isSettleable,
  openingTargetHref,
  openingTargetLabel,
  postOpeningEntry,
  reverseOpeningEntry,
  OPENING_ENTRY_TYPE_LABELS,
} from './openingEntriesApi';
import {
  ACCOUNT_OPENING_NOT_SETTLEABLE_NOTE,
  CUSTOMER_OPENING_SETTLEMENT_NOTE,
  DERIVED_SYSTEM_BALANCE_NOTE,
  OPENING_ACCOUNT_REVERSE_CONFIRMATION,
  OPENING_NATURE_NOTE,
  OPENING_PARTY_REVERSE_CONFIRMATION,
  OPENING_POST_CONFIRMATION,
  SUPPLIER_OPENING_SETTLEMENT_NOTE,
} from './openingEntryCopy';

type ConfirmKind = 'post' | 'reverse' | null;

export default function OpeningEntryDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [confirmKind, setConfirmKind] = useState<ConfirmKind>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const entry = useQuery({
    queryKey: ['opening-entry', id],
    queryFn: () => getOpeningEntry(id!),
    enabled: id !== undefined,
  });

  const isPartyOpening = entry.data !== undefined && entry.data.type !== 'FinancialAccountBalance';

  // Only party openings have settlements. An account opening is never asked for
  // a summary, so the screen cannot show a fabricated one.
  const settlement = useQuery({
    queryKey: ['opening-entry-settlement', id],
    queryFn: () => getOpeningEntrySettlementSummary(id!),
    enabled: id !== undefined && isPartyOpening && entry.data?.status !== 'Draft',
    staleTime: 0,
  });

  const refresh = async () => {
    setDialogError(null);
    setConfirmKind(null);
    await queryClient.invalidateQueries({ queryKey: ['opening-entry', id] });
    await queryClient.invalidateQueries({ queryKey: ['opening-entries'] });
    await queryClient.invalidateQueries({ queryKey: ['opening-entry-settlement', id] });
    await queryClient.invalidateQueries({ queryKey: ['financial-account-summary'] });
  };

  const post = useMutation({
    mutationFn: () => postOpeningEntry(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });
  const reverse = useMutation({
    mutationFn: () => reverseOpeningEntry(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });

  if (entry.isPending) {
    return <LoadingBlock label="Açılış kaydı yükleniyor…" rows={5} />;
  }

  if (entry.isError) {
    return (
      <Alert tone="danger" title="Açılış kaydı yüklenemedi">
        {toFinanceErrorMessage(entry.error)}
      </Alert>
    );
  }

  const data = entry.data;
  const account = data.type === 'FinancialAccountBalance';
  const canEdit = data.status === 'Draft';
  const canSettle = isSettleable(data);
  const canReverse = isActivePostedOpening(data);
  const canReplace = data.status === 'Reversed' && data.reversalOfOpeningEntryId === null;
  const targetHref = openingTargetHref(data);
  const confirmPending = post.isPending || reverse.isPending;

  const settlementHref =
    data.type === 'SupplierPayable'
      ? `/payments/new?openingEntryId=${data.id}`
      : `/customer-collections/new?openingEntryId=${data.id}`;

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
        title={data.openingNumber}
        description="Açılış Kaydı Detayı"
        actions={
          <>
            {canEdit && (
              <>
                <ButtonLink to={`/opening-entries/${data.id}/edit`} variant="primary">
                  Açılış Kaydını Düzenle
                </ButtonLink>
                <Button variant="primary" onClick={() => openConfirm('post')}>
                  Kesinleştir
                </Button>
              </>
            )}
            {canSettle && (
              <ButtonLink to={settlementHref} variant="outline">
                {data.type === 'SupplierPayable' ? 'Ödeme Kaydet' : 'Tahsilat Kaydet'}
              </ButtonLink>
            )}
            {canReverse && (
              <Button variant="destructive" onClick={() => openConfirm('reverse')}>
                Ters Çevir
              </Button>
            )}
            {canReplace && (
              <ButtonLink to={`/opening-entries/new?replaceId=${data.id}`} variant="primary">
                Yenisiyle Değiştir
              </ButtonLink>
            )}
          </>
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <StatusBadge status={data.status} />
        <Badge tone="info">{OPENING_ENTRY_TYPE_LABELS[data.type]}</Badge>
        {data.status === 'Draft' && (
          <Badge tone="neutral">Taslak açılış kaydı henüz finansal hareket oluşturmaz</Badge>
        )}
      </div>

      <Alert tone="info" className="mb-4">
        {OPENING_NATURE_NOTE}
      </Alert>

      {account && (
        <Alert tone="info" className="mb-4" title="Sistem Bakiyesi">
          {DERIVED_SYSTEM_BALANCE_NOTE}
        </Alert>
      )}

      <Card className="mb-4">
        <CardHeader title="Açılış Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Açılış Numarası</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.openingNumber}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Açılış Türü</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {OPENING_ENTRY_TYPE_LABELS[data.type]}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Durum</dt>
              <dd className="mt-1">
                <StatusBadge status={data.status} />
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Açılış Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.openingDate}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">
                {account ? 'Finansal Hesap' : 'İlgili Cari'}
              </dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {targetHref === null ? (
                  openingTargetLabel(data)
                ) : (
                  <Link className="text-accent-700 hover:underline" to={targetHref}>
                    {openingTargetLabel(data)}
                  </Link>
                )}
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
              <dt className="text-xs font-medium text-neutral-500">Açılış Tutarı</dt>
              <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                {formatTry(data.amount)}
                <span className="ml-1 font-sans text-xs text-neutral-500">{data.currency}</span>
              </dd>
            </div>
            {account && data.amount < 0 && (
              <div>
                <dt className="text-xs font-medium text-neutral-500">Not</dt>
                <dd className="mt-1 text-sm text-neutral-900">
                  Negatif tutar, hesabın sistem başlangıcındaki eksi operasyonel konumunu gösterir.
                </dd>
              </div>
            )}
            <div className="sm:col-span-2">
              <dt className="text-xs font-medium text-neutral-500">Açıklama</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.description}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Oluşturulma zamanı</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {new Date(data.createdAtUtc).toLocaleString('tr-TR')}
              </dd>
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
            {data.reversalOfOpeningEntryId !== null && (
              <div>
                <dt className="text-xs font-medium text-neutral-500">Ters kaydı olduğu kayıt</dt>
                <dd className="mt-1 text-sm">
                  <Link
                    className="text-accent-700 hover:underline"
                    to={`/opening-entries/${data.reversalOfOpeningEntryId}`}
                  >
                    Orijinal açılış kaydına git
                  </Link>
                </dd>
              </div>
            )}
          </dl>
        </CardBody>
      </Card>

      {account ? (
        <Card className="mb-4">
          <CardHeader title="Kapatma Bilgisi" />
          <CardBody>
            <p className="text-sm text-neutral-600">{ACCOUNT_OPENING_NOT_SETTLEABLE_NOTE}</p>
            {data.financialAccountId !== null && (
              <p className="mt-3 text-sm">
                <Link
                  className="text-accent-700 hover:underline"
                  to={`/financial-accounts/${data.financialAccountId}`}
                >
                  Hesabın Sistem Bakiyesini görüntüle
                </Link>
              </p>
            )}
          </CardBody>
        </Card>
      ) : (
        data.status !== 'Draft' && (
          <section className="settlement-panel finance-panel mb-4" aria-label="Kapatma Özeti">
            <Card>
              <CardHeader
                title="Kapatma Özeti"
                description="Özet, sunucunun settlement-summary yanıtından gelir; React tarafında hesaplanmaz."
              />
              <CardBody>
                <p className="mb-4 text-sm text-neutral-600">
                  {data.type === 'SupplierPayable'
                    ? SUPPLIER_OPENING_SETTLEMENT_NOTE
                    : CUSTOMER_OPENING_SETTLEMENT_NOTE}
                </p>

                {settlement.isPending && (
                  <LoadingBlock label="Kapatma özeti yükleniyor…" rows={3} />
                )}
                {settlement.isError && (
                  <Alert tone="danger" title="Özet yüklenemedi">
                    {toFinanceErrorMessage(settlement.error)}
                  </Alert>
                )}

                {settlement.isSuccess && (
                  <>
                    <dl className="grid gap-3 sm:grid-cols-3">
                      <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                        <dt className="text-xs font-medium text-neutral-500">Açılış Tutarı</dt>
                        <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                          {formatTry(settlement.data.openingAmount)}
                        </dd>
                      </div>
                      <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                        <dt className="text-xs font-medium text-neutral-500">Kapatılan Tutar</dt>
                        <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                          {formatTry(
                            data.type === 'SupplierPayable'
                              ? settlement.data.postedPaymentAmount
                              : settlement.data.postedCollectionAmount,
                          )}
                        </dd>
                      </div>
                      <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                        <dt className="text-xs font-medium text-neutral-500">Kalan Tutar</dt>
                        <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                          {formatTry(settlement.data.remainingAmount)}
                        </dd>
                      </div>
                    </dl>

                    <div className="mt-3">
                      {settlement.data.isFullySettled ? (
                        <Badge tone="success">Tamamen Kapatıldı</Badge>
                      ) : (
                        <Badge tone="warning">Kısmen veya henüz kapatılmadı</Badge>
                      )}
                    </div>
                  </>
                )}
              </CardBody>
            </Card>
          </section>
        )
      )}

      <nav className="flex flex-wrap gap-x-4 gap-y-2 text-sm" aria-label="İlgili kayıtlar">
        {targetHref !== null && (
          <Link className="text-accent-700 hover:underline" to={targetHref}>
            {account ? 'İlgili hesaba git' : 'İlgili cariye git'}
          </Link>
        )}
        {data.projectId !== null && (
          <Link className="text-accent-700 hover:underline" to={`/projects/${data.projectId}`}>
            İlgili projeye git
          </Link>
        )}
        <Link className="text-accent-700 hover:underline" to="/opening-entries">
          Açılış kayıtlarına dön
        </Link>
      </nav>

      <ConfirmDialog
        open={confirmKind === 'post'}
        title={`${data.openingNumber} kesinleştirilsin mi?`}
        description={<p>{OPENING_POST_CONFIRMATION}</p>}
        confirmLabel="Açılış Kaydını Kesinleştir"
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
        title={`${data.openingNumber} ters çevrilsin mi?`}
        description={
          <p>
            {account ? OPENING_ACCOUNT_REVERSE_CONFIRMATION : OPENING_PARTY_REVERSE_CONFIRMATION}
          </p>
        }
        confirmLabel="Açılış Kaydını Ters Çevir"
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
