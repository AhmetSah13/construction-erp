import { useQuery } from '@tanstack/react-query';
import { Banknote, ChevronRight, PackageX, Plus, Truck, type LucideIcon } from 'lucide-react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { listSupplierPayments, type SupplierPayment } from '../finance/supplierPaymentsApi';
import { formatTry } from '../finance/money';
import { listGoodsReceipts, type GoodsReceipt } from '../inventory/goodsReceiptsApi';
import { listSupplierReturns, type SupplierReturn } from '../inventory/supplierReturnsApi';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Alert, EmptyState, LoadingBlock, Skeleton } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  DRAFT_WORK_HELP,
  GOODS_RECEIPT_HELP,
  PURCHASING_FLOW,
  PURCHASING_INTRO,
} from './purchasingCopy';

/**
 * The Satın Alma landing screen.
 *
 * Reaching the module used to mean landing on a table of goods-receipt
 * documents, which answers "what rows exist" rather than the three questions
 * somebody who buys materials for a construction site actually arrives with:
 * what can I do, what happened recently, and what is still unfinished.
 *
 * Every figure here is a `totalCount` the server computed for a filter this
 * page then links to, so a tile and the list behind it can never disagree.
 * Deliberately absent: total supplier debt, overdue debt and purchasing spend.
 * The current APIs expose remaining debt one purchase at a time
 * (`/api/expenses/{id}/settlement-summary`), so a company-wide figure could only
 * be produced by summing a page of receipts in the browser — a number that would
 * quietly mean "the first 20 rows" while reading like "the company". An honest
 * gap beats an invented headline on a finance screen.
 */
export default function PurchasingWorkspacePage() {
  const draftParams = { status: 'Draft', page: 1, pageSize: 1 } as const;
  const recentParams = { page: 1, pageSize: 5 } as const;

  const draftReceipts = useQuery({
    queryKey: ['goods-receipts', draftParams],
    queryFn: () => listGoodsReceipts(draftParams),
  });

  const draftPayments = useQuery({
    queryKey: ['payments', draftParams],
    queryFn: () => listSupplierPayments(draftParams),
  });

  const draftReturns = useQuery({
    queryKey: ['supplier-returns', draftParams],
    queryFn: () => listSupplierReturns(draftParams),
  });

  const recentReceipts = useQuery({
    queryKey: ['goods-receipts', recentParams],
    queryFn: () => listGoodsReceipts(recentParams),
  });

  const recentPayments = useQuery({
    queryKey: ['payments', recentParams],
    queryFn: () => listSupplierPayments(recentParams),
  });

  const recentReturns = useQuery({
    queryKey: ['supplier-returns', recentParams],
    queryFn: () => listSupplierReturns(recentParams),
  });

  const openWork = [
    {
      icon: Truck,
      label: 'Kesinleştirilmemiş mal girişi',
      to: '/inventory/goods-receipts?durum=Draft',
      count: draftReceipts.data?.totalCount,
      failed: draftReceipts.isError,
    },
    {
      icon: Banknote,
      label: 'Kesinleştirilmemiş ödeme',
      to: '/payments?durum=Draft',
      count: draftPayments.data?.totalCount,
      failed: draftPayments.isError,
    },
    {
      icon: PackageX,
      label: 'Kesinleştirilmemiş iade',
      to: '/inventory/supplier-returns?durum=Draft',
      count: draftReturns.data?.totalCount,
      failed: draftReturns.isError,
    },
  ] as const;

  // Only unfinished work is worth a tile. Three tiles reading "0" would be three
  // things to read and nothing to do; one sentence says the same thing faster.
  const pendingWork = openWork.filter((item) => item.failed || item.count !== 0);
  const settled = openWork.every((item) => !item.failed && item.count === 0);

  return (
    <section>
      <PageHeader
        title="Satın Alma"
        description={PURCHASING_INTRO}
        actions={
          <>
            <ButtonLink to="/payments/new" variant="outline">
              Ödeme Kaydet
            </ButtonLink>
            <ButtonLink to="/inventory/goods-receipts/new" variant="primary">
              <Plus className="size-4" aria-hidden="true" />
              Mal Girişi Kaydet
            </ButtonLink>
          </>
        }
      />

      <FlowStrip />

      <h3 className="mb-2 text-sm font-semibold text-neutral-800">Bekleyen işler</h3>

      {settled ? (
        <p className="mb-5 text-sm text-neutral-600">
          Bekleyen taslak kayıt yok. Tüm mal girişleri, ödemeler ve iadeler kesinleştirilmiş.
        </p>
      ) : (
        <>
          <div className="mb-2 grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
            {pendingWork.map((item) => (
              <OpenWorkTile
                key={item.to}
                icon={item.icon}
                label={item.label}
                to={item.to}
                count={item.count}
                failed={item.failed}
              />
            ))}
          </div>
          <p className="mb-5 text-xs text-neutral-500">{DRAFT_WORK_HELP}</p>
        </>
      )}

      {/* `items-start` so the wide panel sizes to its own content instead of
          stretching to match the column beside it. */}
      <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader
            title="Son mal girişleri"
            description={GOODS_RECEIPT_HELP}
            action={<SeeAllLink to="/inventory/goods-receipts" />}
          />
          <CardBody className="p-0">
            {recentReceipts.isPending && (
              <LoadingBlock label="Mal girişleri yükleniyor…" rows={4} className="p-4" />
            )}

            {recentReceipts.isError && (
              <div className="p-4">
                <Alert tone="danger" title="Mal girişleri yüklenemedi">
                  {toMessage(recentReceipts.error)}
                </Alert>
              </div>
            )}

            {recentReceipts.isSuccess &&
              (recentReceipts.data.items.length === 0 ? (
                <div className="p-4">
                  <EmptyState
                    icon={Truck}
                    title="Henüz mal girişi yok"
                    description="Tedarikçiden bir teslimat aldığınızda burada listelenecek."
                    className="border-0"
                  />
                </div>
              ) : (
                <RecentReceiptsTable receipts={recentReceipts.data.items} />
              ))}
          </CardBody>
        </Card>

        <div className="flex flex-col gap-4">
          <Card>
            <CardHeader
              title="Son ödemeler"
              description="Tedarikçilere yapılan ödemeler."

              action={<SeeAllLink to="/payments" />}
            />
            <CardBody className="p-0">
              {recentPayments.isPending && (
                <LoadingBlock label="Ödemeler yükleniyor…" rows={3} className="p-4" />
              )}

              {recentPayments.isError && (
                <div className="p-4">
                  <Alert tone="danger" title="Ödemeler yüklenemedi">
                    {toMessage(recentPayments.error)}
                  </Alert>
                </div>
              )}

              {recentPayments.isSuccess &&
                (recentPayments.data.items.length === 0 ? (
                  <p className="px-4 py-3 text-sm text-neutral-600">
                    Henüz tedarikçi ödemesi kaydedilmedi.
                  </p>
                ) : (
                  <ActivityList items={recentPayments.data.items.map(paymentActivity)} />
                ))}
            </CardBody>
          </Card>

          <Card>
            <CardHeader
              title="Son iadeler"
              description="Tedarikçiye geri gönderilenler."

              action={<SeeAllLink to="/inventory/supplier-returns" />}
            />
            <CardBody className="p-0">
              {recentReturns.isPending && (
                <LoadingBlock label="İadeler yükleniyor…" rows={3} className="p-4" />
              )}

              {recentReturns.isError && (
                <div className="p-4">
                  <Alert tone="danger" title="İadeler yüklenemedi">
                    {toMessage(recentReturns.error)}
                  </Alert>
                </div>
              )}

              {recentReturns.isSuccess &&
                (recentReturns.data.items.length === 0 ? (
                  <p className="px-4 py-3 text-sm text-neutral-600">
                    Henüz tedarikçiye iade kaydedilmedi.
                  </p>
                ) : (
                  <ActivityList items={recentReturns.data.items.map(returnActivity)} />
                ))}
            </CardBody>
          </Card>
        </div>
      </div>
    </section>
  );
}

/**
 * The job in four words, so the reader can see that a payment belongs to a
 * purchase without being taught anything about how the records are stored.
 *
 * Plain text on the page background rather than a card: it is a caption, and a
 * bordered panel would give it the same weight as the work below it.
 */
function FlowStrip() {
  return (
    <p className="mb-5 flex flex-wrap items-center gap-x-1.5 gap-y-1 text-sm text-neutral-600">
      {PURCHASING_FLOW.map((step, index) => (
        <span key={step} className="inline-flex items-center gap-1.5">
          {index > 0 && (
            <ChevronRight className="size-3.5 shrink-0 text-neutral-400" aria-hidden="true" />
          )}
          <span className={index === 0 ? 'font-medium text-neutral-800' : undefined}>{step}</span>
        </span>
      ))}
    </p>
  );
}

function SeeAllLink({ to }: { readonly to: string }) {
  return (
    <Link
      to={to}
      className="focus-ring rounded-sm text-xs font-medium text-accent-700 hover:underline"
    >
      Tümünü gör
    </Link>
  );
}

interface OpenWorkTileProps {
  readonly icon: LucideIcon;
  readonly label: string;
  readonly to: string;
  readonly count: number | undefined;
  readonly failed: boolean;
}

/**
 * One count of unfinished work, and the filtered list it opens.
 *
 * Amber rather than accent: this is something waiting for attention, not the
 * action the page wants the reader to take — that button is in the header.
 */
function OpenWorkTile({ icon: Icon, label, to, count, failed }: OpenWorkTileProps) {
  return (
    <Link
      to={to}
      className="focus-ring flex items-center gap-3 rounded-lg border border-warning-200 bg-warning-50 p-3 transition-colors hover:bg-warning-100"
    >
      <span
        className="inline-flex size-9 shrink-0 items-center justify-center rounded-md bg-warning-100 text-warning-700"
        aria-hidden="true"
      >
        <Icon className="size-5" />
      </span>

      <span className="min-w-0">
        {failed ? (
          <span className="block text-sm text-neutral-600">Sayı alınamadı</span>
        ) : count === undefined ? (
          <Skeleton className="mb-1 h-6 w-10" />
        ) : (
          <span className="block text-xl font-semibold tabular-nums text-neutral-900">
            {count.toLocaleString('tr-TR')}
          </span>
        )}
        <span className="block text-xs font-medium text-neutral-700">{label}</span>
      </span>
    </Link>
  );
}

function RecentReceiptsTable({ receipts }: { readonly receipts: readonly GoodsReceipt[] }) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full min-w-[32rem] border-collapse text-left text-sm">
        <thead>
          <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
            <th scope="col" className="px-4 py-2">
              Tedarikçi
            </th>
            <th scope="col" className="px-4 py-2">
              Tarih
            </th>
            <th scope="col" className="px-4 py-2 text-right">
              Tutar
            </th>
            <th scope="col" className="px-4 py-2">
              Durum
            </th>
          </tr>
        </thead>
        <tbody>
          {receipts.map((receipt) => (
            <tr key={receipt.id} className="border-b border-border last:border-0 hover:bg-neutral-25">
              <th scope="row" className="px-4 py-2.5 text-left font-medium">
                <Link
                  to={`/inventory/goods-receipts/${receipt.id}`}
                  className="focus-ring rounded-sm text-accent-700 hover:underline"
                >
                  {receipt.supplierDisplayName}
                </Link>
              </th>
              <td className="px-4 py-2.5 text-neutral-700">{receipt.receiptDate}</td>
              <td className="px-4 py-2.5 text-right font-mono tabular-nums text-neutral-900">
                {formatTry(receipt.totalAmount)}
              </td>
              <td className="px-4 py-2.5">
                <StatusBadge status={receipt.status} />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

interface ActivityItem {
  readonly id: string;
  readonly to: string;
  readonly title: string;
  readonly date: string;
  readonly amount: number;
  readonly status: 'Draft' | 'Posted' | 'Reversed';
}

function paymentActivity(payment: SupplierPayment): ActivityItem {
  return {
    id: payment.id,
    to: `/payments/${payment.id}`,
    title: payment.supplierDisplayName ?? payment.paymentNumber,
    date: payment.paymentDate,
    amount: payment.amount,
    status: payment.status,
  };
}

function returnActivity(supplierReturn: SupplierReturn): ActivityItem {
  return {
    id: supplierReturn.id,
    to: `/inventory/supplier-returns/${supplierReturn.id}`,
    title: supplierReturn.supplierDisplayName,
    date: supplierReturn.returnDate,
    amount: supplierReturn.totalAmount,
    status: supplierReturn.status,
  };
}

/** The compact form of recent activity, for the two subordinate panels. */
function ActivityList({ items }: { readonly items: readonly ActivityItem[] }) {
  return (
    <ul className="divide-y divide-border">
      {items.map((item) => (
        <li key={item.id} className="flex items-center justify-between gap-3 px-4 py-2.5">
          <div className="min-w-0">
            <Link
              to={item.to}
              className="focus-ring block truncate rounded-sm text-sm font-medium text-accent-700 hover:underline"
            >
              {item.title}
            </Link>
            <span className="block text-xs text-neutral-500">{item.date}</span>
          </div>

          <div className="flex shrink-0 items-center gap-2">
            <span className="font-mono text-sm tabular-nums text-neutral-900">
              {formatTry(item.amount)}
            </span>
            <StatusBadge status={item.status} />
          </div>
        </li>
      ))}
    </ul>
  );
}
