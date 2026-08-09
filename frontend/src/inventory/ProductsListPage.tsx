import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Package, Plus } from 'lucide-react';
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
  archiveProduct,
  listProducts,
  restoreProduct,
  type Product,
  type ProductListParams,
} from './productsApi';

type PendingConfirm =
  | { readonly kind: 'archive'; readonly product: Product }
  | { readonly kind: 'restore'; readonly product: Product }
  | null;

export default function ProductsListPage() {
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const [includeArchived, setIncludeArchived] = useState(false);
  const [page, setPage] = useState(1);
  const [actionError, setActionError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: ProductListParams = {
    search,
    includeArchived,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const products = useQuery({
    queryKey: ['products', params],
    queryFn: () => listProducts(params),
  });

  const archive = useMutation({
    mutationFn: archiveProduct,
    onSuccess: async () => {
      setActionError(null);
      setPendingConfirm(null);
      await queryClient.invalidateQueries({ queryKey: ['products'] });
    },
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const restore = useMutation({
    mutationFn: restoreProduct,
    onSuccess: async () => {
      setActionError(null);
      setPendingConfirm(null);
      await queryClient.invalidateQueries({ queryKey: ['products'] });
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
        title="Ürünler"
        description="Satın alınan ve satılan malzemeleri yönetin."
        actions={
          <ButtonLink to="/inventory/products/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Ürün
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader
          title="Filtreler"
          description="Kod, ad, barkod veya arşiv durumuna göre daraltın."
        />
        <CardBody className="flex flex-col gap-4 sm:flex-row sm:flex-wrap sm:items-end">
          <Input
            type="search"
            label="Ara"
            placeholder="Ürün kodu, adı veya barkod"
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

      {products.isPending && <LoadingBlock label="Ürünler yükleniyor…" rows={6} />}
      {products.isError && (
        <Alert tone="danger" title="Ürünler yüklenemedi">
          {toMessage(products.error)}
        </Alert>
      )}

      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {products.isSuccess &&
        (products.data.items.length === 0 ? (
          <EmptyState
            icon={Package}
            title="Ürün bulunamadı"
            description="Bu filtreye uyan ürün yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Ürün düğmesiyle yeni bir ürün oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[44rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Ürün Kodu
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Ürün Adı
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Ölçü Birimi
                    </th>
                    <th scope="col" className="hidden px-4 py-2.5 md:table-cell">
                      Barkod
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
                  {products.data.items.map((product) => (
                    <tr
                      key={product.id}
                      className={
                        product.isArchived
                          ? 'border-b border-border bg-neutral-50/80 text-neutral-600'
                          : 'border-b border-border hover:bg-neutral-25'
                      }
                    >
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/inventory/products/${product.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {product.code}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{product.name}</td>
                      <td className="px-4 py-2.5">{product.baseUnitOfMeasureCode ?? '—'}</td>
                      <td className="hidden px-4 py-2.5 md:table-cell">{product.barcode ?? '—'}</td>
                      <td className="px-4 py-2.5">
                        {product.isArchived ? (
                          <Badge tone="neutral">Arşivlendi</Badge>
                        ) : (
                          <Badge tone="success">Aktif</Badge>
                        )}
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${product.code} işlemleri`}>
                          <ActionMenuItem to={`/inventory/products/${product.id}`}>
                            İncele
                          </ActionMenuItem>
                          {!product.isArchived && (
                            <ActionMenuItem to={`/inventory/products/${product.id}/edit`}>
                              Düzenle
                            </ActionMenuItem>
                          )}
                          {!product.isArchived ? (
                            <ActionMenuItem
                              destructive
                              onSelect={() => setPendingConfirm({ kind: 'archive', product })}
                            >
                              Arşivle
                            </ActionMenuItem>
                          ) : (
                            <ActionMenuItem
                              onSelect={() => setPendingConfirm({ kind: 'restore', product })}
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

      {products.isSuccess && (
        <Pager
          page={products.data.page}
          pageSize={products.data.pageSize}
          totalCount={products.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={confirming && pendingConfirm?.kind === 'archive'}
        title={`${pendingConfirm?.product.code ?? ''} arşivlensin mi?`}
        description={
          <p>
            Bu ürün arşivlenecek. Arşivlenen ürün yeni işlemlerde kullanılamaz ancak kayıtlı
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
            archive.mutate(pendingConfirm.product.id);
          }
        }}
      />

      <ConfirmDialog
        open={confirming && pendingConfirm?.kind === 'restore'}
        title={`${pendingConfirm?.product.code ?? ''} geri yüklensin mi?`}
        description={<p>Bu ürün yeniden aktif kullanıma açılacak.</p>}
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
            restore.mutate(pendingConfirm.product.id);
          }
        }}
      />
    </section>
  );
}
