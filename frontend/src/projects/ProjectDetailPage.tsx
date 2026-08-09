import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import ProjectCostPanel from '../finance/ProjectCostPanel';
import ProjectHeadlineStats from '../finance/ProjectHeadlineStats';
import ProjectReceivablePanel from '../finance/ProjectReceivablePanel';
import { backToProject, fromHere } from '../app/backTarget';
import { Badge, StatusBadge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import { archiveProject, getProject, restoreProject } from './projectsApi';

export default function ProjectDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [actionError, setActionError] = useState<string | null>(null);
  const [confirmKind, setConfirmKind] = useState<'archive' | 'restore' | null>(null);

  const project = useQuery({
    queryKey: ['project', id],
    queryFn: () => getProject(id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setActionError(null);
    setConfirmKind(null);
    await queryClient.invalidateQueries({ queryKey: ['project', id] });
    await queryClient.invalidateQueries({ queryKey: ['projects'] });
  };

  const archive = useMutation({
    mutationFn: () => archiveProject(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const restore = useMutation({
    mutationFn: () => restoreProject(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  if (project.isPending) {
    return <LoadingBlock label="Proje yükleniyor…" rows={5} />;
  }

  if (project.isError) {
    return <PageError title="Proje yüklenemedi">{toMessage(project.error)}</PageError>;
  }

  const data = project.data;
  const confirmPending = archive.isPending || restore.isPending;

  return (
    <section>
      <PageHeader
        title={`${data.code} · ${data.name}`}
        description="Proje Detayı"
        actions={
          <>
            {!data.isArchived ? (
              // The accent belongs to the daily action below, not to editing
              // the project's own record — which is done once, at the start.
              // Archiving is rarer still, and quieter again.
              <>
                <ButtonLink
                  to={`/projects/${data.id}/edit`}
                  variant="outline"
                  {...fromHere(backToProject(data.id))}
                >
                  Düzenle
                </ButtonLink>
                <Button variant="ghost" onClick={() => setConfirmKind('archive')}>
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
        <StatusBadge status={data.isArchived ? 'Archived' : data.status} />
        {data.isArchived && <Badge tone="neutral">Arşivlendi</Badge>}
      </div>

      {actionError !== null && (
        <Alert tone="danger" className="mb-4" title="İşlem başarısız">
          {actionError}
        </Alert>
      )}

      <ProjectHeadlineStats projectId={data.id} />

      {!data.isArchived && (
        // One row, no header rule: three short buttons do not need a titled
        // panel around them, and the space belongs to the figures above.
        <Card className="mb-4">
          <CardBody className="flex flex-wrap items-center gap-2 p-3">
            <h3 className="mr-1 text-sm font-semibold text-neutral-800">Hızlı İşlemler</h3>

            {/* Issuing material to the site is the thing done most days on a
                live project, so it is the one action carrying the accent. */}
            <ButtonLink
              variant="primary"
              size="sm"
              to="/inventory/project-material-issues/new"
              {...fromHere(backToProject(data.id))}
            >
              Malzeme Çıkışı Kaydet
            </ButtonLink>
            <ButtonLink
              variant="outline"
              size="sm"
              to="/expenses/new"
              {...fromHere(backToProject(data.id))}
            >
              Gider Ekle
            </ButtonLink>
            <ButtonLink
              variant="outline"
              size="sm"
              to="/inventory/material-sales/new"
              {...fromHere(backToProject(data.id))}
            >
              Malzeme Satışı Kaydet
            </ButtonLink>
          </CardBody>
        </Card>
      )}

      <Card className="mb-4">
        <CardHeader title="Proje Bilgileri" />
        {/* Five short facts: three columns keeps them to two rows instead of
            three, without crowding the labels. */}
        <CardBody className="p-3.5">
          <dl className="grid gap-x-6 gap-y-3 sm:grid-cols-2 lg:grid-cols-3">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Durum</dt>
              <dd className="mt-1">
                <StatusBadge status={data.isArchived ? 'Archived' : data.status} />
              </dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Müşteri</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {data.customerPartyId === null ? (
                  '—'
                ) : (
                  <Link
                    to={`/parties/${data.customerPartyId}`}
                    className="text-accent-700 hover:underline"
                  >
                    {data.customerDisplayName ?? data.customerPartyId}
                  </Link>
                )}
              </dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Konum</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.location ?? '—'}</dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Başlangıç Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.startDate ?? '—'}</dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Tahmini Bitiş Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.expectedEndDate ?? '—'}</dd>
            </div>
          </dl>
        </CardBody>
      </Card>

      <ProjectCostPanel projectId={data.id} />

      <ProjectReceivablePanel projectId={data.id} />

      <ConfirmDialog
        open={confirmKind === 'archive'}
        title={`${data.code} arşivlensin mi?`}
        description={
          <p>
            Bu proje arşivlenecek. Arşivlenen proje yeni işlemlerde kullanılamaz ancak geçmiş
            raporlarda görünmeye devam eder.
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
        description={<p>Bu proje yeniden aktif kullanıma açılacak.</p>}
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
