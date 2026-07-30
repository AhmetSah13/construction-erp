import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import ConfirmAction from '../components/ConfirmAction';
import { ErrorState, LoadingState } from '../components/StateMessage';
import { formatTry } from './money';
import {
  getSupplierPayment,
  PAYMENT_STATUS_LABELS,
  postSupplierPayment,
  reverseSupplierPayment,
} from './supplierPaymentsApi';

export default function SupplierPaymentDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [actionError, setActionError] = useState<string | null>(null);

  const payment = useQuery({
    queryKey: ['payment', id],
    queryFn: () => getSupplierPayment(id!),
    enabled: id !== undefined,
  });

  const refresh = async (expenseId?: string) => {
    setActionError(null);
    await queryClient.invalidateQueries({ queryKey: ['payment', id] });
    await queryClient.invalidateQueries({ queryKey: ['payments'] });

    const relatedExpenseId = expenseId ?? payment.data?.expenseId;

    if (relatedExpenseId !== undefined) {
      await queryClient.invalidateQueries({
        queryKey: ['expense-settlement', relatedExpenseId],
      });
      await queryClient.invalidateQueries({ queryKey: ['expense', relatedExpenseId] });
    }
  };

  const post = useMutation({
    mutationFn: () => postSupplierPayment(id!),
    onSuccess: (updated) => refresh(updated.expenseId),
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: () => reverseSupplierPayment(id!),
    onSuccess: (updated) => refresh(updated.expenseId),
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  if (payment.isPending) {
    return <LoadingState label="Loading payment…" />;
  }

  if (payment.isError) {
    return <ErrorState error={payment.error} />;
  }

  const data = payment.data;
  const canEdit = data.status === 'Draft';
  const canPost = data.status === 'Draft';
  const canReverse = data.status === 'Posted' && data.reversalOfPaymentId === null;

  return (
    <section>
      <header className="page-header">
        <h2>
          {data.paymentNumber}
          <span className="badge">{PAYMENT_STATUS_LABELS[data.status]}</span>
        </h2>

        <div className="page-header__actions">
          {canEdit && (
            <Link className="button-link" to={`/payments/${data.id}/edit`}>
              Edit
            </Link>
          )}
          {canPost && (
            <ConfirmAction
              actionLabel="Post"
              confirmQuestion={`Post ${data.paymentNumber}?`}
              confirmLabel="Yes, post"
              pendingLabel="Posting…"
              pending={post.isPending}
              onConfirm={() => post.mutate()}
            />
          )}
          {canReverse && (
            <ConfirmAction
              actionLabel="Reverse"
              confirmQuestion={`Reverse ${data.paymentNumber}?`}
              confirmLabel="Yes, reverse"
              pendingLabel="Reversing…"
              pending={reverse.isPending}
              onConfirm={() => reverse.mutate()}
            />
          )}
        </div>
      </header>

      {actionError !== null && (
        <p className="state state--error" role="alert">
          {actionError}
        </p>
      )}

      <dl className="detail-list">
        <dt>Expense</dt>
        <dd>
          <Link to={`/expenses/${data.expenseId}`}>{data.expenseNumber ?? data.expenseId}</Link>
        </dd>

        <dt>Supplier</dt>
        <dd>
          <Link to={`/parties/${data.supplierPartyId}`}>
            {data.supplierDisplayName ?? data.supplierPartyId}
          </Link>
        </dd>

        <dt>Account</dt>
        <dd>
          <Link to={`/financial-accounts/${data.financialAccountId}`}>
            {data.financialAccountCode ?? data.financialAccountId}
          </Link>
        </dd>

        <dt>Date</dt>
        <dd>{data.paymentDate}</dd>

        <dt>Description</dt>
        <dd>{data.description ?? '—'}</dd>

        <dt>Amount</dt>
        <dd>{formatTry(data.amount)}</dd>

        <dt>Status</dt>
        <dd>{PAYMENT_STATUS_LABELS[data.status]}</dd>
      </dl>

      <p>
        <Link to="/payments">Back to supplier payments</Link>
      </p>
    </section>
  );
}
