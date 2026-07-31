import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import ProjectCostPanel from '../finance/ProjectCostPanel';
import ProjectReceivablePanel from '../finance/ProjectReceivablePanel';
import { Badge, StatusBadge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, LoadingBlock } from '../ui/Feedback';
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
    return (
      <Alert tone="danger" title="Proje yüklenemedi">
        {toMessage(project.error)}
      </Alert>
    );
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
              <>
                <ButtonLink to={`/projects/${data.id}/edit`} variant="primary">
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
        <StatusBadge status={data.isArchived ? 'Archived' : data.status} />
        {data.isArchived && <Badge tone="neutral">Arşivlendi</Badge>}
      </div>

      {actionError !== null && (
        <Alert tone="danger" className="mb-4" title="İşlem başarısız">
          {actionError}
        </Alert>
      )}

      <Card className="mb-4">
        <CardHeader title="Proje Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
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

      <p className="mt-4">
        <Link to="/projects" className="text-sm text-accent-700 hover:underline">
          Projelere dön
        </Link>
      </p>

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
