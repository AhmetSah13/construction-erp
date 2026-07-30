import { useQuery } from '@tanstack/react-query';
import { Building2, Info, ReceiptText, Users, Wallet, type LucideIcon } from 'lucide-react';
import { Link } from 'react-router-dom';

import { listExpenses } from '../finance/expensesApi';
import { listSupplierPayments } from '../finance/supplierPaymentsApi';
import { listParties } from '../parties/partiesApi';
import { listProjects, type Project } from '../projects/projectsApi';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Alert, EmptyState, LoadingBlock, Skeleton } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';

/**
 * The landing screen.
 *
 * Every number here is a record count the API already returns as `totalCount` —
 * nothing on this page is computed in the browser. Financial totals (project
 * cost, outstanding liability, cash position) belong to the Reporting module and
 * are not shown yet: an invented figure on a finance dashboard is worse than an
 * absent one, so the gap is stated in words instead of filled in.
 */
export default function DashboardPage() {
  // One record per request: only `totalCount` is read, so a full page would be
  // payload nobody looks at.
  const countParams = { page: 1, pageSize: 1 } as const;

  const projectCount = useQuery({
    queryKey: ['projects', countParams],
    queryFn: () => listProjects(countParams),
  });

  const partyCount = useQuery({
    queryKey: ['parties', countParams],
    queryFn: () => listParties(countParams),
  });

  const expenseCount = useQuery({
    queryKey: ['expenses', countParams],
    queryFn: () => listExpenses(countParams),
  });

  const paymentCount = useQuery({
    queryKey: ['payments', countParams],
    queryFn: () => listSupplierPayments(countParams),
  });

  const recentProjectParams = { page: 1, pageSize: 5 } as const;

  const recentProjects = useQuery({
    queryKey: ['projects', recentProjectParams],
    queryFn: () => listProjects(recentProjectParams),
  });

  return (
    <>
      <PageHeader
        title="Genel Bakış"
        description="Sistemdeki güncel kayıt sayıları ve son eklenen projeler."
        actions={
          <ButtonLink variant="primary" to="/projects/new">
            Yeni proje
          </ButtonLink>
        }
      />

      <div className="mb-5 grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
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
        <CountTile
          icon={ReceiptText}
          label="Gider kaydı"
          to="/expenses"
          count={expenseCount.data?.totalCount}
          failed={expenseCount.isError}
        />
        <CountTile
          icon={Wallet}
          label="Tedarikçi ödemesi"
          to="/payments"
          count={paymentCount.data?.totalCount}
          failed={paymentCount.isError}
        />
      </div>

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
          <CardHeader title="Finansal özet" />

          <CardBody>
            {/* Deliberately not a chart of made-up numbers. */}
            <Alert tone="info" title="Hazırlanıyor">
              Proje maliyeti, tedarikçi bakiyesi ve kasa durumu Raporlama modülü tamamlandığında
              burada gösterilecek. Şimdilik bu değerler proje ve cari detay sayfalarından
              görüntülenebilir.
            </Alert>

            <ul className="mt-4 flex flex-col gap-2 text-sm">
              <li>
                <Link
                  to="/expenses"
                  className="focus-ring rounded-sm font-medium text-accent-700 hover:underline"
                >
                  Giderleri görüntüle
                </Link>
              </li>
              <li>
                <Link
                  to="/payments"
                  className="focus-ring rounded-sm font-medium text-accent-700 hover:underline"
                >
                  Tedarikçi ödemelerini görüntüle
                </Link>
              </li>
              <li>
                <Link
                  to="/financial-accounts"
                  className="focus-ring rounded-sm font-medium text-accent-700 hover:underline"
                >
                  Finansal hesapları görüntüle
                </Link>
              </li>
            </ul>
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
