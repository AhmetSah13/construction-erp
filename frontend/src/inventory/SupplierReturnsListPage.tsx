import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { PackageX, Plus } from 'lucide-react';
import { useState } from 'react';
import { Link, useLocation } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { fromHere } from '../app/backTarget';
import { useUrlFilters } from '../app/urlFilters';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { formatTry } from '../finance/money';
import { listParties } from '../parties/partiesApi';
import { SUPPLIER_RETURN_HELP } from '../purchasing/purchasingCopy';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  listSupplierReturns,
  postSupplierReturn,
  reverseSupplierReturn,
  SUPPLIER_RETURN_STATUS_LABELS,
  SUPPLIER_RETURN_STATUSES,
  type SupplierReturn,
  type SupplierReturnListParams,
  type SupplierReturnStatus,
} from './supplierReturnsApi';
import { listWarehouses } from './warehousesApi';

type PendingConfirm =
  | { readonly kind: 'post'; readonly supplierReturn: SupplierReturn }
  | { readonly kind: 'reverse'; readonly supplierReturn: SupplierReturn }
  | null;

export default function SupplierReturnsListPage() {
  const queryClient = useQueryClient();

  // Filters and page live in the address bar, so an iade opened from here
  // returns to the list as the reader left it.
  const { filters, setFilters, pushFilters } = useUrlFilters([
    'tedarikci',
    'depo',
    'durum',
    'baslangic',
    'bitis',
    'sayfa',
  ]);

  const supplierPartyId = filters.tedarikci;
  const warehouseId = filters.depo;
  const status = filters.durum as SupplierReturnStatus | '';
  const fromDate = filters.baslangic;
  const toDate = filters.bitis;
  const page = Number.parseInt(filters.sayfa, 10) || 1;

  const [dialogError, setDialogError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: SupplierReturnListParams = {
    supplierPartyId,
    warehouseId,
    status,
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const returns = useQuery({
    queryKey: ['supplier-returns', params],
    queryFn: () => listSupplierReturns(params),
  });

  const suppliers = useQuery({
    queryKey: ['parties', { role: 'Supplier', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Supplier', pageSize: 200 }),
  });

  const warehouses = useQuery({
    queryKey: ['warehouses', { includeArchived: true, pageSize: 200 }],
    queryFn: () => listWarehouses({ includeArchived: true, pageSize: 200 }),
  });

  // Narrowing the list always returns to its first page.
  function replaceFilter(next: Record<string, string>): void {
    setFilters({ ...next, sayfa: '' });
  }

  const setPage = (next: number) => pushFilters({ sayfa: next === 1 ? '' : String(next) });

  const { pathname, search: queryString } = useLocation();
  const origin = fromHere({ to: `${pathname}${queryString}`, label: 'Tedarikçi İadelerine dön' });

  const refresh = async () => {
    setDialogError(null);
    setPendingConfirm(null);
    await queryClient.invalidateQueries({ queryKey: ['supplier-returns'] });
    await queryClient.invalidateQueries({ queryKey: ['goods-receipt'] });
    await queryClient.invalidateQueries({ queryKey: ['goods-receipts'] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    await queryClient.invalidateQueries({ queryKey: ['expense-settlement'] });
  };

  const post = useMutation({
    mutationFn: (id: string) => postSupplierReturn(id),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: (id: string) => reverseSupplierReturn(id),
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
        title="Tedarikçi İadeleri"
        description={`${SUPPLIER_RETURN_HELP} İade kesinleştiğinde stok çıkar ve tedarikçiye olan borç azalır.`}
        actions={
          <ButtonLink to="/inventory/supplier-returns/new" variant="primary" {...origin}>
            <Plus className="size-4" aria-hidden="true" />
            Yeni Tedarikçi İadesi
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader
          title="Filtreler"
          description="Tedarikçi, depo, durum veya tarihe göre daraltın."
        />
        <CardBody className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-5">
          <Select
            label="Tedarikçi"
            value={supplierPartyId}
            onChange={(event) => replaceFilter({ tedarikci: event.target.value })}
          >
            <option value="">Tüm Tedarikçiler</option>
            {suppliers.data?.items.map((party) => (
              <option key={party.id} value={party.id}>
                {party.displayName}
              </option>
            ))}
          </Select>

          <Select
            label="Depo"
            value={warehouseId}
            onChange={(event) => replaceFilter({ depo: event.target.value })}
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
            onChange={(event) => replaceFilter({ durum: event.target.value })}
          >
            <option value="">Tüm Durumlar</option>
            {SUPPLIER_RETURN_STATUSES.map((value) => (
              <option key={value} value={value}>
                {SUPPLIER_RETURN_STATUS_LABELS[value]}
              </option>
            ))}
          </Select>

          <Input
            type="date"
            label="Başlangıç tarihi"
            value={fromDate}
            onChange={(event) => replaceFilter({ baslangic: event.target.value })}
          />

          <Input
            type="date"
            label="Bitiş tarihi"
            value={toDate}
            onChange={(event) => replaceFilter({ bitis: event.target.value })}
          />
        </CardBody>
      </Card>

      {returns.isPending && <LoadingBlock label="Tedarikçi iadeleri yükleniyor…" rows={6} />}
      {returns.isError && (
        <Alert tone="danger" title="Tedarikçi iadeleri yüklenemedi">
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
            title="Tedarikçi iadesi bulunamadı"
            description="Bu filtreye uyan iade yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Tedarikçi İadesi düğmesiyle yeni bir iade oluşturabilirsiniz."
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
                      Mal Girişi
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tarih
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tedarikçi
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
                  {returns.data.items.map((supplierReturn) => (
                    <tr
                      key={supplierReturn.id}
                      className="border-b border-border hover:bg-neutral-25"
                    >
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/inventory/supplier-returns/${supplierReturn.id}`}
                          {...origin}
                          className="text-accent-700 hover:underline"
                        >
                          {supplierReturn.returnNumber}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">
                        <Link
                          to={`/inventory/goods-receipts/${supplierReturn.goodsReceiptId}`}
                          className="text-accent-700 hover:underline"
                        >
                          {supplierReturn.goodsReceiptNumber}
                        </Link>
                      </td>
                      <td className="px-4 py-2.5">{supplierReturn.returnDate}</td>
                      <td className="px-4 py-2.5">{supplierReturn.supplierDisplayName}</td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(supplierReturn.totalAmount)}
                      </td>
                      <td className="px-4 py-2.5">
                        <StatusBadge status={supplierReturn.status} />
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${supplierReturn.returnNumber} işlemleri`}>
                          <ActionMenuItem
                            to={`/inventory/supplier-returns/${supplierReturn.id}`}
                            {...origin}
                          >
                            İncele
                          </ActionMenuItem>
                          {supplierReturn.status === 'Draft' && (
                            <>
                              <ActionMenuItem
                                to={`/inventory/supplier-returns/${supplierReturn.id}/edit`}
                                {...origin}
                              >
                                Düzenle
                              </ActionMenuItem>
                              <ActionMenuItem
                                onSelect={() => openConfirm({ kind: 'post', supplierReturn })}
                              >
                                Kesinleştir
                              </ActionMenuItem>
                            </>
                          )}
                          {supplierReturn.status === 'Posted' && (
                            <ActionMenuItem
                              destructive
                              onSelect={() => openConfirm({ kind: 'reverse', supplierReturn })}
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
        title={`${pendingConfirm?.supplierReturn.returnNumber ?? ''} kesinleştirilsin mi?`}
        description={
          <p>
            Bu tedarikçi iadesi kesinleştirilecek; stok çıkışı yapılacak ve tedarikçi borcuna iade
            kredisi işlenecek. Kesinleşen belge doğrudan düzenlenemez.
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
            post.mutate(pendingConfirm.supplierReturn.id);
          }
        }}
      />

      <ConfirmDialog
        open={pendingConfirm?.kind === 'reverse'}
        title={`${pendingConfirm?.supplierReturn.returnNumber ?? ''} ters çevrilsin mi?`}
        description={
          <p>
            Bu tedarikçi iadesi için eşit tutarda ters stok ve borç kredisi kaydı oluşturulacak.
            Kredi, mal girişinin kalan borcuna geri eklenir.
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
            reverse.mutate(pendingConfirm.supplierReturn.id);
          }
        }}
      />
    </section>
  );
}
