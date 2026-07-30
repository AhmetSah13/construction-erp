import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import ArchiveAction from '../components/ArchiveAction';
import Pager from '../components/Pager';
import { EmptyState, ErrorState, LoadingState } from '../components/StateMessage';
import {
  archiveFinancialAccount,
  FINANCIAL_ACCOUNT_TYPE_LABELS,
  FINANCIAL_ACCOUNT_TYPES,
  listFinancialAccounts,
  type FinancialAccountListParams,
  type FinancialAccountType,
} from './financialAccountsApi';

export default function FinancialAccountsListPage() {
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const [type, setType] = useState<FinancialAccountType | ''>('');
  const [includeArchived, setIncludeArchived] = useState(false);
  const [page, setPage] = useState(1);
  const [archiveError, setArchiveError] = useState<string | null>(null);

  const params: FinancialAccountListParams = {
    search,
    type,
    includeArchived,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const accounts = useQuery({
    queryKey: ['financial-accounts', params],
    queryFn: () => listFinancialAccounts(params),
  });

  const archive = useMutation({
    mutationFn: archiveFinancialAccount,
    onSuccess: async () => {
      setArchiveError(null);
      await queryClient.invalidateQueries({ queryKey: ['financial-accounts'] });
    },
    onError: (error: unknown) => setArchiveError(toMessage(error)),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  return (
    <section>
      <header className="page-header">
        <h2>Financial accounts</h2>
        <Link className="button-link" to="/financial-accounts/new">
          New account
        </Link>
      </header>

      <div className="filters">
        <label className="filters__field">
          <span>Search</span>
          <input
            type="search"
            value={search}
            placeholder="Code or name"
            aria-label="Search"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />
        </label>

        <label className="filters__field">
          <span>Type</span>
          <select
            value={type}
            aria-label="Type"
            onChange={(event) =>
              replaceFilter(() => setType(event.target.value as FinancialAccountType | ''))
            }
          >
            <option value="">All types</option>
            {FINANCIAL_ACCOUNT_TYPES.map((value) => (
              <option key={value} value={value}>
                {FINANCIAL_ACCOUNT_TYPE_LABELS[value]}
              </option>
            ))}
          </select>
        </label>

        <label className="filters__checkbox">
          <input
            type="checkbox"
            checked={includeArchived}
            onChange={(event) => replaceFilter(() => setIncludeArchived(event.target.checked))}
          />
          <span>Include archived</span>
        </label>
      </div>

      {archiveError !== null && (
        <p className="state state--error" role="alert">
          {archiveError}
        </p>
      )}

      {accounts.isPending && <LoadingState label="Loading accounts…" />}
      {accounts.isError && <ErrorState error={accounts.error} />}

      {accounts.isSuccess &&
        (accounts.data.items.length === 0 ? (
          <EmptyState>
            No accounts match this filter.{' '}
            <Link to="/financial-accounts/new">Create the first one</Link>.
          </EmptyState>
        ) : (
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col">Code</th>
                  <th scope="col">Name</th>
                  <th scope="col">Type</th>
                  <th scope="col">Currency</th>
                  <th scope="col">Actions</th>
                </tr>
              </thead>
              <tbody>
                {accounts.data.items.map((account) => (
                  <tr key={account.id}>
                    <th scope="row">
                      <Link to={`/financial-accounts/${account.id}`}>{account.code}</Link>
                      {account.isArchived && <span className="badge">Archived</span>}
                    </th>
                    <td>{account.name}</td>
                    <td>{FINANCIAL_ACCOUNT_TYPE_LABELS[account.type]}</td>
                    <td>{account.currency}</td>
                    <td className="data-table__actions">
                      {account.isArchived ? (
                        <span className="muted">—</span>
                      ) : (
                        <>
                          <Link to={`/financial-accounts/${account.id}/edit`}>Edit</Link>
                          <ArchiveAction
                            label={account.code}
                            pending={archive.isPending && archive.variables === account.id}
                            onConfirm={() => archive.mutate(account.id)}
                          />
                        </>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>

            <Pager
              page={accounts.data.page}
              pageSize={accounts.data.pageSize}
              totalCount={accounts.data.totalCount}
              onPageChange={setPage}
            />
          </div>
        ))}
    </section>
  );
}
