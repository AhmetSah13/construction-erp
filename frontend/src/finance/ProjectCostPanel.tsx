import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';

import { ErrorState, LoadingState } from '../components/StateMessage';
import { getProjectCostSummary, type ProjectCostSummaryParams } from './financeSummariesApi';
import { formatTry } from './money';

interface ProjectCostPanelProps {
  readonly projectId: string;
}

export default function ProjectCostPanel({ projectId }: ProjectCostPanelProps) {
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');

  const params: ProjectCostSummaryParams = {
    fromDate,
    toDate,
    includeMonthlyBreakdown: true,
  };

  const summary = useQuery({
    queryKey: ['project-cost-summary', projectId, params],
    queryFn: () => getProjectCostSummary(projectId, params),
    staleTime: 0,
  });

  return (
    <section className="finance-panel" aria-labelledby="project-cost-heading">
      <h3 id="project-cost-heading">Project cost</h3>
      <p className="muted">
        Net project cost comes from posted expense liability movements only. Supplier payments
        settle cash and liability; they do not reduce project cost.
      </p>

      <div className="filters">
        <label className="filters__field">
          <span>From date</span>
          <input
            type="date"
            value={fromDate}
            aria-label="Cost from date"
            onChange={(event) => setFromDate(event.target.value)}
          />
        </label>
        <label className="filters__field">
          <span>To date</span>
          <input
            type="date"
            value={toDate}
            aria-label="Cost to date"
            onChange={(event) => setToDate(event.target.value)}
          />
        </label>
      </div>

      {summary.isPending && <LoadingState label="Loading project cost…" />}
      {summary.isError && <ErrorState error={summary.error} />}

      {summary.isSuccess && (
        <>
          <dl className="detail-list">
            <dt>Posted expenses</dt>
            <dd>{formatTry(summary.data.postedExpenseAmount)}</dd>
            <dt>Reversed expenses</dt>
            <dd>{formatTry(summary.data.reversedExpenseAmount)}</dd>
            <dt>Net project cost</dt>
            <dd>{formatTry(summary.data.netProjectCost)}</dd>
            <dt>Supplier payments (info)</dt>
            <dd>{formatTry(summary.data.supplierPaymentAmount)}</dd>
            <dt>Posted expense count</dt>
            <dd>{summary.data.postedExpenseCount}</dd>
          </dl>

          {summary.data.monthlyBreakdown.length > 0 && (
            <div className="table-scroll">
              <table className="data-table">
                <thead>
                  <tr>
                    <th scope="col">Month</th>
                    <th scope="col">Posted</th>
                    <th scope="col">Reversed</th>
                    <th scope="col">Net cost</th>
                    <th scope="col">Payments</th>
                  </tr>
                </thead>
                <tbody>
                  {summary.data.monthlyBreakdown.map((row) => (
                    <tr key={`${row.year}-${row.month}`}>
                      <td>
                        {row.year}-{String(row.month).padStart(2, '0')}
                      </td>
                      <td>{formatTry(row.postedExpenseAmount)}</td>
                      <td>{formatTry(row.reversedExpenseAmount)}</td>
                      <td>{formatTry(row.netProjectCost)}</td>
                      <td>{formatTry(row.supplierPaymentAmount)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}
    </section>
  );
}
