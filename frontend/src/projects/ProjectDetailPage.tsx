import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import ArchiveAction from '../components/ArchiveAction';
import { toMessage } from '../api/errorMessage';
import { ErrorState, LoadingState } from '../components/StateMessage';
import { archiveProject, getProject, PROJECT_STATUS_LABELS } from './projectsApi';

export default function ProjectDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [archiveError, setArchiveError] = useState<string | null>(null);

  const project = useQuery({
    queryKey: ['project', id],
    queryFn: () => getProject(id!),
    enabled: id !== undefined,
  });

  const archive = useMutation({
    mutationFn: () => archiveProject(id!),
    onSuccess: async () => {
      setArchiveError(null);
      await queryClient.invalidateQueries({ queryKey: ['project', id] });
      await queryClient.invalidateQueries({ queryKey: ['projects'] });
    },
    onError: (error: unknown) => setArchiveError(toMessage(error)),
  });

  if (project.isPending) {
    return <LoadingState label="Loading project…" />;
  }

  if (project.isError) {
    return <ErrorState error={project.error} />;
  }

  return (
    <section>
      <header className="page-header">
        <h2>
          {project.data.code} · {project.data.name}
          {project.data.isArchived && <span className="badge">Archived</span>}
        </h2>

        {!project.data.isArchived && (
          <div className="page-header__actions">
            <Link className="button-link" to={`/projects/${project.data.id}/edit`}>
              Edit
            </Link>
            <ArchiveAction
              label={project.data.code}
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
        <dt>Status</dt>
        <dd>{PROJECT_STATUS_LABELS[project.data.status]}</dd>

        <dt>Customer</dt>
        <dd>
          {project.data.customerPartyId === null ? (
            '—'
          ) : (
            <Link to={`/parties/${project.data.customerPartyId}`}>
              {project.data.customerDisplayName ?? project.data.customerPartyId}
            </Link>
          )}
        </dd>

        <dt>Location</dt>
        <dd>{project.data.location ?? '—'}</dd>

        <dt>Start date</dt>
        <dd>{project.data.startDate ?? '—'}</dd>

        <dt>Expected end date</dt>
        <dd>{project.data.expectedEndDate ?? '—'}</dd>
      </dl>

      <p>
        <Link to="/projects">Back to projects</Link>
      </p>
    </section>
  );
}
