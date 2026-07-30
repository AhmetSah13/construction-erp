import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import ArchiveAction from '../components/ArchiveAction';
import { toMessage } from '../api/errorMessage';
import { ErrorState, LoadingState } from '../components/StateMessage';
import PartyStatementPanel from '../finance/PartyStatementPanel';
import { archiveParty, getParty, restoreParty } from './partiesApi';

export default function PartyDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [actionError, setActionError] = useState<string | null>(null);

  const party = useQuery({
    queryKey: ['party', id],
    queryFn: () => getParty(id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setActionError(null);
    await queryClient.invalidateQueries({ queryKey: ['party', id] });
    await queryClient.invalidateQueries({ queryKey: ['parties'] });
  };

  const archive = useMutation({
    mutationFn: () => archiveParty(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const restore = useMutation({
    mutationFn: () => restoreParty(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  if (party.isPending) {
    return <LoadingState label="Loading party…" />;
  }

  if (party.isError) {
    return <ErrorState error={party.error} />;
  }

  return (
    <section>
      <header className="page-header">
        <h2>
          {party.data.displayName}
          {party.data.isArchived && <span className="badge">Archived</span>}
        </h2>

        <div className="page-header__actions">
          {!party.data.isArchived ? (
            <>
              <Link className="button-link" to={`/parties/${party.data.id}/edit`}>
                Edit
              </Link>
              <ArchiveAction
                label={party.data.displayName}
                pending={archive.isPending}
                onConfirm={() => archive.mutate()}
              />
            </>
          ) : (
            <button type="button" onClick={() => restore.mutate()} disabled={restore.isPending}>
              {restore.isPending ? 'Restoring…' : 'Restore'}
            </button>
          )}
        </div>
      </header>

      {actionError !== null && (
        <p className="state state--error" role="alert">
          {actionError}
        </p>
      )}

      <dl className="detail-list">
        <dt>Kind</dt>
        <dd>{party.data.kind}</dd>

        <dt>Roles</dt>
        <dd>{party.data.roles.join(', ')}</dd>

        <dt>Tax number</dt>
        <dd>{party.data.taxNumber ?? '—'}</dd>

        <dt>Tax office</dt>
        <dd>{party.data.taxOffice ?? '—'}</dd>

        <dt>Email</dt>
        <dd>{party.data.email ?? '—'}</dd>

        <dt>Phone</dt>
        <dd>{party.data.phone ?? '—'}</dd>

        <dt>Address</dt>
        <dd>{party.data.address ?? '—'}</dd>
      </dl>

      {(party.data.roles.includes('Supplier') || party.data.roles.includes('Subcontractor')) && (
        <PartyStatementPanel partyId={party.data.id} />
      )}

      <p>
        <Link to="/parties">Back to parties</Link>
      </p>
    </section>
  );
}
