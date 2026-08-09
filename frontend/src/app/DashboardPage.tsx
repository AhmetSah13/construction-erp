import { useQuery } from '@tanstack/react-query';
import { Building2, Info, Truck, Users, type LucideIcon } from 'lucide-react';
import { Link } from 'react-router-dom';

import { listGoodsReceipts, type GoodsReceipt } from '../inventory/goodsReceiptsApi';
import { formatTry } from '../finance/money';
import { listParties } from '../parties/partiesApi';
import { listProjects, type Project } from '../projects/projectsApi';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Alert, EmptyState, LoadingBlock, Skeleton } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { BACK_TO_DASHBOARD, fromHere } from './backTarget';

/**
 * The landing screen.
 *
 * Two counts (Proje, Cari) are shown for first-glance orientation — both are
 * exactly what they say, the API's own `totalCount`. The rest of the page is
 * recent activity and quick actions rather than more counts: a record count on
 * its own answers "how many rows exist", not "what should I do next", and one
 * count here — a manual-only expense count — was actively misleading (it read
 * 0 even after a real ₺129.500 purchase, because it silently excluded
 * purchase-linked expenses), so it is gone rather than explained away.
 *
 * Financial totals (project cost, outstanding liability, cash position) belong
 * to the Reporting module and are not shown yet: an invented figure on a
 * finance dashboard is worse than an absent one, so the gap stays stated in
 * words instead of being filled in with a client-side sum. In particular nothing
 * here sums a paginated list to produce a company-wide total — that shape of
 * number lives here only once the backend hands over an aggregate it computed.
 */
export default function DashboardPage() {
  const countParams = { page: 1, pageSize: 1 } as const;

  const projectCount = useQuery({
    queryKey: ['projects', countParams],
    queryFn: () => listProjects(countParams),
  });

  const partyCount = useQuery({
    queryKey: ['parties', countParams],
    queryFn: () => listParties(countParams),
  });

  const recentProjectParams = { page: 1, pageSize: 5 } as const;

  const recentProjects = useQuery({
    queryKey: ['projects', recentProjectParams],
    queryFn: () => listProjects(recentProjectParams),
  });

  const recentGoodsReceiptParams = { page: 1, pageSize: 5 } as const;

  const recentGoodsReceipts = useQuery({
    queryKey: ['goods-receipts', recentGoodsReceiptParams],
    queryFn: () => listGoodsReceipts(recentGoodsReceiptParams),
  });

  return (
    <>
      <PageHeader
        title="Genel Bakış"
        description="Projeleriniz ve son işlemleriniz için hızlı bir başlangıç noktası."
        actions={
          <ButtonLink variant="primary" to="/projects/new">
            Yeni proje
          </ButtonLink>
        }
      />

      <div className="mb-3 grid grid-cols-1 gap-3 sm:grid-cols-2">
        <CountTile
          icon={Building2}
          label="Proje"
          to="/projects"
          count={projectCount.data?.totalCount}
          failed={projectCount.isError}
        />
        <CountTile
          icon={Users}
          label="Cari"
          to="/parties"
          count={partyCount.data?.totalCount}
          failed={partyCount.isError}
        />
      </div>

      {/* One row, no header rule: the actions are the content. */}
      <Card className="mb-4">
        <CardBody className="flex flex-wrap items-center gap-2 p-3">
          <h3 className="mr-1 text-sm font-semibold text-neutral-800">Hızlı İşlemler</h3>

          <ButtonLink
            variant="outline"
            size="sm"
            to="/inventory/goods-receipts/new"
            {...fromHere(BACK_TO_DASHBOARD)}
          >
            Mal Girişi Kaydet
          </ButtonLink>
          <ButtonLink
            variant="outline"
            size="sm"
            to="/expenses/new"
            {...fromHere(BACK_TO_DASHBOARD)}
          >
            Gider Ekle
          </ButtonLink>
          <ButtonLink
            variant="outline"
            size="sm"
            to="/parties/new"
            {...fromHere(BACK_TO_DASHBOARD)}
          >
            Yeni Cari Ekle
          </ButtonLink>
        </CardBody>
      </Card>

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader
            title="Son projeler"
            description="En son eklenen beş proje."
            action={
              <Link
                to="/projects"
                className="focus-ring rounded-sm text-xs font-medium text-accent-700 hover:underline"
              >
                Tümünü gör
              </Link>
            }
          />

          <CardBody className="p-0">
            {recentProjects.isPending && (
              <LoadingBlock label="Projeler yükleniyor…" rows={4} className="p-4" />
            )}

            {recentProjects.isError && (
              <div className="p-4">
                <Alert tone="danger">Projeler yüklenemedi.</Alert>
              </div>
            )}

            {recentProjects.isSuccess &&
              (recentProjects.data.items.length === 0 ? (
                <div className="p-4">
                  <EmptyState
                    icon={Building2}
                    title="Henüz proje yok"
                    description="İlk projeyi oluşturduğunuzda burada listelenecek."
                    action={
                      <ButtonLink variant="primary" to="/projects/new">
                        Yeni proje
                      </ButtonLink>
                    }
                    className="border-0"
                  />
                </div>
              ) : (
                <RecentProjectsTable projects={recentProjects.data.items} />
              ))}
          </CardBody>
        </Card>

        <Card>
          <CardHeader
            title="Son mal girişleri"
            description="En son beş tedarikçi teslimatı."
            action={
              <Link
                to="/inventory/goods-receipts"
                className="focus-ring rounded-sm text-xs font-medium text-accent-700 hover:underline"
              >
                Tümünü gör
              </Link>
            }
          />

          <CardBody className="p-0">
            {recentGoodsReceipts.isPending && (
              <LoadingBlock label="Mal girişleri yükleniyor…" rows={4} className="p-4" />
            )}

            {recentGoodsReceipts.isError && (
              <div className="p-4">
                <Alert tone="danger">Mal girişleri yüklenemedi.</Alert>
              </div>
            )}

            {recentGoodsReceipts.isSuccess &&
              (recentGoodsReceipts.data.items.length === 0 ? (
                <div className="p-4">
                  <EmptyState
                    icon={Truck}
                    title="Henüz mal girişi yok"
                    description="Bir tedarikçiden teslimat aldığınızda burada listelenecek."
                    action={
                      <ButtonLink variant="primary" to="/inventory/goods-receipts/new">
                        Mal girişi kaydet
                      </ButtonLink>
                    }
                    className="border-0"
                  />
                </div>
              ) : (
                <RecentGoodsReceiptsList receipts={recentGoodsReceipts.data.items} />
              ))}
          </CardBody>
        </Card>
      </div>
    </>
  );
}

interface CountTileProps {
  readonly icon: LucideIcon;
  readonly label: string;
  readonly to: string;
  readonly count: number | undefined;
  readonly failed: boolean;
}

/** A single record count. Compact by design: this is a figure, not a poster. */
function CountTile({ icon: Icon, label, to, count, failed }: CountTileProps) {
  return (
    <Link
      to={to}
      className="focus-ring flex items-center gap-3 rounded-lg border border-border bg-surface p-4 shadow-xs transition-colors hover:border-border-strong hover:bg-neutral-25"
    >
      <span
        className="inline-flex size-9 shrink-0 items-center justify-center rounded-md bg-accent-50 text-accent-700"
        aria-hidden="true"
      >
        <Icon className="size-5" />
      </span>

      <span className="min-w-0">
        <span className="block text-xs font-medium text-neutral-600">{label}</span>

        {failed ? (
          <span className="flex items-center gap-1 text-sm text-neutral-500">
            <Info className="size-3.5" aria-hidden="true" />
            Sayı alınamadı
          </span>
        ) : count === undefined ? (
          <Skeleton className="mt-1 h-6 w-12" />
        ) : (
          <span className="block text-2xl font-semibold tabular">
            {count.toLocaleString('tr-TR')}
          </span>
        )}
      </span>
    </Link>
  );
}

function RecentProjectsTable({ projects }: { readonly projects: readonly Project[] }) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full min-w-lg border-collapse text-sm">
        <thead>
          <tr>
            <th
              scope="col"
              className="border-b border-border bg-neutral-50 px-4 py-2 text-left text-2xs font-semibold tracking-wider text-neutral-600 uppercase"
            >
              Kod
            </th>
            <th
              scope="col"
              className="border-b border-border bg-neutral-50 px-4 py-2 text-left text-2xs font-semibold tracking-wider text-neutral-600 uppercase"
            >
              Proje
            </th>
            <th
              scope="col"
              className="border-b border-border bg-neutral-50 px-4 py-2 text-left text-2xs font-semibold tracking-wider text-neutral-600 uppercase"
            >
              Durum
            </th>
          </tr>
        </thead>

        <tbody>
          {projects.map((project) => (
            <tr key={project.id} className="hover:bg-neutral-25">
              <th scope="row" className="border-b border-border px-4 py-2.5 text-left font-medium">
                <Link
                  to={`/projects/${project.id}`}
                  className="focus-ring rounded-sm text-accent-700 hover:underline"
                >
                  {project.code}
                </Link>
              </th>
              <td className="border-b border-border px-4 py-2.5 text-neutral-700">
                {project.name}
              </td>
              <td className="border-b border-border px-4 py-2.5">
                <StatusBadge status={project.isArchived ? 'Archived' : project.status} />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function RecentGoodsReceiptsList({ receipts }: { readonly receipts: readonly GoodsReceipt[] }) {
  return (
    <ul className="divide-y divide-border">
      {receipts.map((receipt) => (
        <li key={receipt.id} className="flex items-center justify-between gap-3 px-4 py-2.5">
          <div className="min-w-0">
            <Link
              to={`/inventory/goods-receipts/${receipt.id}`}
              className="focus-ring block truncate rounded-sm text-sm font-medium text-accent-700 hover:underline"
            >
              {receipt.supplierDisplayName}
            </Link>
            <span className="block text-xs text-neutral-500">{receipt.receiptDate}</span>
          </div>

          <div className="flex shrink-0 items-center gap-2">
            <span className="font-mono text-sm tabular-nums text-neutral-900">
              {formatTry(receipt.totalAmount)}
            </span>
            <StatusBadge status={receipt.status} />
          </div>
        </li>
      ))}
    </ul>
  );
}
