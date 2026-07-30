import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import ArchiveAction from '../components/ArchiveAction';
import Pager from '../components/Pager';
import { toMessage } from '../api/errorMessage';
import { EmptyState, ErrorState, LoadingState } from '../components/StateMessage';
import {
  archiveProject,
  listProjects,
  PROJECT_STATUS_LABELS,
  PROJECT_STATUSES,
  type ProjectListParams,
  type ProjectStatus,
} from './projectsApi';

export default function ProjectsListPage() {
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const [status, setStatus] = useState<ProjectStatus | ''>('');
  const [includeArchived, setIncludeArchived] = useState(false);
  const [page, setPage] = useState(1);
  const [archiveError, setArchiveError] = useState<string | null>(null);

  const params: ProjectListParams = {
    search,
    status,
    includeArchived,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const projects = useQuery({
    queryKey: ['projects', params],
    queryFn: () => listProjects(params),
  });

  const archive = useMutation({
    mutationFn: archiveProject,
    onSuccess: async () => {
      setArchiveError(null);
      await queryClient.invalidateQueries({ queryKey: ['projects'] });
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
        <h2>Projects</h2>
        <Link className="button-link" to="/projects/new">
          New project
        </Link>
      </header>

      <div className="filters">
        <label className="filters__field">
          <span>Search</span>
          <input
            type="search"
            value={search}
            placeholder="Code, name or location"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />
        </label>

        <label className="filters__field">
          <span>Status</span>
          <select
            value={status}
            onChange={(event) =>
              replaceFilter(() => setStatus(event.target.value as ProjectStatus | ''))
            }
          >
            <option value="">All statuses</option>
            {PROJECT_STATUSES.map((value) => (
              <option key={value} value={value}>
                {PROJECT_STATUS_LABELS[value]}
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

      {projects.isPending && <LoadingState label="Loading projects…" />}
      {projects.isError && <ErrorState error={projects.error} />}

      {projects.isSuccess &&
        (projects.data.items.length === 0 ? (
          <EmptyState>
            No projects match this filter. <Link to="/projects/new">Create the first one</Link>.
          </EmptyState>
        ) : (
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col">Code</th>
                  <th scope="col">Name</th>
                  <th scope="col">Customer</th>
                  <th scope="col">Status</th>
                  <th scope="col">Actions</th>
                </tr>
              </thead>
              <tbody>
                {projects.data.items.map((project) => (
                  <tr key={project.id}>
                    <th scope="row">
                      <Link to={`/projects/${project.id}`}>{project.code}</Link>
                      {project.isArchived && <span className="badge">Archived</span>}
                    </th>
                    <td>{project.name}</td>
                    <td>{project.customerDisplayName ?? '—'}</td>
                    <td>{PROJECT_STATUS_LABELS[project.status]}</td>
                    <td className="data-table__actions">
                      {project.isArchived ? (
                        <span className="muted">—</span>
                      ) : (
                        <>
                          <Link to={`/projects/${project.id}/edit`}>Edit</Link>
                          <ArchiveAction
                            label={project.code}
                            pending={archive.isPending && archive.variables === project.id}
                            onConfirm={() => archive.mutate(project.id)}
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

      {projects.isSuccess && (
        <Pager
          page={projects.data.page}
          pageSize={projects.data.pageSize}
          totalCount={projects.data.totalCount}
          onPageChange={setPage}
        />
      )}
    </section>
  );
}
