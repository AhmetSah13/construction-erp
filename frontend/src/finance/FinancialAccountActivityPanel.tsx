import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { EmptyState, ErrorState, LoadingState } from '../components/StateMessage';
import {
  FINANCIAL_MOVEMENT_KIND_LABELS,
  getFinancialAccountSummary,
  listFinancialAccountMovements,
  type FinancialAccountMovementParams,
} from './financeSummariesApi';
import { formatTry } from './money';

interface FinancialAccountActivityPanelProps {
  readonly accountId: string;
}

export default function FinancialAccountActivityPanel({
  accountId,
}: FinancialAccountActivityPanelProps) {
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);

  const params: FinancialAccountMovementParams = {
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const summary = useQuery({
    queryKey: ['financial-account-summary', accountId],
    queryFn: () => getFinancialAccountSummary(accountId),
    staleTime: 0,
  });

  const movements = useQuery({
    queryKey: ['financial-account-movements', accountId, params],
    queryFn: () => listFinancialAccountMovements(accountId, params),
    staleTime: 0,
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  return (
    <section className="finance-panel" aria-labelledby="account-activity-heading">
      <h3 id="account-activity-heading">Account activity</h3>
      <p className="muted">
        Figures are net movement totals from supplier payments only. They are not a bank balance:
        opening balances and collections are not modelled yet.
      </p>

      {summary.isPending && <LoadingState label="Loading account summary…" />}
      {summary.isError && <ErrorState error={summary.error} />}

      {summary.isSuccess && (
        <dl className="detail-list">
          <dt>Total outflow</dt>
          <dd>{formatTry(summary.data.totalOutflow)}</dd>
          <dt>Total reversed outflow</dt>
          <dd>{formatTry(summary.data.totalReversedOutflow)}</dd>
          <dt>Net movement amount</dt>
          <dd>{formatTry(summary.data.netMovementAmount)}</dd>
        </dl>
      )}

      <div className="filters">
        <label className="filters__field">
          <span>From date</span>
          <input
            type="date"
            value={fromDate}
            aria-label="Account movements from date"
            onChange={(event) => replaceFilter(() => setFromDate(event.target.value))}
          />
        </label>
        <label className="filters__field">
          <span>To date</span>
          <input
            type="date"
            value={toDate}
            aria-label="Account movements to date"
            onChange={(event) => replaceFilter(() => setToDate(event.target.value))}
          />
        </label>
      </div>

      {movements.isPending && <LoadingState label="Loading movements…" />}
      {movements.isError && <ErrorState error={movements.error} />}

      {movements.isSuccess &&
        (movements.data.rows.items.length === 0 ? (
          <EmptyState>No account movements match this filter.</EmptyState>
        ) : (
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col">Date</th>
                  <th scope="col">Type</th>
                  <th scope="col">Reference</th>
                  <th scope="col">Supplier</th>
                  <th scope="col">Expense</th>
                  <th scope="col">Outflow</th>
                  <th scope="col">Reversed</th>
                </tr>
              </thead>
              <tbody>
                {movements.data.rows.items.map((row) => (
                  <tr key={row.movementId}>
                    <td>{row.date}</td>
                    <td>{FINANCIAL_MOVEMENT_KIND_LABELS[row.movementType]}</td>
                    <td>{row.referenceNumber}</td>
                    <td>
                      {row.partyId === null ? (
                        '—'
                      ) : (
                        <Link to={`/parties/${row.partyId}`}>
                          {row.partyDisplayName ?? row.partyId}
                        </Link>
                      )}
                    </td>
                    <td>
                      <Link to={`/expenses/${row.expenseId}`}>
                        {row.expenseNumber ?? row.expenseId}
                      </Link>
                    </td>
                    <td>{row.outflow === 0 ? '—' : formatTry(row.outflow)}</td>
                    <td>{row.reversedOutflow === 0 ? '—' : formatTry(row.reversedOutflow)}</td>
                  </tr>
                ))}
              </tbody>
            </table>

            <Pager
              page={movements.data.rows.page}
              pageSize={movements.data.rows.pageSize}
              totalCount={movements.data.rows.totalCount}
              onPageChange={setPage}
            />
          </div>
        ))}
    </section>
  );
}
