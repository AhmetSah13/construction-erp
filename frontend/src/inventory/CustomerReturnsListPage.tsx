import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { PackageX, Plus } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { formatTry } from '../finance/money';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  CUSTOMER_RETURN_STATUS_LABELS,
  listCustomerReturns,
  postCustomerReturn,
  reverseCustomerReturn,
  type CustomerReturn,
  type CustomerReturnListParams,
} from './customerReturnsApi';
import { SALES_DOCUMENT_STATUSES, type SalesDocumentStatus } from './materialSalesApi';
import { listWarehouses } from './warehousesApi';

type PendingConfirm =
  | { readonly kind: 'post'; readonly customerReturn: CustomerReturn }
  | { readonly kind: 'reverse'; readonly customerReturn: CustomerReturn }
  | null;

export default function CustomerReturnsListPage() {
  const queryClient = useQueryClient();

  const [warehouseId, setWarehouseId] = useState('');
  const [status, setStatus] = useState<SalesDocumentStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const [dialogError, setDialogError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: CustomerReturnListParams = {
    warehouseId,
    status,
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const returns = useQuery({
    queryKey: ['customer-returns', params],
    queryFn: () => listCustomerReturns(params),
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
    await queryClient.invalidateQueries({ queryKey: ['customer-returns'] });
    await queryClient.invalidateQueries({ queryKey: ['customer-return'] });
    await queryClient.invalidateQueries({ queryKey: ['material-sale'] });
    await queryClient.invalidateQueries({ queryKey: ['material-sales'] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    await queryClient.invalidateQueries({ queryKey: ['customer-receivables'] });
  };

  const post = useMutation({
    mutationFn: (id: string) => postCustomerReturn(id),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: (id: string) => reverseCustomerReturn(id),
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
        title="Müşteri İadeleri"
        description="Kesinleşmiş malzeme satışlarına karşı müşteri iadelerini yönetin."
        actions={
          <ButtonLink to="/inventory/customer-returns/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Müşteri İadesi
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader title="Filtreler" description="Depo, durum veya tarihe göre daraltın." />
        <CardBody className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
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
                {CUSTOMER_RETURN_STATUS_LABELS[value]}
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

      {returns.isPending && <LoadingBlock label="Müşteri iadeleri yükleniyor…" rows={6} />}
      {returns.isError && (
        <Alert tone="danger" title="Müşteri iadeleri yüklenemedi">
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
            title="Müşteri iadesi bulunamadı"
            description="Bu filtreye uyan iade yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Müşteri İadesi düğmesiyle yeni bir iade oluşturabilirsiniz."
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
                      Satış
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Müşteri
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tarih
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-right">
                      Alacak Kredisi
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
                  {returns.data.items.map((customerReturn) => (
                    <tr
                      key={customerReturn.id}
                      className="border-b border-border hover:bg-neutral-25"
                    >
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/inventory/customer-returns/${customerReturn.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {customerReturn.returnNumber}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">
                        <Link
                          to={`/inventory/material-sales/${customerReturn.materialSaleId}`}
                          className="text-accent-700 hover:underline"
                        >
                          {customerReturn.saleNumber}
                        </Link>
                      </td>
                      <td className="px-4 py-2.5">{customerReturn.customerName}</td>
                      <td className="px-4 py-2.5">{customerReturn.returnDate}</td>
                      <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                        {formatTry(customerReturn.creditedTotal)}
                      </td>
                      <td className="px-4 py-2.5">
                        <StatusBadge status={customerReturn.status} />
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${customerReturn.returnNumber} işlemleri`}>
                          <ActionMenuItem to={`/inventory/customer-returns/${customerReturn.id}`}>
                            İncele
                          </ActionMenuItem>
                          {customerReturn.status === 'Draft' && (
                            <>
                              <ActionMenuItem
                                to={`/inventory/customer-returns/${customerReturn.id}/edit`}
                              >
                                Düzenle
                              </ActionMenuItem>
                              <ActionMenuItem
                                onSelect={() => openConfirm({ kind: 'post', customerReturn })}
                              >
                                Kesinleştir
                              </ActionMenuItem>
                            </>
                          )}
                          {customerReturn.status === 'Posted' && (
                            <ActionMenuItem
                              destructive
                              onSelect={() => openConfirm({ kind: 'reverse', customerReturn })}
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
        title={`${pendingConfirm?.customerReturn.returnNumber ?? ''} kesinleştirilsin mi?`}
        description={
          <p>
            Bu müşteri iadesi kesinleştirilecek; stok geri girecek ve müşterinin alacağı, satışın
            kalan tutarıyla sınırlı olacak şekilde azalacak. Nakit iade yapılmaz.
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
            post.mutate(pendingConfirm.customerReturn.id);
          }
        }}
      />

      <ConfirmDialog
        open={pendingConfirm?.kind === 'reverse'}
        title={`${pendingConfirm?.customerReturn.returnNumber ?? ''} ters çevrilsin mi?`}
        description={
          <p>Bu müşteri iadesi için eşit tutarda ters stok ve alacak kaydı oluşturulacak.</p>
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
            reverse.mutate(pendingConfirm.customerReturn.id);
          }
        }}
      />
    </section>
  );
}
