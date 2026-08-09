import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { HardHat, Plus } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { formatTry } from '../finance/money';
import { listProjects } from '../projects/projectsApi';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  listProjectMaterialIssues,
  postProjectMaterialIssue,
  PROJECT_MATERIAL_DOCUMENT_STATUS_LABELS,
  PROJECT_MATERIAL_DOCUMENT_STATUSES,
  reverseProjectMaterialIssue,
  type ProjectMaterialDocumentStatus,
  type ProjectMaterialIssue,
  type ProjectMaterialIssueListParams,
} from './projectMaterialIssuesApi';
import { listWarehouses } from './warehousesApi';

type PendingConfirm =
  | { readonly kind: 'post'; readonly issue: ProjectMaterialIssue }
  | { readonly kind: 'reverse'; readonly issue: ProjectMaterialIssue }
  | null;

export default function ProjectMaterialIssuesListPage() {
  const queryClient = useQueryClient();

  const [projectId, setProjectId] = useState('');
  const [warehouseId, setWarehouseId] = useState('');
  const [status, setStatus] = useState<ProjectMaterialDocumentStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const [dialogError, setDialogError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: ProjectMaterialIssueListParams = {
    projectId,
    warehouseId,
    status,
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const issues = useQuery({
    queryKey: ['project-material-issues', params],
    queryFn: () => listProjectMaterialIssues(params),
  });

  const projects = useQuery({
    queryKey: ['projects', { pageSize: 200 }],
    queryFn: () => listProjects({ pageSize: 200 }),
  });

  const warehouses = useQuery({
    queryKey: ['warehouses', { includeArchived: true, pageSize: 200 }],
    queryFn: () => listWarehouses({ includeArchived: true, pageSize: 200 }),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  const refresh = async () => {
    setDialogError(null);
    setPendingConfirm(null);
    await queryClient.invalidateQueries({ queryKey: ['project-material-issues'] });
    await queryClient.invalidateQueries({ queryKey: ['project-material-issue'] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    await queryClient.invalidateQueries({ queryKey: ['project-cost-summary'] });
  };

  const post = useMutation({
    mutationFn: (id: string) => postProjectMaterialIssue(id),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: (id: string) => reverseProjectMaterialIssue(id),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const confirmPending = post.isPending || reverse.isPending;

  function openConfirm(next: PendingConfirm): void {
    setDialogError(null);
    setPendingConfirm(next);
  }

  function closeConfirm(): void {
    if (!confirmPending) {
      setDialogError(null);
      setPendingConfirm(null);
    }
  }

  return (
    <section>
      <PageHeader
        title="Projeye Malzeme Çıkışı"
        description="Depodan projeye çıkan malzemeyi kaydedin; maliyet, post edilirken depo ortalamasından donar."
        actions={
          <ButtonLink to="/inventory/project-material-issues/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Malzeme Çıkışı
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader title="Filtreler" description="Proje, depo, durum veya tarihe göre daraltın." />
        <CardBody className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-5">
          <Select
            label="Proje"
            value={projectId}
            onChange={(event) => replaceFilter(() => setProjectId(event.target.value))}
          >
            <option value="">Tüm Projeler</option>
            {projects.data?.items.map((project) => (
              <option key={project.id} value={project.id}>
                {project.code} · {project.name}
              </option>
            ))}
          </Select>

          <Select
            label="Depo"
            value={warehouseId}
            onChange={(event) => replaceFilter(() => setWarehouseId(event.target.value))}
          >
            <option value="">Tüm Depolar</option>
            {warehouses.data?.items.map((warehouse) => (
              <option key={warehouse.id} value={warehouse.id}>
                {warehouse.code} · {warehouse.name}
              </option>
            ))}
          </Select>

          <Select
            label="Durum"
            value={status}
            onChange={(event) =>
              replaceFilter(() =>
                setStatus(event.target.value as ProjectMaterialDocumentStatus | ''),
              )
            }
          >
            <option value="">Tüm Durumlar</option>
            {PROJECT_MATERIAL_DOCUMENT_STATUSES.map((value) => (
              <option key={value} value={value}>
                {PROJECT_MATERIAL_DOCUMENT_STATUS_LABELS[value]}
              </option>
            ))}
          </Select>

          <Input
            type="date"
            label="Başlangıç tarihi"
            value={fromDate}
            onChange={(event) => replaceFilter(() => setFromDate(event.target.value))}
          />

          <Input
            type="date"
            label="Bitiş tarihi"
            value={toDate}
            onChange={(event) => replaceFilter(() => setToDate(event.target.value))}
          />
        </CardBody>
      </Card>

      {issues.isPending && <LoadingBlock label="Proje malzeme çıkışları yükleniyor…" rows={6} />}
      {issues.isError && (
        <Alert tone="danger" title="Proje malzeme çıkışları yüklenemedi">
          {toMessage(issues.error)}
        </Alert>
      )}

      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {issues.isSuccess &&
        (issues.data.items.length === 0 ? (
          <EmptyState
            icon={HardHat}
            title="Proje malzeme çıkışı bulunamadı"
            description="Bu filtreye uyan çıkış yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Malzeme Çıkışı düğmesiyle yeni bir çıkış oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[52rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Çıkış No
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Proje
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Depo
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tarih
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-right">
                      Maliyet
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
                  {issues.data.items.map((issue) => (
                    <tr key={issue.id} className="border-b border-border hover:bg-neutral-25">
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/inventory/project-material-issues/${issue.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {issue.issueNumber}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">
                        <Link
                          to={`/projects/${issue.projectId}`}
                          className="text-accent-700 hover:underline"
                        >
                          {issue.projectCode} · {issue.projectName}
                        </Link>
                      </td>
                      <td className="px-4 py-2.5">
                        {issue.warehouseCode} - {issue.warehouseName}
                      </td>
                      <td className="px-4 py-2.5">{issue.issueDate}</td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(issue.totalCost)}
                      </td>
                      <td className="px-4 py-2.5">
                        <StatusBadge status={issue.status} />
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${issue.issueNumber} işlemleri`}>
                          <ActionMenuItem to={`/inventory/project-material-issues/${issue.id}`}>
                            İncele
                          </ActionMenuItem>
                          {issue.status === 'Draft' && (
                            <>
                              <ActionMenuItem
                                to={`/inventory/project-material-issues/${issue.id}/edit`}
                              >
                                Düzenle
                              </ActionMenuItem>
                              <ActionMenuItem onSelect={() => openConfirm({ kind: 'post', issue })}>
                                Kesinleştir
                              </ActionMenuItem>
                            </>
                          )}
                          {issue.status === 'Posted' && (
                            <ActionMenuItem
                              destructive
                              onSelect={() => openConfirm({ kind: 'reverse', issue })}
                            >
                              Ters Çevir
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

      {issues.isSuccess && (
        <Pager
          page={issues.data.page}
          pageSize={issues.data.pageSize}
          totalCount={issues.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={pendingConfirm?.kind === 'post'}
        title={`${pendingConfirm?.issue.issueNumber ?? ''} kesinleştirilsin mi?`}
        description={
          <p>
            Bu malzeme çıkışı kesinleştirilecek; stok azalacak ve maliyet, depo ortalaması üzerinden
            dondurularak projeye işlenecek. Değerleme başlatılmadıysa işlem reddedilir.
          </p>
        }
        confirmLabel="Çıkışı Kesinleştir"
        pendingLabel="Kesinleştiriliyor…"
        pending={post.isPending}
        error={pendingConfirm?.kind === 'post' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'post' && !post.isPending) {
            setDialogError(null);
            post.mutate(pendingConfirm.issue.id);
          }
        }}
      />

      <ConfirmDialog
        open={pendingConfirm?.kind === 'reverse'}
        title={`${pendingConfirm?.issue.issueNumber ?? ''} ters çevrilsin mi?`}
        description={
          <p>
            Bu malzeme çıkışı için eşit tutarda ters stok ve proje maliyeti kaydı oluşturulacak.
            Post edilmiş bir iade varsa ters çevirme reddedilir.
          </p>
        }
        confirmLabel="Ters Çevir"
        pendingLabel="Ters çevriliyor…"
        pending={reverse.isPending}
        tone="destructive"
        error={pendingConfirm?.kind === 'reverse' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'reverse' && !reverse.isPending) {
            setDialogError(null);
            reverse.mutate(pendingConfirm.issue.id);
          }
        }}
      />
    </section>
  );
}
