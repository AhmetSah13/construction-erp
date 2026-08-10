import { useQuery } from '@tanstack/react-query';
import {
  ArrowDownToLine,
  ArrowUpFromLine,
  BookOpen,
  Boxes,
  ChevronRight,
  ClipboardList,
  Coins,
  Package,
  Ruler,
  UploadCloud,
  Warehouse,
  type LucideIcon,
} from 'lucide-react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { formatTry } from '../finance/money';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import StatTile from '../ui/StatTile';
import {
  INVENTORY_INTRO,
  STOCK_ACTIVITY_HELP,
  STOCK_MOVEMENT_KIND_LABELS_TR,
  STOCK_ON_HAND_HELP,
  STOCK_SETUP_HELP,
  stockMovementSourceHref,
} from './inventoryCopy';
import {
  formatQuantity,
  getStockValuationStatus,
  listStockMovements,
  listStockOnHand,
  listStockValue,
  type StockMovement,
  type StockOnHand,
  type StockValue,
} from './stockApi';

/** How many recent movements are worth reading without becoming a report. */
const RECENT_MOVEMENT_COUNT = 8;

/** Keys a value row to the on-hand row it belongs to. */
function pairKey(row: { readonly productId: string; readonly warehouseId: string }): string {
  return `${row.productId}|${row.warehouseId}`;
}

/**
 * The Stok & Depo landing screen.
 *
 * Reaching the module used to mean landing on the Ürünler table, which answers
 * "which products have been defined" rather than the question somebody walking
 * out of a warehouse actually has: what is on the shelf, and what do I do next.
 *
 * The stock table is `GET /api/inventory/stock/on-hand`, which the server
 * derives from posted movements and returns whole rather than a page at a time.
 * That is what lets this page state a company-wide figure honestly: the counts
 * above the table are computed over every row there is, not over the first
 * twenty. Value is the same endpoint's `value` sibling and appears only once the
 * company has activated stock valuation — before that there is no cost to show,
 * and a column of zeroes would read as "worthless" rather than "not started".
 */
export default function InventoryWorkspacePage() {
  const onHand = useQuery({
    queryKey: ['stock-on-hand'],
    queryFn: () => listStockOnHand(),
  });

  const valuation = useQuery({
    queryKey: ['stock-valuation-status'],
    queryFn: () => getStockValuationStatus(),
  });

  const value = useQuery({
    queryKey: ['stock-value'],
    queryFn: () => listStockValue(),
    enabled: valuation.data?.isActivated === true,
  });

  const movements = useQuery({
    queryKey: ['stock-movements', RECENT_MOVEMENT_COUNT],
    queryFn: () => listStockMovements({ page: 1, pageSize: RECENT_MOVEMENT_COUNT }),
  });

  const rows = onHand.data ?? [];

  // Reading stock value is a permission of its own, and it only exists once
  // valuation has been activated. Neither is a failure worth an error panel —
  // the page simply has one column and one figure fewer.
  const valueRows = value.isSuccess ? value.data : [];
  const valueByPair = new Map(valueRows.map((row) => [pairKey(row), row]));
  const showsValue = valueRows.length > 0;
  const totalValue = valueRows.reduce((total, row) => total + row.onHandValue, 0);

  const productCount = new Set(rows.map((row) => row.productId)).size;
  const warehouseCount = new Set(rows.map((row) => row.warehouseId)).size;

  return (
    <section>
      <PageHeader
        title="Stok & Depo"
        description={INVENTORY_INTRO}
        actions={
          <>
            <ButtonLink to="/inventory/adjustments/new" variant="outline">
              Stok Düzeltmesi
            </ButtonLink>
            <ButtonLink to="/inventory/project-material-issues/new" variant="primary">
              <ArrowUpFromLine className="size-4" aria-hidden="true" />
              Projeye Malzeme Çıkışı
            </ButtonLink>
          </>
        }
      />

      <div className="mb-5 grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <StatTile
          icon={Package}
          label="Stokta ürün çeşidi"
          value={productCount.toLocaleString('tr-TR')}
          loading={onHand.isPending}
          failed={onHand.isError}
        />
        <StatTile
          icon={Warehouse}
          label="Stok bulunan depo"
          value={warehouseCount.toLocaleString('tr-TR')}
          loading={onHand.isPending}
          failed={onHand.isError}
        />
        {showsValue && (
          <StatTile
            icon={Coins}
            label="Depodaki stokun değeri"
            value={formatTry(totalValue)}
            emphasis
          />
        )}
      </div>

      {/* `items-start` so the stock table sizes to its own content instead of
          stretching to match the narrower column beside it. */}
      <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader title="Depodaki mevcut stok" description={STOCK_ON_HAND_HELP} />
          <CardBody className="p-0">
            {onHand.isPending && <LoadingBlock label="Stok yükleniyor…" rows={5} className="p-4" />}

            {onHand.isError && (
              <div className="p-4">
                <Alert tone="danger" title="Stok bilgisi yüklenemedi">
                  {toMessage(onHand.error)}
                </Alert>
              </div>
            )}

            {onHand.isSuccess &&
              (rows.length === 0 ? (
                <div className="p-4">
                  <EmptyState
                    icon={Boxes}
                    title="Depoda malzeme görünmüyor"
                    description="Mevcut stokunuzu Açılış Stoku ile girin; sonrasında mal girişleri ve çıkışlar bu listeyi kendiliğinden günceller."
                    className="border-0"
                    action={
                      <ButtonLink to="/inventory/opening-stock/new" variant="primary">
                        Açılış Stoku Gir
                      </ButtonLink>
                    }
                  />
                </div>
              ) : (
                <StockOnHandTable rows={rows} valueByPair={valueByPair} showsValue={showsValue} />
              ))}
          </CardBody>
        </Card>

        <Card>
          <CardHeader title="Son stok hareketleri" description={STOCK_ACTIVITY_HELP} />
          <CardBody className="p-0">
            {movements.isPending && (
              <LoadingBlock label="Hareketler yükleniyor…" rows={4} className="p-4" />
            )}

            {movements.isError && (
              <div className="p-4">
                <Alert tone="danger" title="Stok hareketleri yüklenemedi">
                  {toMessage(movements.error)}
                </Alert>
              </div>
            )}

            {movements.isSuccess &&
              (movements.data.items.length === 0 ? (
                <p className="px-4 py-3 text-sm text-neutral-600">Henüz stok hareketi yok.</p>
              ) : (
                <MovementList movements={movements.data.items} />
              ))}
          </CardBody>
        </Card>
      </div>

      <SetupLinks />
    </section>
  );
}

interface StockOnHandTableProps {
  readonly rows: readonly StockOnHand[];
  readonly valueByPair: ReadonlyMap<string, StockValue>;
  readonly showsValue: boolean;
}

/**
 * What is on the shelf, one product and warehouse per line.
 *
 * The server orders it by product code and returns it whole, so the reader can
 * read down the column rather than page through it. Codes are shown under the
 * name because a warehouse keeper reads "Çimento 50kg" and looks up "CIM-001".
 */
function StockOnHandTable({ rows, valueByPair, showsValue }: StockOnHandTableProps) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full min-w-[36rem] border-collapse text-left text-sm">
        <thead>
          <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
            <th scope="col" className="px-4 py-2">
              Ürün
            </th>
            <th scope="col" className="px-4 py-2">
              Depo
            </th>
            <th scope="col" className="px-4 py-2 text-right">
              Mevcut Miktar
            </th>
            <th scope="col" className="px-4 py-2">
              Birim
            </th>
            {showsValue && (
              <th scope="col" className="px-4 py-2 text-right">
                Stok Değeri
              </th>
            )}
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            const valued = valueByPair.get(pairKey(row));

            return (
              <tr
                key={`${row.productId}-${row.warehouseId}`}
                className="border-b border-border last:border-0 hover:bg-neutral-25"
              >
                <th scope="row" className="px-4 py-2.5 text-left font-medium">
                  <Link
                    to={`/inventory/products/${row.productId}`}
                    className="focus-ring rounded-sm text-accent-700 hover:underline"
                  >
                    {row.productName}
                  </Link>
                  <span className="block text-xs font-normal text-neutral-500">
                    {row.productCode}
                  </span>
                </th>
                <td className="px-4 py-2.5 text-neutral-700">{row.warehouseName}</td>
                <td className="px-4 py-2.5 text-right font-mono tabular-nums text-neutral-900">
                  {formatQuantity(row.onHandQuantity, row.quantityScale)}
                </td>
                <td className="px-4 py-2.5 text-neutral-700">{row.unitOfMeasureCode}</td>
                {showsValue && (
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums text-neutral-900">
                    {valued === undefined ? '—' : formatTry(valued.onHandValue)}
                  </td>
                )}
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

/**
 * The last few things that entered or left a warehouse.
 *
 * One page of the server's own movement list, in the order it posted them. Each
 * line names the reason in the same words as the screen that caused it, and
 * links to that record, so "Projeye çıkış" is a question the reader can follow
 * rather than a fact they have to accept.
 */
function MovementList({ movements }: { readonly movements: readonly StockMovement[] }) {
  return (
    <ul className="divide-y divide-border">
      {movements.map((movement) => {
        const inbound = movement.signedQuantity >= 0;
        const href = stockMovementSourceHref(movement.sourceType, movement.sourceDocumentId);
        const Icon = inbound ? ArrowDownToLine : ArrowUpFromLine;
        const reason = STOCK_MOVEMENT_KIND_LABELS_TR[movement.kind];

        return (
          <li key={movement.id} className="flex items-center gap-3 px-4 py-2.5">
            <span
              className={
                inbound
                  ? 'inline-flex size-8 shrink-0 items-center justify-center rounded-md bg-success-50 text-success-700'
                  : 'inline-flex size-8 shrink-0 items-center justify-center rounded-md bg-neutral-100 text-neutral-600'
              }
              aria-hidden="true"
            >
              <Icon className="size-4" />
            </span>

            <div className="min-w-0 flex-1">
              {href === null ? (
                <span className="block truncate text-sm font-medium text-neutral-900">
                  {movement.productName}
                </span>
              ) : (
                <Link
                  to={href}
                  // The product's own page is linked from the stock table above,
                  // under the same words. Naming the record this one opens is
                  // what keeps the two apart for a reader who cannot see which
                  // panel the link is in.
                  aria-label={`${movement.productName} — ${reason} kaydı`}
                  className="focus-ring block truncate rounded-sm text-sm font-medium text-accent-700 hover:underline"
                >
                  {movement.productName}
                </Link>
              )}
              <span className="block truncate text-xs text-neutral-500">
                {reason} · {movement.documentDate}
              </span>
            </div>

            <span className="shrink-0 font-mono text-sm tabular-nums text-neutral-900">
              {inbound ? '+' : '−'}
              {formatQuantity(Math.abs(movement.signedQuantity), 3)} {movement.unitOfMeasureCode}
            </span>
          </li>
        );
      })}
    </ul>
  );
}

interface SetupLink {
  readonly to: string;
  readonly label: string;
  readonly icon: LucideIcon;
}

const DEFINITION_LINKS: readonly SetupLink[] = [
  { to: '/inventory/products', label: 'Ürünler', icon: Package },
  { to: '/inventory/warehouses', label: 'Depolar', icon: Warehouse },
  { to: '/inventory/units-of-measure', label: 'Ölçü Birimleri', icon: Ruler },
  { to: '/inventory/adjustments', label: 'Stok Düzeltmeleri', icon: ClipboardList },
  { to: '/inventory/opening-stock', label: 'Açılış Stoku', icon: BookOpen },
  { to: '/inventory/import', label: 'İçe Aktarma', icon: UploadCloud },
];

/**
 * The screens the module owns that are not daily work.
 *
 * Kept below the stock itself and rendered as quiet rows rather than tiles: a
 * warehouse keeper needs these on the day they set the system up and rarely
 * again, so they must be findable without competing with what is on the shelf.
 */
function SetupLinks() {
  return (
    <Card className="mt-4">
      <CardHeader title="Tanımlar ve kurulum" description={STOCK_SETUP_HELP} />
      <CardBody className="p-0">
        <ul className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3">
          {DEFINITION_LINKS.map((link) => (
            <li key={link.to} className="border-b border-border last:border-0 sm:last:border-b">
              <Link
                to={link.to}
                className="focus-ring flex items-center gap-3 px-4 py-3 text-sm font-medium text-neutral-800 no-underline transition-colors hover:bg-neutral-25"
              >
                <link.icon className="size-4 shrink-0 text-neutral-500" aria-hidden="true" />
                <span className="flex-1 truncate">{link.label}</span>
                <ChevronRight className="size-4 shrink-0 text-neutral-400" aria-hidden="true" />
              </Link>
            </li>
          ))}
        </ul>
      </CardBody>
    </Card>
  );
}
