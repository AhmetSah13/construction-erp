import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { EmptyState, ErrorState, LoadingState } from '../components/StateMessage';
import {
  EXPENSE_STATUS_LABELS,
  EXPENSE_STATUSES,
  listExpenses,
  type ExpenseListParams,
  type ExpenseStatus,
} from './expensesApi';
import { formatTry } from './money';

export default function ExpensesListPage() {
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState<ExpenseStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);

  const params: ExpenseListParams = {
    search,
    status,
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const expenses = useQuery({
    queryKey: ['expenses', params],
    queryFn: () => listExpenses(params),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  return (
    <section>
      <header className="page-header">
        <h2>Expenses</h2>
        <Link className="button-link" to="/expenses/new">
          New expense
        </Link>
      </header>

      <div className="filters">
        <label className="filters__field">
          <span>Search</span>
          <input
            type="search"
            value={search}
            placeholder="Number or description"
            aria-label="Search"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />
        </label>

        <label className="filters__field">
          <span>Status</span>
          <select
            value={status}
            aria-label="Status"
            onChange={(event) =>
              replaceFilter(() => setStatus(event.target.value as ExpenseStatus | ''))
            }
          >
            <option value="">All statuses</option>
            {EXPENSE_STATUSES.map((value) => (
              <option key={value} value={value}>
                {EXPENSE_STATUS_LABELS[value]}
              </option>
            ))}
          </select>
        </label>

        <label className="filters__field">
          <span>From date</span>
          <input
            type="date"
            value={fromDate}
            aria-label="From date"
            onChange={(event) => replaceFilter(() => setFromDate(event.target.value))}
          />
        </label>

        <label className="filters__field">
          <span>To date</span>
          <input
            type="date"
            value={toDate}
            aria-label="To date"
            onChange={(event) => replaceFilter(() => setToDate(event.target.value))}
          />
        </label>
      </div>

      {expenses.isPending && <LoadingState label="Loading expenses…" />}
      {expenses.isError && <ErrorState error={expenses.error} />}

      {expenses.isSuccess &&
        (expenses.data.items.length === 0 ? (
          <EmptyState>
            No expenses match this filter. <Link to="/expenses/new">Create the first one</Link>.
          </EmptyState>
        ) : (
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col">Number</th>
                  <th scope="col">Supplier</th>
                  <th scope="col">Project</th>
                  <th scope="col">Date</th>
                  <th scope="col">Amount</th>
                  <th scope="col">Status</th>
                  <th scope="col">Actions</th>
                </tr>
              </thead>
              <tbody>
                {expenses.data.items.map((expense) => (
                  <tr key={expense.id}>
                    <th scope="row">
                      <Link to={`/expenses/${expense.id}`}>{expense.expenseNumber}</Link>
                    </th>
                    <td>{expense.supplierDisplayName ?? '—'}</td>
                    <td>{expense.projectCode ?? '—'}</td>
                    <td>{expense.expenseDate}</td>
                    <td>{formatTry(expense.amount)}</td>
                    <td>{EXPENSE_STATUS_LABELS[expense.status]}</td>
                    <td className="data-table__actions">
                      {expense.status === 'Draft' ? (
                        <Link to={`/expenses/${expense.id}/edit`}>Edit</Link>
                      ) : (
                        <span className="muted">—</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>

            <Pager
              page={expenses.data.page}
              pageSize={expenses.data.pageSize}
              totalCount={expenses.data.totalCount}
              onPageChange={setPage}
            />
          </div>
        ))}
    </section>
  );
}
