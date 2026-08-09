import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { FolderKanban, Plus } from 'lucide-react';
import { useState } from 'react';
import { Link, useLocation } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { fromHere } from '../app/backTarget';
import { useUrlFilters } from '../app/urlFilters';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { Badge, StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Checkbox, Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  archiveProject,
  listProjects,
  PROJECT_STATUS_LABELS,
  PROJECT_STATUSES,
  restoreProject,
  type Project,
  type ProjectListParams,
  type ProjectStatus,
} from './projectsApi';

type PendingConfirm =
  | { readonly kind: 'archive'; readonly project: Project }
  | { readonly kind: 'restore'; readonly project: Project }
  | null;

export default function ProjectsListPage() {
  const queryClient = useQueryClient();

  // Search, filter and page live in the address bar, so returning from a
  // project lands on the list the reader actually left.
  const { filters, setFilters, pushFilters } = useUrlFilters(['q', 'durum', 'arsiv', 'sayfa']);

  const search = filters.q;
  const status = filters.durum as ProjectStatus | '';
  const includeArchived = filters.arsiv === '1';
  const page = Number.parseInt(filters.sayfa, 10) || 1;

  const [actionError, setActionError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: ProjectListParams = {
    search,
    status,
    includeArchived,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const projects = useQuery({
    queryKey: ['projects', params],
    queryFn: () => listProjects(params),
  });

  const archive = useMutation({
    mutationFn: archiveProject,
    onSuccess: async () => {
      setActionError(null);
      setPendingConfirm(null);
      await queryClient.invalidateQueries({ queryKey: ['projects'] });
    },
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const restore = useMutation({
    mutationFn: restoreProject,
    onSuccess: async () => {
      setActionError(null);
      setPendingConfirm(null);
      await queryClient.invalidateQueries({ queryKey: ['projects'] });
    },
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  // Narrowing the list always returns to its first page: page 4 of the old
  // result set means nothing once the filter changed.
  function replaceFilter(next: Record<string, string>): void {
    setFilters({ ...next, sayfa: '' });
  }

  const setPage = (next: number) => pushFilters({ sayfa: next === 1 ? '' : String(next) });

  // The list as it stands right now, so a project opened from here knows the
  // exact address to send the reader back to.
  const { pathname, search: queryString } = useLocation();
  const origin = fromHere({ to: `${pathname}${queryString}`, label: 'Projelere dön' });

  const confirming = pendingConfirm !== null;
  const confirmPending =
    pendingConfirm?.kind === 'archive'
      ? archive.isPending
      : pendingConfirm?.kind === 'restore'
        ? restore.isPending
        : false;

  return (
    <section>
      <PageHeader
        title="Projeler"
        description="Şantiye ve proje kayıtlarını yönetin."
        actions={
          <ButtonLink to="/projects/new" variant="primary" {...origin}>
            <Plus className="size-4" aria-hidden="true" />
            Yeni Proje
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader title="Filtreler" description="Kod, ad, konum veya duruma göre daraltın." />
        <CardBody className="flex flex-col gap-4 sm:flex-row sm:flex-wrap sm:items-end">
          <Input
            type="search"
            label="Ara"
            placeholder="Proje kodu, adı veya konum"
            value={search}
            className="min-w-0 flex-1 sm:min-w-56"
            onChange={(event) => replaceFilter({ q: event.target.value })}
          />

          <Select
            label="Durum"
            value={status}
            className="min-w-0 sm:w-48"
            onChange={(event) => replaceFilter({ durum: event.target.value })}
          >
            <option value="">Tüm Durumlar</option>
            {PROJECT_STATUSES.map((value) => (
              <option key={value} value={value}>
                {PROJECT_STATUS_LABELS[value]}
              </option>
            ))}
          </Select>

          <Checkbox
            label="Arşivlenenleri Göster"
            checked={includeArchived}
            className="pb-2"
            onChange={(event) => replaceFilter({ arsiv: event.target.checked ? '1' : '' })}
          />
        </CardBody>
      </Card>

      {actionError !== null && (
        <Alert tone="danger" className="mb-4" title="İşlem başarısız">
          {actionError}
        </Alert>
      )}

      {projects.isPending && <LoadingBlock label="Projeler yükleniyor…" rows={6} />}
      {projects.isError && (
        <Alert tone="danger" title="Projeler yüklenemedi">
          {toMessage(projects.error)}
        </Alert>
      )}

      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {projects.isSuccess &&
        (projects.data.items.length === 0 ? (
          <EmptyState
            icon={FolderKanban}
            title="Proje bulunamadı"
            description="Bu filtreye uyan proje yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Proje düğmesiyle yeni bir proje oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[40rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Proje Kodu
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Proje Adı
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Müşteri
                    </th>
                    <th scope="col" className="hidden px-4 py-2.5 md:table-cell">
                      Konum
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Durum
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-right">
                      İşlemler
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {projects.data.items.map((project) => (
                    <tr
                      key={project.id}
                      className={
                        project.isArchived
                          ? 'border-b border-border bg-neutral-50/80 text-neutral-600'
                          : 'border-b border-border hover:bg-neutral-25'
                      }
                    >
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <div className="flex flex-wrap items-center gap-2">
                          <Link
                            to={`/projects/${project.id}`}
                            {...origin}
                            className="text-accent-700 hover:underline"
                          >
                            {project.code}
                          </Link>
                          {project.isArchived && <Badge tone="neutral">Arşivlendi</Badge>}
                        </div>
                      </th>
                      <td className="px-4 py-2.5">{project.name}</td>
                      <td className="px-4 py-2.5">{project.customerDisplayName ?? '—'}</td>
                      <td className="hidden px-4 py-2.5 md:table-cell">
                        {project.location ?? '—'}
                      </td>
                      <td className="px-4 py-2.5">
                        <StatusBadge status={project.isArchived ? 'Archived' : project.status} />
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${project.code} işlemleri`}>
                          <ActionMenuItem to={`/projects/${project.id}`} {...origin}>
                            İncele
                          </ActionMenuItem>
                          {!project.isArchived && (
                            <ActionMenuItem to={`/projects/${project.id}/edit`} {...origin}>
                              Düzenle
                            </ActionMenuItem>
                          )}
                          {!project.isArchived ? (
                            <ActionMenuItem
                              destructive
                              onSelect={() => setPendingConfirm({ kind: 'archive', project })}
                            >
                              Arşivle
                            </ActionMenuItem>
                          ) : (
                            <ActionMenuItem
                              onSelect={() => setPendingConfirm({ kind: 'restore', project })}
                            >
                              Geri Yükle
                            </ActionMenuItem>
                          )}
                        </ActionMenu>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        ))}

      {projects.isSuccess && (
        <Pager
          page={projects.data.page}
          pageSize={projects.data.pageSize}
          totalCount={projects.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={confirming && pendingConfirm?.kind === 'archive'}
        title={`${pendingConfirm?.project.code ?? ''} arşivlensin mi?`}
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
            setPendingConfirm(null);
          }
        }}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'archive') {
            archive.mutate(pendingConfirm.project.id);
          }
        }}
      />

      <ConfirmDialog
        open={confirming && pendingConfirm?.kind === 'restore'}
        title={`${pendingConfirm?.project.code ?? ''} geri yüklensin mi?`}
        description={<p>Bu proje yeniden aktif kullanıma açılacak.</p>}
        confirmLabel="Geri Yükle"
        pendingLabel="Geri yükleniyor…"
        pending={confirmPending}
        onCancel={() => {
          if (!confirmPending) {
            setPendingConfirm(null);
          }
        }}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'restore') {
            restore.mutate(pendingConfirm.project.id);
          }
        }}
      />
    </section>
  );
}
