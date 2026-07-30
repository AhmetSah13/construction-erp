import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import ArchiveAction from '../components/ArchiveAction';
import Pager from '../components/Pager';
import { toMessage } from '../api/errorMessage';
import { EmptyState, ErrorState, LoadingState } from '../components/StateMessage';
import {
  archiveParty,
  listParties,
  PARTY_KINDS,
  PARTY_ROLES,
  type PartyKind,
  type PartyListParams,
  type PartyRole,
} from './partiesApi';

export default function PartiesListPage() {
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const [role, setRole] = useState<PartyRole | ''>('');
  const [kind, setKind] = useState<PartyKind | ''>('');
  const [includeArchived, setIncludeArchived] = useState(false);
  const [page, setPage] = useState(1);
  const [archiveError, setArchiveError] = useState<string | null>(null);

  const params: PartyListParams = {
    search,
    role,
    kind,
    includeArchived,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const parties = useQuery({
    queryKey: ['parties', params],
    queryFn: () => listParties(params),
  });

  const archive = useMutation({
    mutationFn: archiveParty,
    onSuccess: async () => {
      setArchiveError(null);
      await queryClient.invalidateQueries({ queryKey: ['parties'] });
    },
    onError: (error: unknown) => setArchiveError(toMessage(error)),
  });

  /** Any change to the filter invalidates the current page number. */
  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  return (
    <section>
      <header className="page-header">
        <h2>Parties</h2>
        <Link className="button-link" to="/parties/new">
          New party
        </Link>
      </header>

      <div className="filters">
        <label className="filters__field">
          <span>Search</span>
          <input
            type="search"
            value={search}
            placeholder="Name, tax number or email"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />
        </label>

        <label className="filters__field">
          <span>Role</span>
          <select
            value={role}
            onChange={(event) => replaceFilter(() => setRole(event.target.value as PartyRole | ''))}
          >
            <option value="">All roles</option>
            {PARTY_ROLES.map((value) => (
              <option key={value} value={value}>
                {value}
              </option>
            ))}
          </select>
        </label>

        <label className="filters__field">
          <span>Kind</span>
          <select
            value={kind}
            onChange={(event) => replaceFilter(() => setKind(event.target.value as PartyKind | ''))}
          >
            <option value="">Any kind</option>
            {PARTY_KINDS.map((value) => (
              <option key={value} value={value}>
                {value}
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

      {parties.isPending && <LoadingState label="Loading parties…" />}
      {parties.isError && <ErrorState error={parties.error} />}

      {parties.isSuccess &&
        (parties.data.items.length === 0 ? (
          <EmptyState>
            No parties match this filter. <Link to="/parties/new">Create the first one</Link>.
          </EmptyState>
        ) : (
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col">Name</th>
                  <th scope="col">Kind</th>
                  <th scope="col">Roles</th>
                  <th scope="col">Contact</th>
                  <th scope="col">Actions</th>
                </tr>
              </thead>
              <tbody>
                {parties.data.items.map((party) => (
                  <tr key={party.id}>
                    <th scope="row">
                      <Link to={`/parties/${party.id}`}>{party.displayName}</Link>
                      {party.isArchived && <span className="badge">Archived</span>}
                    </th>
                    <td>{party.kind}</td>
                    <td>{party.roles.join(', ')}</td>
                    <td>{party.email ?? party.phone ?? '—'}</td>
                    <td className="data-table__actions">
                      {party.isArchived ? (
                        <span className="muted">—</span>
                      ) : (
                        <>
                          <Link to={`/parties/${party.id}/edit`}>Edit</Link>
                          <ArchiveAction
                            label={party.displayName}
                            pending={archive.isPending && archive.variables === party.id}
                            onConfirm={() => archive.mutate(party.id)}
                          />
                        </>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ))}

      {parties.isSuccess && (
        <Pager
          page={parties.data.page}
          pageSize={parties.data.pageSize}
          totalCount={parties.data.totalCount}
          onPageChange={setPage}
        />
      )}
    </section>
  );
}
