import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import ArchiveAction from '../components/ArchiveAction';
import { ErrorState, LoadingState } from '../components/StateMessage';
import {
  archiveFinancialAccount,
  FINANCIAL_ACCOUNT_TYPE_LABELS,
  getFinancialAccount,
} from './financialAccountsApi';
import FinancialAccountActivityPanel from './FinancialAccountActivityPanel';

export default function FinancialAccountDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [actionError, setActionError] = useState<string | null>(null);

  const account = useQuery({
    queryKey: ['financial-account', id],
    queryFn: () => getFinancialAccount(id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setActionError(null);
    await queryClient.invalidateQueries({ queryKey: ['financial-account', id] });
    await queryClient.invalidateQueries({ queryKey: ['financial-accounts'] });
  };

  const archive = useMutation({
    mutationFn: () => archiveFinancialAccount(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  if (account.isPending) {
    return <LoadingState label="Loading account…" />;
  }

  if (account.isError) {
    return <ErrorState error={account.error} />;
  }

  return (
    <section>
      <header className="page-header">
        <h2>
          {account.data.code} · {account.data.name}
          {account.data.isArchived && <span className="badge">Archived</span>}
        </h2>

        <div className="page-header__actions">
          {!account.data.isArchived && (
            <>
              <Link className="button-link" to={`/financial-accounts/${account.data.id}/edit`}>
                Edit
              </Link>
              <ArchiveAction
                label={account.data.code}
                pending={archive.isPending}
                onConfirm={() => archive.mutate()}
              />
            </>
          )}
        </div>
      </header>

      {actionError !== null && (
        <p className="state state--error" role="alert">
          {actionError}
        </p>
      )}

      <dl className="detail-list">
        <dt>Type</dt>
        <dd>{FINANCIAL_ACCOUNT_TYPE_LABELS[account.data.type]}</dd>

        <dt>Currency</dt>
        <dd>{account.data.currency}</dd>
      </dl>

      <FinancialAccountActivityPanel accountId={account.data.id} />

      <p>
        <Link to="/financial-accounts">Back to financial accounts</Link>
      </p>
    </section>
  );
}
