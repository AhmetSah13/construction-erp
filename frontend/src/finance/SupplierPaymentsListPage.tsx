import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { EmptyState, ErrorState, LoadingState } from '../components/StateMessage';
import { formatTry } from './money';
import {
  listSupplierPayments,
  PAYMENT_STATUS_LABELS,
  PAYMENT_STATUSES,
  type PaymentStatus,
  type SupplierPaymentListParams,
} from './supplierPaymentsApi';

export default function SupplierPaymentsListPage() {
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState<PaymentStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);

  const params: SupplierPaymentListParams = {
    search,
    status,
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const payments = useQuery({
    queryKey: ['payments', params],
    queryFn: () => listSupplierPayments(params),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  return (
    <section>
      <header className="page-header">
        <h2>Supplier payments</h2>
        <Link className="button-link" to="/payments/new">
          New payment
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
              replaceFilter(() => setStatus(event.target.value as PaymentStatus | ''))
            }
          >
            <option value="">All statuses</option>
            {PAYMENT_STATUSES.map((value) => (
              <option key={value} value={value}>
                {PAYMENT_STATUS_LABELS[value]}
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

      {payments.isPending && <LoadingState label="Loading payments…" />}
      {payments.isError && <ErrorState error={payments.error} />}

      {payments.isSuccess &&
        (payments.data.items.length === 0 ? (
          <EmptyState>
            No payments match this filter. <Link to="/payments/new">Create the first one</Link>.
          </EmptyState>
        ) : (
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col">Number</th>
                  <th scope="col">Expense</th>
                  <th scope="col">Supplier</th>
                  <th scope="col">Account</th>
                  <th scope="col">Date</th>
                  <th scope="col">Amount</th>
                  <th scope="col">Status</th>
                  <th scope="col">Actions</th>
                </tr>
              </thead>
              <tbody>
                {payments.data.items.map((payment) => (
                  <tr key={payment.id}>
                    <th scope="row">
                      <Link to={`/payments/${payment.id}`}>{payment.paymentNumber}</Link>
                    </th>
                    <td>
                      <Link to={`/expenses/${payment.expenseId}`}>
                        {payment.expenseNumber ?? payment.expenseId}
                      </Link>
                    </td>
                    <td>{payment.supplierDisplayName ?? '—'}</td>
                    <td>{payment.financialAccountCode ?? '—'}</td>
                    <td>{payment.paymentDate}</td>
                    <td>{formatTry(payment.amount)}</td>
                    <td>{PAYMENT_STATUS_LABELS[payment.status]}</td>
                    <td className="data-table__actions">
                      {payment.status === 'Draft' ? (
                        <Link to={`/payments/${payment.id}/edit`}>Edit</Link>
                      ) : (
                        <span className="muted">—</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>

            <Pager
              page={payments.data.page}
              pageSize={payments.data.pageSize}
              totalCount={payments.data.totalCount}
              onPageChange={setPage}
            />
          </div>
        ))}
    </section>
  );
}
