import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { PackageX, Plus } from 'lucide-react';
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
  PROJECT_MATERIAL_DOCUMENT_STATUS_LABELS,
  PROJECT_MATERIAL_DOCUMENT_STATUSES,
  type ProjectMaterialDocumentStatus,
} from './projectMaterialIssuesApi';
import {
  listProjectMaterialReturns,
  postProjectMaterialReturn,
  reverseProjectMaterialReturn,
  type ProjectMaterialReturn,
  type ProjectMaterialReturnListParams,
} from './projectMaterialReturnsApi';
import { listWarehouses } from './warehousesApi';

type PendingConfirm =
  | { readonly kind: 'post'; readonly projectReturn: ProjectMaterialReturn }
  | { readonly kind: 'reverse'; readonly projectReturn: ProjectMaterialReturn }
  | null;

export default function ProjectMaterialReturnsListPage() {
  const queryClient = useQueryClient();

  const [projectId, setProjectId] = useState('');
  const [warehouseId, setWarehouseId] = useState('');
  const [status, setStatus] = useState<ProjectMaterialDocumentStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const [dialogError, setDialogError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: ProjectMaterialReturnListParams = {
    projectId,
    warehouseId,
    status,
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const returns = useQuery({
    queryKey: ['project-material-returns', params],
    queryFn: () => listProjectMaterialReturns(params),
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
    await queryClient.invalidateQueries({ queryKey: ['project-material-returns'] });
    await queryClient.invalidateQueries({ queryKey: ['project-material-return'] });
    await queryClient.invalidateQueries({ queryKey: ['project-material-issue'] });
    await queryClient.invalidateQueries({ queryKey: ['project-material-issues'] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    await queryClient.invalidateQueries({ queryKey: ['project-cost-summary'] });
  };

  const post = useMutation({
    mutationFn: (id: string) => postProjectMaterialReturn(id),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: (id: string) => reverseProjectMaterialReturn(id),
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
        title="Projeden Malzeme İadesi"
        description="Kesinleşmiş malzeme çıkışlarına karşı kullanılmayan malzeme iadelerini yönetin."
        actions={
          <ButtonLink to="/inventory/project-material-returns/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Malzeme İadesi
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

      {returns.isPending && <LoadingBlock label="Proje malzeme iadeleri yükleniyor…" rows={6} />}
      {returns.isError && (
        <Alert tone="danger" title="Proje malzeme iadeleri yüklenemedi">
          {toMessage(returns.error)}
        </Alert>
      )}

      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {returns.isSuccess &&
        (returns.data.items.length === 0 ? (
          <EmptyState
            icon={PackageX}
            title="Proje malzeme iadesi bulunamadı"
            description="Bu filtreye uyan iade yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Malzeme İadesi düğmesiyle yeni bir iade oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[52rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      İade No
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Çıkış
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Proje
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tarih
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-right">
                      Tutar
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
                  {returns.data.items.map((projectReturn) => (
                    <tr
                      key={projectReturn.id}
                      className="border-b border-border hover:bg-neutral-25"
                    >
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/inventory/project-material-returns/${projectReturn.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {projectReturn.returnNumber}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">
                        <Link
                          to={`/inventory/project-material-issues/${projectReturn.projectMaterialIssueId}`}
                          className="text-accent-700 hover:underline"
                        >
                          {projectReturn.projectMaterialIssueNumber}
                        </Link>
                      </td>
                      <td className="px-4 py-2.5">
                        {projectReturn.projectCode} · {projectReturn.projectName}
                      </td>
                      <td className="px-4 py-2.5">{projectReturn.returnDate}</td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(projectReturn.totalCost)}
                      </td>
                      <td className="px-4 py-2.5">
                        <StatusBadge status={projectReturn.status} />
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${projectReturn.returnNumber} işlemleri`}>
                          <ActionMenuItem
                            to={`/inventory/project-material-returns/${projectReturn.id}`}
                          >
                            İncele
                          </ActionMenuItem>
                          {projectReturn.status === 'Draft' && (
                            <>
                              <ActionMenuItem
                                to={`/inventory/project-material-returns/${projectReturn.id}/edit`}
                              >
                                Düzenle
                              </ActionMenuItem>
                              <ActionMenuItem
                                onSelect={() => openConfirm({ kind: 'post', projectReturn })}
                              >
                                Kesinleştir
                              </ActionMenuItem>
                            </>
                          )}
                          {projectReturn.status === 'Posted' && (
                            <ActionMenuItem
                              destructive
                              onSelect={() => openConfirm({ kind: 'reverse', projectReturn })}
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

      {returns.isSuccess && (
        <Pager
          page={returns.data.page}
          pageSize={returns.data.pageSize}
          totalCount={returns.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={pendingConfirm?.kind === 'post'}
        title={`${pendingConfirm?.projectReturn.returnNumber ?? ''} kesinleştirilsin mi?`}
        description={
          <p>
            Bu malzeme iadesi kesinleştirilecek; stok geri girecek ve proje maliyeti, çıkışta donan
            orijinal tutar kadar azalacak.
          </p>
        }
        confirmLabel="İadeyi Kesinleştir"
        pendingLabel="Kesinleştiriliyor…"
        pending={post.isPending}
        error={pendingConfirm?.kind === 'post' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'post' && !post.isPending) {
            setDialogError(null);
            post.mutate(pendingConfirm.projectReturn.id);
          }
        }}
      />

      <ConfirmDialog
        open={pendingConfirm?.kind === 'reverse'}
        title={`${pendingConfirm?.projectReturn.returnNumber ?? ''} ters çevrilsin mi?`}
        description={
          <p>
            Bu malzeme iadesi için eşit tutarda ters stok ve proje maliyeti kaydı oluşturulacak.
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
            reverse.mutate(pendingConfirm.projectReturn.id);
          }
        }}
      />
    </section>
  );
}
