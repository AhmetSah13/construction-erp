import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import ConfirmAction from '../components/ConfirmAction';
import { ErrorState, LoadingState } from '../components/StateMessage';
import {
  EXPENSE_STATUS_LABELS,
  getExpense,
  getExpenseSettlementSummary,
  postExpense,
  reverseExpense,
} from './expensesApi';
import { formatTry } from './money';
import { listSupplierPayments, PAYMENT_STATUS_LABELS } from './supplierPaymentsApi';

export default function ExpenseDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [actionError, setActionError] = useState<string | null>(null);

  const expense = useQuery({
    queryKey: ['expense', id],
    queryFn: () => getExpense(id!),
    enabled: id !== undefined,
  });

  const settlement = useQuery({
    queryKey: ['expense-settlement', id],
    queryFn: () => getExpenseSettlementSummary(id!),
    enabled: id !== undefined && expense.data?.status === 'Posted',
  });

  const relatedPayments = useQuery({
    queryKey: ['payments', { expenseId: id, pageSize: 50 }],
    queryFn: () => listSupplierPayments({ expenseId: id!, pageSize: 50 }),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setActionError(null);
    await queryClient.invalidateQueries({ queryKey: ['expense', id] });
    await queryClient.invalidateQueries({ queryKey: ['expenses'] });
    await queryClient.invalidateQueries({ queryKey: ['expense-settlement', id] });
    await queryClient.invalidateQueries({ queryKey: ['payments'] });
  };

  const post = useMutation({
    mutationFn: () => postExpense(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: () => reverseExpense(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  if (expense.isPending) {
    return <LoadingState label="Loading expense…" />;
  }

  if (expense.isError) {
    return <ErrorState error={expense.error} />;
  }

  const data = expense.data;
  const canEdit = data.status === 'Draft';
  const canPost = data.status === 'Draft';
  const canReverse = data.status === 'Posted' && data.reversalOfExpenseId === null;
  const canRecordPayment = data.status === 'Posted' && data.reversalOfExpenseId === null;

  return (
    <section>
      <header className="page-header">
        <h2>
          {data.expenseNumber}
          <span className="badge">{EXPENSE_STATUS_LABELS[data.status]}</span>
        </h2>

        <div className="page-header__actions">
          {canEdit && (
            <Link className="button-link" to={`/expenses/${data.id}/edit`}>
              Edit
            </Link>
          )}
          {canPost && (
            <ConfirmAction
              actionLabel="Post"
              confirmQuestion={`Post ${data.expenseNumber}?`}
              confirmLabel="Yes, post"
              pendingLabel="Posting…"
              pending={post.isPending}
              onConfirm={() => post.mutate()}
            />
          )}
          {canReverse && (
            <ConfirmAction
              actionLabel="Reverse"
              confirmQuestion={`Reverse ${data.expenseNumber}?`}
              confirmLabel="Yes, reverse"
              pendingLabel="Reversing…"
              pending={reverse.isPending}
              onConfirm={() => reverse.mutate()}
            />
          )}
          {canRecordPayment && (
            <Link className="button-link" to={`/payments/new?expenseId=${data.id}`}>
              Record payment
            </Link>
          )}
        </div>
      </header>

      {actionError !== null && (
        <p className="state state--error" role="alert">
          {actionError}
        </p>
      )}

      <dl className="detail-list">
        <dt>Supplier</dt>
        <dd>
          <Link to={`/parties/${data.supplierPartyId}`}>
            {data.supplierDisplayName ?? data.supplierPartyId}
          </Link>
        </dd>

        <dt>Project</dt>
        <dd>
          {data.projectId === null ? (
            '—'
          ) : (
            <Link to={`/projects/${data.projectId}`}>
              {data.projectCode ?? data.projectId}
              {data.projectName !== null ? ` · ${data.projectName}` : ''}
            </Link>
          )}
        </dd>

        <dt>Date</dt>
        <dd>{data.expenseDate}</dd>

        <dt>Description</dt>
        <dd>{data.description}</dd>

        <dt>Amount</dt>
        <dd>{formatTry(data.amount)}</dd>

        <dt>Status</dt>
        <dd>{EXPENSE_STATUS_LABELS[data.status]}</dd>
      </dl>

      {data.status === 'Posted' && (
        <section className="settlement-panel" aria-labelledby="settlement-heading">
          <h3 id="settlement-heading">Settlement</h3>

          {settlement.isPending && <LoadingState label="Loading settlement…" />}
          {settlement.isError && <ErrorState error={settlement.error} />}

          {settlement.isSuccess && (
            <dl className="detail-list">
              <dt>Expense amount</dt>
              <dd>{formatTry(settlement.data.expenseAmount)}</dd>

              <dt>Posted payments</dt>
              <dd>{formatTry(settlement.data.postedPaymentAmount)}</dd>

              <dt>Remaining</dt>
              <dd>{formatTry(settlement.data.remainingAmount)}</dd>

              <dt>Fully settled</dt>
              <dd>{settlement.data.isFullySettled ? 'Yes' : 'No'}</dd>
            </dl>
          )}
        </section>
      )}

      <section className="related-payments" aria-labelledby="related-payments-heading">
        <h3 id="related-payments-heading">Related payments</h3>

        {relatedPayments.isPending && <LoadingState label="Loading payments…" />}
        {relatedPayments.isError && <ErrorState error={relatedPayments.error} />}

        {relatedPayments.isSuccess &&
          (relatedPayments.data.items.length === 0 ? (
            <p className="muted">No payments recorded against this expense yet.</p>
          ) : (
            <div className="table-scroll">
              <table className="data-table">
                <thead>
                  <tr>
                    <th scope="col">Number</th>
                    <th scope="col">Date</th>
                    <th scope="col">Account</th>
                    <th scope="col">Amount</th>
                    <th scope="col">Status</th>
                  </tr>
                </thead>
                <tbody>
                  {relatedPayments.data.items.map((payment) => (
                    <tr key={payment.id}>
                      <th scope="row">
                        <Link to={`/payments/${payment.id}`}>{payment.paymentNumber}</Link>
                      </th>
                      <td>{payment.paymentDate}</td>
                      <td>{payment.financialAccountCode ?? '—'}</td>
                      <td>{formatTry(payment.amount)}</td>
                      <td>{PAYMENT_STATUS_LABELS[payment.status]}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          ))}
      </section>

      <p>
        <Link to="/expenses">Back to expenses</Link>
      </p>
    </section>
  );
}
