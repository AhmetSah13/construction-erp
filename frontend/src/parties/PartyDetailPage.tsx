import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import ArchiveAction from '../components/ArchiveAction';
import { toMessage } from '../api/errorMessage';
import { ErrorState, LoadingState } from '../components/StateMessage';
import { archiveParty, getParty } from './partiesApi';

export default function PartyDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [archiveError, setArchiveError] = useState<string | null>(null);

  const party = useQuery({
    queryKey: ['party', id],
    queryFn: () => getParty(id!),
    enabled: id !== undefined,
  });

  const archive = useMutation({
    mutationFn: () => archiveParty(id!),
    onSuccess: async () => {
      setArchiveError(null);
      await queryClient.invalidateQueries({ queryKey: ['party', id] });
      await queryClient.invalidateQueries({ queryKey: ['parties'] });
    },
    onError: (error: unknown) => setArchiveError(toMessage(error)),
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

        {!party.data.isArchived && (
          <div className="page-header__actions">
            <Link className="button-link" to={`/parties/${party.data.id}/edit`}>
              Edit
            </Link>
            <ArchiveAction
              label={party.data.displayName}
              pending={archive.isPending}
              onConfirm={() => archive.mutate()}
            />
          </div>
        )}
      </header>

      {archiveError !== null && (
        <p className="state state--error" role="alert">
          {archiveError}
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

      <p>
        <Link to="/parties">Back to parties</Link>
      </p>
    </section>
  );
}
