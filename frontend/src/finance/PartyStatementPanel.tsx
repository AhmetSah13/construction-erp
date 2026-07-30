import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { EmptyState, ErrorState, LoadingState } from '../components/StateMessage';
import { listProjects } from '../projects/projectsApi';
import {
  FINANCIAL_MOVEMENT_KIND_LABELS,
  getPartyStatement,
  type PartyStatementParams,
} from './financeSummariesApi';
import { formatTry } from './money';

interface PartyStatementPanelProps {
  readonly partyId: string;
}

export default function PartyStatementPanel({ partyId }: PartyStatementPanelProps) {
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [projectId, setProjectId] = useState('');
  const [page, setPage] = useState(1);

  const params: PartyStatementParams = {
    fromDate,
    toDate,
    projectId,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const statement = useQuery({
    queryKey: ['party-statement', partyId, params],
    queryFn: () => getPartyStatement(partyId, params),
    staleTime: 0,
  });

  const projects = useQuery({
    queryKey: ['projects', { pageSize: 200, includeArchived: true }],
    queryFn: () => listProjects({ pageSize: 200, includeArchived: true }),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  return (
    <section className="finance-panel" aria-labelledby="party-statement-heading">
      <h3 id="party-statement-heading">Supplier statement</h3>
      <p className="muted">
        Balances are derived from posted movements. Positive closing balance means the company still
        owes this supplier.
      </p>

      <div className="filters">
        <label className="filters__field">
          <span>From date</span>
          <input
            type="date"
            value={fromDate}
            aria-label="Statement from date"
            onChange={(event) => replaceFilter(() => setFromDate(event.target.value))}
          />
        </label>
        <label className="filters__field">
          <span>To date</span>
          <input
            type="date"
            value={toDate}
            aria-label="Statement to date"
            onChange={(event) => replaceFilter(() => setToDate(event.target.value))}
          />
        </label>
        <label className="filters__field">
          <span>Project</span>
          <select
            value={projectId}
            aria-label="Statement project"
            onChange={(event) => replaceFilter(() => setProjectId(event.target.value))}
          >
            <option value="">All projects</option>
            {projects.data?.items.map((project) => (
              <option key={project.id} value={project.id}>
                {project.code} · {project.name}
              </option>
            ))}
          </select>
        </label>
      </div>

      {statement.isPending && <LoadingState label="Loading statement…" />}
      {statement.isError && <ErrorState error={statement.error} />}

      {statement.isSuccess && (
        <>
          <dl className="detail-list">
            <dt>Opening balance</dt>
            <dd>{formatTry(statement.data.openingBalance)}</dd>
            <dt>Total debit</dt>
            <dd>{formatTry(statement.data.totalDebit)}</dd>
            <dt>Total credit</dt>
            <dd>{formatTry(statement.data.totalCredit)}</dd>
            <dt>Closing balance</dt>
            <dd>{formatTry(statement.data.closingBalance)}</dd>
          </dl>

          {statement.data.rows.items.length === 0 ? (
            <EmptyState>No movements match this filter.</EmptyState>
          ) : (
            <div className="table-scroll">
              <table className="data-table">
                <thead>
                  <tr>
                    <th scope="col">Date</th>
                    <th scope="col">Type</th>
                    <th scope="col">Reference</th>
                    <th scope="col">Description</th>
                    <th scope="col">Project</th>
                    <th scope="col">Debit</th>
                    <th scope="col">Credit</th>
                    <th scope="col">Balance</th>
                  </tr>
                </thead>
                <tbody>
                  {statement.data.rows.items.map((row) => (
                    <tr key={row.movementId}>
                      <td>{row.date}</td>
                      <td>{FINANCIAL_MOVEMENT_KIND_LABELS[row.movementType]}</td>
                      <td>{row.referenceNumber}</td>
                      <td>{row.description}</td>
                      <td>
                        {row.projectId === null ? (
                          '—'
                        ) : (
                          <Link to={`/projects/${row.projectId}`}>
                            {row.projectCode ?? row.projectId}
                          </Link>
                        )}
                      </td>
                      <td>{row.debit === 0 ? '—' : formatTry(row.debit)}</td>
                      <td>{row.credit === 0 ? '—' : formatTry(row.credit)}</td>
                      <td>{formatTry(row.runningBalance)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>

              <Pager
                page={statement.data.rows.page}
                pageSize={statement.data.rows.pageSize}
                totalCount={statement.data.rows.totalCount}
                onPageChange={setPage}
              />
            </div>
          )}
        </>
      )}
    </section>
  );
}
