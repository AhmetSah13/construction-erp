import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import PartyStatementPanel from '../finance/PartyStatementPanel';
import { Badge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { archiveParty, getParty, restoreParty } from './partiesApi';
import { hasSupplierStatementRole, PARTY_KIND_LABELS, PARTY_ROLE_LABELS } from './partyLabels';

export default function PartyDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [actionError, setActionError] = useState<string | null>(null);
  const [confirmKind, setConfirmKind] = useState<'archive' | 'restore' | null>(null);

  const party = useQuery({
    queryKey: ['party', id],
    queryFn: () => getParty(id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setActionError(null);
    setConfirmKind(null);
    await queryClient.invalidateQueries({ queryKey: ['party', id] });
    await queryClient.invalidateQueries({ queryKey: ['parties'] });
  };

  const archive = useMutation({
    mutationFn: () => archiveParty(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const restore = useMutation({
    mutationFn: () => restoreParty(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  if (party.isPending) {
    return <LoadingBlock label="Cari yükleniyor…" rows={5} />;
  }

  if (party.isError) {
    return (
      <Alert tone="danger" title="Cari yüklenemedi">
        {toMessage(party.error)}
      </Alert>
    );
  }

  const data = party.data;
  const confirmPending = archive.isPending || restore.isPending;
  const showStatement = hasSupplierStatementRole(data.roles);

  return (
    <section>
      <PageHeader
        title={data.displayName}
        description="Cari Detayı"
        actions={
          <>
            {!data.isArchived ? (
              <>
                <ButtonLink to={`/parties/${data.id}/edit`} variant="primary">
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
            )}
          </>
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <Badge tone="info">{PARTY_KIND_LABELS[data.kind]}</Badge>
        {data.roles.map((role) => (
          <Badge key={role} tone="neutral">
            {PARTY_ROLE_LABELS[role]}
          </Badge>
        ))}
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
        <CardHeader title="Cari Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Cari Türü</dt>
              <dd className="mt-1 text-sm text-neutral-900">{PARTY_KIND_LABELS[data.kind]}</dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Cari Rolleri</dt>
              <dd className="mt-1 flex flex-wrap gap-1">
                {data.roles.map((role) => (
                  <Badge key={role} tone="info">
                    {PARTY_ROLE_LABELS[role]}
                  </Badge>
                ))}
              </dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Vergi / T.C. Kimlik Numarası</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.taxNumber ?? '—'}</dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Vergi Dairesi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.taxOffice ?? '—'}</dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">E-posta</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.email ?? '—'}</dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Telefon</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.phone ?? '—'}</dd>
            </div>

            <div className="sm:col-span-2">
              <dt className="text-xs font-medium text-neutral-500">Adres</dt>
              <dd className="mt-1 text-sm whitespace-pre-wrap text-neutral-900">
                {data.address ?? '—'}
              </dd>
            </div>
          </dl>
        </CardBody>
      </Card>

      {showStatement ? (
        <PartyStatementPanel partyId={data.id} />
      ) : (
        <Alert tone="info" className="mb-4" title="Cari ekstresi">
          Cari ekstresi yalnızca tedarikçi veya taşeron rollerine sahip cariler için gösterilir.
        </Alert>
      )}

      <p className="mt-4">
        <Link to="/parties" className="text-sm text-accent-700 hover:underline">
          Carilere dön
        </Link>
      </p>

      <ConfirmDialog
        open={confirmKind === 'archive'}
        title={`${data.displayName} arşivlensin mi?`}
        description={
          <p>
            Bu cari arşivlenecek. Yeni proje ve finans işlemlerinde kullanılamaz ancak geçmiş kayıt
            ve raporlarda görünmeye devam eder.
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
        title={`${data.displayName} geri yüklensin mi?`}
        description={<p>Bu cari yeniden aktif kullanıma açılacak.</p>}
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
