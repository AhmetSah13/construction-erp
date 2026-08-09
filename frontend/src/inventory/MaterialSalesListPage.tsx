import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, ShoppingCart } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { formatTry } from '../finance/money';
import { listParties } from '../parties/partiesApi';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  listMaterialSales,
  postMaterialSale,
  reverseMaterialSale,
  SALES_DOCUMENT_STATUS_LABELS,
  SALES_DOCUMENT_STATUSES,
  type MaterialSale,
  type MaterialSaleListParams,
  type SalesDocumentStatus,
} from './materialSalesApi';
import { listWarehouses } from './warehousesApi';

type PendingConfirm =
  | { readonly kind: 'post'; readonly sale: MaterialSale }
  | { readonly kind: 'reverse'; readonly sale: MaterialSale }
  | null;

export default function MaterialSalesListPage() {
  const queryClient = useQueryClient();

  const [customerPartyId, setCustomerPartyId] = useState('');
  const [warehouseId, setWarehouseId] = useState('');
  const [status, setStatus] = useState<SalesDocumentStatus | ''>('');
  const [page, setPage] = useState(1);
  const [dialogError, setDialogError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: MaterialSaleListParams = {
    customerPartyId,
    warehouseId,
    status,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const sales = useQuery({
    queryKey: ['material-sales', params],
    queryFn: () => listMaterialSales(params),
  });

  const customers = useQuery({
    queryKey: ['parties', { role: 'Customer', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Customer', pageSize: 200 }),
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
    await queryClient.invalidateQueries({ queryKey: ['material-sales'] });
    await queryClient.invalidateQueries({ queryKey: ['material-sale'] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    await queryClient.invalidateQueries({ queryKey: ['customer-receivables'] });
    await queryClient.invalidateQueries({ queryKey: ['customer-collections'] });
  };

  const post = useMutation({
    mutationFn: (id: string) => postMaterialSale(id),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: (id: string) => reverseMaterialSale(id),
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
        title="Malzeme Satışları"
        description="Depodan müşteriye satılan malzemeyi kaydedin; nakit, veresiye veya karma tahsilat desteklenir."
        actions={
          <ButtonLink to="/inventory/material-sales/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Malzeme Satışı
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader title="Filtreler" description="Müşteri, depo veya duruma göre daraltın." />
        <CardBody className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          <Select
            label="Müşteri"
            value={customerPartyId}
            onChange={(event) => replaceFilter(() => setCustomerPartyId(event.target.value))}
          >
            <option value="">Tüm Müşteriler</option>
            {customers.data?.items.map((party) => (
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
              replaceFilter(() => setStatus(event.target.value as SalesDocumentStatus | ''))
            }
          >
            <option value="">Tüm Durumlar</option>
            {SALES_DOCUMENT_STATUSES.map((value) => (
              <option key={value} value={value}>
                {SALES_DOCUMENT_STATUS_LABELS[value]}
              </option>
            ))}
          </Select>
        </CardBody>
      </Card>

      {sales.isPending && <LoadingBlock label="Malzeme satışları yükleniyor…" rows={6} />}
      {sales.isError && (
        <Alert tone="danger" title="Malzeme satışları yüklenemedi">
          {toMessage(sales.error)}
        </Alert>
      )}

      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {sales.isSuccess &&
        (sales.data.items.length === 0 ? (
          <EmptyState
            icon={ShoppingCart}
            title="Malzeme satışı bulunamadı"
            description="Bu filtreye uyan satış yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Malzeme Satışı düğmesiyle yeni bir satış oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[56rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Satış No
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Müşteri
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Depo
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tarih
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-right">
                      Toplam
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-right">
                      Nakit
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-right">
                      Veresiye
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
                  {sales.data.items.map((sale) => (
                    <tr key={sale.id} className="border-b border-border hover:bg-neutral-25">
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/inventory/material-sales/${sale.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {sale.saleNumber}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{sale.customerName}</td>
                      <td className="px-4 py-2.5">
                        {sale.warehouseCode} - {sale.warehouseName}
                      </td>
                      <td className="px-4 py-2.5">{sale.saleDate}</td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(sale.totalAmount)}
                      </td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(sale.cashAmount)}
                      </td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(sale.creditAmount)}
                      </td>
                      <td className="px-4 py-2.5">
                        <StatusBadge status={sale.status} />
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${sale.saleNumber} işlemleri`}>
                          <ActionMenuItem to={`/inventory/material-sales/${sale.id}`}>
                            İncele
                          </ActionMenuItem>
                          {sale.status === 'Draft' && (
                            <>
                              <ActionMenuItem to={`/inventory/material-sales/${sale.id}/edit`}>
                                Düzenle
                              </ActionMenuItem>
                              <ActionMenuItem onSelect={() => openConfirm({ kind: 'post', sale })}>
                                Kesinleştir
                              </ActionMenuItem>
                            </>
                          )}
                          {sale.status === 'Posted' && (
                            <>
                              <ActionMenuItem
                                to={`/inventory/customer-returns/new?materialSaleId=${sale.id}`}
                              >
                                Müşteri İadesi Oluştur
                              </ActionMenuItem>
                              <ActionMenuItem
                                destructive
                                onSelect={() => openConfirm({ kind: 'reverse', sale })}
                              >
                                Ters Çevir
                              </ActionMenuItem>
                            </>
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

      {sales.isSuccess && (
        <Pager
          page={sales.data.page}
          pageSize={sales.data.pageSize}
          totalCount={sales.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={pendingConfirm?.kind === 'post'}
        title={`${pendingConfirm?.sale.saleNumber ?? ''} kesinleştirilsin mi?`}
        description={
          <p>
            Bu malzeme satışı kesinleştirilecek; stok azalacak, müşteri alacağı oluşacak ve nakit
            tutar varsa aynı anda tahsilat kaydedilecek. Değerleme başlatılmadıysa işlem reddedilir.
          </p>
        }
        confirmLabel="Satışı Kesinleştir"
        pendingLabel="Kesinleştiriliyor…"
        pending={post.isPending}
        error={pendingConfirm?.kind === 'post' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'post' && !post.isPending) {
            setDialogError(null);
            post.mutate(pendingConfirm.sale.id);
          }
        }}
      />

      <ConfirmDialog
        open={pendingConfirm?.kind === 'reverse'}
        title={`${pendingConfirm?.sale.saleNumber ?? ''} ters çevrilsin mi?`}
        description={
          <p>
            Bu satışın stoğu, alacağı ve varsa tahsilatı ters çevrilecek. Post edilmiş bir müşteri
            iadesi veya satışın kendisinin oluşturmadığı bir tahsilat varsa işlem reddedilir.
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
            reverse.mutate(pendingConfirm.sale.id);
          }
        }}
      />
    </section>
  );
}
