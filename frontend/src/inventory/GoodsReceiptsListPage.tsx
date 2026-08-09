import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { PackageSearch, Plus } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { listParties } from '../parties/partiesApi';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { formatTry } from '../finance/money';
import {
  GOODS_RECEIPT_STATUSES,
  GOODS_RECEIPT_STATUS_LABELS,
  listGoodsReceipts,
  postGoodsReceipt,
  reverseGoodsReceipt,
  type GoodsReceipt,
  type GoodsReceiptListParams,
  type GoodsReceiptStatus,
} from './goodsReceiptsApi';
import { listWarehouses } from './warehousesApi';

type PendingConfirm =
  | { readonly kind: 'post'; readonly receipt: GoodsReceipt }
  | { readonly kind: 'reverse'; readonly receipt: GoodsReceipt }
  | null;

export default function GoodsReceiptsListPage() {
  const queryClient = useQueryClient();

  const [supplierPartyId, setSupplierPartyId] = useState('');
  const [warehouseId, setWarehouseId] = useState('');
  const [status, setStatus] = useState<GoodsReceiptStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const [dialogError, setDialogError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: GoodsReceiptListParams = {
    supplierPartyId,
    warehouseId,
    status,
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const receipts = useQuery({
    queryKey: ['goods-receipts', params],
    queryFn: () => listGoodsReceipts(params),
  });

  const suppliers = useQuery({
    queryKey: ['parties', { role: 'Supplier', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Supplier', pageSize: 200 }),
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
    await queryClient.invalidateQueries({ queryKey: ['goods-receipts'] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
  };

  const post = useMutation({
    mutationFn: (id: string) => postGoodsReceipt(id),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: (id: string) => reverseGoodsReceipt(id),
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
        title="Mal Girişleri"
        description="Tedarikçiden gelen mal girişlerini oluşturun, kesinleştirin ve izleyin."
        actions={
          <ButtonLink to="/inventory/goods-receipts/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Mal Girişi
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
            onChange={(event) => replaceFilter(() => setSupplierPartyId(event.target.value))}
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
              replaceFilter(() => setStatus(event.target.value as GoodsReceiptStatus | ''))
            }
          >
            <option value="">Tüm Durumlar</option>
            {GOODS_RECEIPT_STATUSES.map((value) => (
              <option key={value} value={value}>
                {GOODS_RECEIPT_STATUS_LABELS[value]}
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

      {receipts.isPending && <LoadingBlock label="Mal girişleri yükleniyor…" rows={6} />}
      {receipts.isError && (
        <Alert tone="danger" title="Mal girişleri yüklenemedi">
          {toMessage(receipts.error)}
        </Alert>
      )}

      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {receipts.isSuccess &&
        (receipts.data.items.length === 0 ? (
          <EmptyState
            icon={PackageSearch}
            title="Mal girişi bulunamadı"
            description="Bu filtreye uyan mal girişi yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Mal Girişi düğmesiyle yeni bir mal girişi oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[52rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Belge No
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tarih
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tedarikçi
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Depo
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
                  {receipts.data.items.map((receipt) => (
                    <tr key={receipt.id} className="border-b border-border hover:bg-neutral-25">
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/inventory/goods-receipts/${receipt.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {receipt.receiptNumber}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{receipt.receiptDate}</td>
                      <td className="px-4 py-2.5">{receipt.supplierDisplayName}</td>
                      <td className="px-4 py-2.5">{receipt.warehouseCode}</td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(receipt.totalAmount)}
                      </td>
                      <td className="px-4 py-2.5">
                        <StatusBadge status={receipt.status} />
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${receipt.receiptNumber} işlemleri`}>
                          <ActionMenuItem to={`/inventory/goods-receipts/${receipt.id}`}>
                            İncele
                          </ActionMenuItem>
                          {receipt.status === 'Draft' && (
                            <>
                              <ActionMenuItem to={`/inventory/goods-receipts/${receipt.id}/edit`}>
                                Düzenle
                              </ActionMenuItem>
                              <ActionMenuItem
                                onSelect={() => openConfirm({ kind: 'post', receipt })}
                              >
                                Kesinleştir
                              </ActionMenuItem>
                            </>
                          )}
                          {receipt.status === 'Posted' && (
                            <ActionMenuItem
                              destructive
                              onSelect={() => openConfirm({ kind: 'reverse', receipt })}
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

      {receipts.isSuccess && (
        <Pager
          page={receipts.data.page}
          pageSize={receipts.data.pageSize}
          totalCount={receipts.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={pendingConfirm?.kind === 'post'}
        title={`${pendingConfirm?.receipt.receiptNumber ?? ''} kesinleştirilsin mi?`}
        description={
          <p>
            Bu mal girişi kesinleştirilecek; stok girişi yapılacak ve tedarikçiye borç hareketi
            oluşturulacak. Kesinleşen belge doğrudan düzenlenemez.
          </p>
        }
        confirmLabel="Mal Girişini Kesinleştir"
        pendingLabel="Kesinleştiriliyor…"
        pending={post.isPending}
        error={pendingConfirm?.kind === 'post' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'post' && !post.isPending) {
            setDialogError(null);
            post.mutate(pendingConfirm.receipt.id);
          }
        }}
      />

      <ConfirmDialog
        open={pendingConfirm?.kind === 'reverse'}
        title={`${pendingConfirm?.receipt.receiptNumber ?? ''} ters çevrilsin mi?`}
        description={
          <p>
            Bu mal girişi için eşit tutarda ters stok ve borç kaydı oluşturulacak. Açık bir
            tedarikçi iadesi veya ters çevrilmemiş ödeme varsa işlem reddedilir.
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
            reverse.mutate(pendingConfirm.receipt.id);
          }
        }}
      />
    </section>
  );
}
