import { useQuery } from '@tanstack/react-query';
import { HandCoins, Hammer, Wallet } from 'lucide-react';

import StatTile from '../ui/StatTile';
import { getProjectCostSummary, getProjectRevenueSummary } from './financeSummariesApi';
import { formatTry } from './money';

interface ProjectHeadlineStatsProps {
  readonly projectId: string;
}

/**
 * The three figures a site manager actually opens a project to check, shown
 * before anything else on the page.
 *
 * Every figure here is read from the same project-scoped summary endpoints
 * `ProjectCostPanel` and `ProjectReceivablePanel` already call — same query
 * keys and params, so this never issues a second network request, and it never
 * sums or derives anything itself. There is no project-level "tedarikçi borcu"
 * tile here: the backend does not expose an accumulated outstanding-payable
 * figure at the project level (only the opening position does), and this
 * component only shows numbers the API already computed.
 */
export default function ProjectHeadlineStats({ projectId }: ProjectHeadlineStatsProps) {
  const cost = useQuery({
    queryKey: [
      'project-cost-summary',
      projectId,
      { fromDate: '', toDate: '', includeMonthlyBreakdown: true },
    ],
    queryFn: () =>
      getProjectCostSummary(projectId, { fromDate: '', toDate: '', includeMonthlyBreakdown: true }),
    staleTime: 0,
  });

  const revenue = useQuery({
    queryKey: ['project-revenue-summary', projectId],
    queryFn: () => getProjectRevenueSummary(projectId),
    staleTime: 0,
  });

  return (
    <div className="mb-4 grid grid-cols-1 gap-3 sm:grid-cols-3">
      <StatTile
        icon={Wallet}
        label="Toplam Proje Maliyeti"
        emphasis
        loading={cost.isPending}
        failed={cost.isError}
        value={formatTry(cost.data?.totalProjectCost ?? cost.data?.netProjectCost ?? 0)}
      />
      <StatTile
        icon={Hammer}
        label="Malzeme Maliyeti"
        loading={cost.isPending}
        failed={cost.isError}
        value={formatTry(cost.data?.netMaterialCost ?? 0)}
      />
      <StatTile
        icon={HandCoins}
        label="Müşteriden Kalan Alacak"
        loading={revenue.isPending}
        failed={revenue.isError}
        value={formatTry(revenue.data?.outstandingAmount ?? 0)}
      />
    </div>
  );
}
