import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Warehouse as WarehouseIcon } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { Badge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Checkbox, Input } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  archiveWarehouse,
  listWarehouses,
  restoreWarehouse,
  type Warehouse,
  type WarehouseListParams,
} from './warehousesApi';

type PendingConfirm =
  | { readonly kind: 'archive'; readonly warehouse: Warehouse }
  | { readonly kind: 'restore'; readonly warehouse: Warehouse }
  | null;

export default function WarehousesListPage() {
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const [includeArchived, setIncludeArchived] = useState(false);
  const [page, setPage] = useState(1);
  const [actionError, setActionError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: WarehouseListParams = {
    search,
    includeArchived,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const warehouses = useQuery({
    queryKey: ['warehouses', params],
    queryFn: () => listWarehouses(params),
  });

  const archive = useMutation({
    mutationFn: archiveWarehouse,
    onSuccess: async () => {
      setActionError(null);
      setPendingConfirm(null);
      await queryClient.invalidateQueries({ queryKey: ['warehouses'] });
    },
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const restore = useMutation({
    mutationFn: restoreWarehouse,
    onSuccess: async () => {
      setActionError(null);
      setPendingConfirm(null);
      await queryClient.invalidateQueries({ queryKey: ['warehouses'] });
    },
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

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
        title="Depolar"
        description="Malzemelerin depolandığı konumları yönetin."
        actions={
          <ButtonLink to="/inventory/warehouses/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Depo
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader title="Filtreler" description="Kod, ad veya arşiv durumuna göre daraltın." />
        <CardBody className="flex flex-col gap-4 sm:flex-row sm:flex-wrap sm:items-end">
          <Input
            type="search"
            label="Ara"
            placeholder="Depo kodu veya adı"
            value={search}
            className="min-w-0 flex-1 sm:min-w-56"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />

          <Checkbox
            label="Arşivlenenleri Göster"
            checked={includeArchived}
            className="pb-2"
            onChange={(event) => replaceFilter(() => setIncludeArchived(event.target.checked))}
          />
        </CardBody>
      </Card>

      {actionError !== null && (
        <Alert tone="danger" className="mb-4" title="İşlem başarısız">
          {actionError}
        </Alert>
      )}

      {warehouses.isPending && <LoadingBlock label="Depolar yükleniyor…" rows={6} />}
      {warehouses.isError && (
        <Alert tone="danger" title="Depolar yüklenemedi">
          {toMessage(warehouses.error)}
        </Alert>
      )}

      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {warehouses.isSuccess &&
        (warehouses.data.items.length === 0 ? (
          <EmptyState
            icon={WarehouseIcon}
            title="Depo bulunamadı"
            description="Bu filtreye uyan depo yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Depo düğmesiyle yeni bir depo oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[32rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Depo Kodu
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Depo Adı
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
                  {warehouses.data.items.map((warehouse) => (
                    <tr
                      key={warehouse.id}
                      className={
                        warehouse.isArchived
                          ? 'border-b border-border bg-neutral-50/80 text-neutral-600'
                          : 'border-b border-border hover:bg-neutral-25'
                      }
                    >
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/inventory/warehouses/${warehouse.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {warehouse.code}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{warehouse.name}</td>
                      <td className="px-4 py-2.5">
                        {warehouse.isArchived ? (
                          <Badge tone="neutral">Arşivlendi</Badge>
                        ) : (
                          <Badge tone="success">Aktif</Badge>
                        )}
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${warehouse.code} işlemleri`}>
                          <ActionMenuItem to={`/inventory/warehouses/${warehouse.id}`}>
                            İncele
                          </ActionMenuItem>
                          {!warehouse.isArchived && (
                            <ActionMenuItem to={`/inventory/warehouses/${warehouse.id}/edit`}>
                              Düzenle
                            </ActionMenuItem>
                          )}
                          {!warehouse.isArchived ? (
                            <ActionMenuItem
                              destructive
                              onSelect={() => setPendingConfirm({ kind: 'archive', warehouse })}
                            >
                              Arşivle
                            </ActionMenuItem>
                          ) : (
                            <ActionMenuItem
                              onSelect={() => setPendingConfirm({ kind: 'restore', warehouse })}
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

      {warehouses.isSuccess && (
        <Pager
          page={warehouses.data.page}
          pageSize={warehouses.data.pageSize}
          totalCount={warehouses.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={confirming && pendingConfirm?.kind === 'archive'}
        title={`${pendingConfirm?.warehouse.code ?? ''} arşivlensin mi?`}
        description={
          <p>
            Bu depo arşivlenecek. Arşivlenen depo yeni işlemlerde kullanılamaz ancak kayıtlı
            verilerde görünmeye devam eder.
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
            archive.mutate(pendingConfirm.warehouse.id);
          }
        }}
      />

      <ConfirmDialog
        open={confirming && pendingConfirm?.kind === 'restore'}
        title={`${pendingConfirm?.warehouse.code ?? ''} geri yüklensin mi?`}
        description={<p>Bu depo yeniden aktif kullanıma açılacak.</p>}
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
            restore.mutate(pendingConfirm.warehouse.id);
          }
        }}
      />
    </section>
  );
}
