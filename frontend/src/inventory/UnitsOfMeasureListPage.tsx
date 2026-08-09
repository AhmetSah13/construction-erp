import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Ruler } from 'lucide-react';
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
  archiveUnitOfMeasure,
  listUnitsOfMeasure,
  restoreUnitOfMeasure,
  type UnitOfMeasure,
  type UnitOfMeasureListParams,
} from './unitsOfMeasureApi';

type PendingConfirm =
  | { readonly kind: 'archive'; readonly unit: UnitOfMeasure }
  | { readonly kind: 'restore'; readonly unit: UnitOfMeasure }
  | null;

export default function UnitsOfMeasureListPage() {
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const [includeArchived, setIncludeArchived] = useState(false);
  const [page, setPage] = useState(1);
  const [actionError, setActionError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: UnitOfMeasureListParams = {
    search,
    includeArchived,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const units = useQuery({
    queryKey: ['units-of-measure', params],
    queryFn: () => listUnitsOfMeasure(params),
  });

  const archive = useMutation({
    mutationFn: archiveUnitOfMeasure,
    onSuccess: async () => {
      setActionError(null);
      setPendingConfirm(null);
      await queryClient.invalidateQueries({ queryKey: ['units-of-measure'] });
    },
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const restore = useMutation({
    mutationFn: restoreUnitOfMeasure,
    onSuccess: async () => {
      setActionError(null);
      setPendingConfirm(null);
      await queryClient.invalidateQueries({ queryKey: ['units-of-measure'] });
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
        title="Ölçü Birimleri"
        description="Ürünlerin stoklandığı ve satıldığı temel birimleri yönetin."
        actions={
          <ButtonLink to="/inventory/units-of-measure/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Birim
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader title="Filtreler" description="Kod, ad veya arşiv durumuna göre daraltın." />
        <CardBody className="flex flex-col gap-4 sm:flex-row sm:flex-wrap sm:items-end">
          <Input
            type="search"
            label="Ara"
            placeholder="Birim kodu veya adı"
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

      {units.isPending && <LoadingBlock label="Ölçü birimleri yükleniyor…" rows={6} />}
      {units.isError && (
        <Alert tone="danger" title="Ölçü birimleri yüklenemedi">
          {toMessage(units.error)}
        </Alert>
      )}

      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {units.isSuccess &&
        (units.data.items.length === 0 ? (
          <EmptyState
            icon={Ruler}
            title="Birim bulunamadı"
            description="Bu filtreye uyan ölçü birimi yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Birim düğmesiyle yeni bir birim oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[32rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Birim Kodu
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Birim Adı
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Hassasiyet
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
                  {units.data.items.map((unit) => (
                    <tr
                      key={unit.id}
                      className={
                        unit.isArchived
                          ? 'border-b border-border bg-neutral-50/80 text-neutral-600'
                          : 'border-b border-border hover:bg-neutral-25'
                      }
                    >
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/inventory/units-of-measure/${unit.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {unit.code}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{unit.name}</td>
                      <td className="px-4 py-2.5">{unit.quantityScale}</td>
                      <td className="px-4 py-2.5">
                        {unit.isArchived ? (
                          <Badge tone="neutral">Arşivlendi</Badge>
                        ) : (
                          <Badge tone="success">Aktif</Badge>
                        )}
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${unit.code} işlemleri`}>
                          <ActionMenuItem to={`/inventory/units-of-measure/${unit.id}`}>
                            İncele
                          </ActionMenuItem>
                          {!unit.isArchived && (
                            <ActionMenuItem to={`/inventory/units-of-measure/${unit.id}/edit`}>
                              Düzenle
                            </ActionMenuItem>
                          )}
                          {!unit.isArchived ? (
                            <ActionMenuItem
                              destructive
                              onSelect={() => setPendingConfirm({ kind: 'archive', unit })}
                            >
                              Arşivle
                            </ActionMenuItem>
                          ) : (
                            <ActionMenuItem
                              onSelect={() => setPendingConfirm({ kind: 'restore', unit })}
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

      {units.isSuccess && (
        <Pager
          page={units.data.page}
          pageSize={units.data.pageSize}
          totalCount={units.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={confirming && pendingConfirm?.kind === 'archive'}
        title={`${pendingConfirm?.unit.code ?? ''} arşivlensin mi?`}
        description={
          <p>
            Bu ölçü birimi arşivlenecek. Arşivlenen birim yeni ürünlere atanamaz ancak onu kullanan
            ürünlerde görünmeye devam eder.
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
            archive.mutate(pendingConfirm.unit.id);
          }
        }}
      />

      <ConfirmDialog
        open={confirming && pendingConfirm?.kind === 'restore'}
        title={`${pendingConfirm?.unit.code ?? ''} geri yüklensin mi?`}
        description={<p>Bu ölçü birimi yeniden aktif kullanıma açılacak.</p>}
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
            restore.mutate(pendingConfirm.unit.id);
          }
        }}
      />
    </section>
  );
}
