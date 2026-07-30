import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { renderWithProviders } from '../test/renderWithProviders';
import ProjectsListPage from './ProjectsListPage';
import { archiveProject, listProjects, type Project } from './projectsApi';

vi.mock('./projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projectsApi')>()),
  listProjects: vi.fn(),
  archiveProject: vi.fn(),
}));

const listProjectsMock = vi.mocked(listProjects);
const archiveProjectMock = vi.mocked(archiveProject);

const riverside: Project = {
  id: '0198f2d0-0000-7000-8000-000000000001',
  code: 'SITE-1',
  name: 'Riverside Tower',
  customerPartyId: null,
  customerDisplayName: 'Boğaziçi İnşaat',
  location: 'Ankara',
  startDate: '2026-08-01',
  expectedEndDate: null,
  status: 'Active',
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

function page(items: Project[], totalCount = items.length): PagedResult<Project> {
  return { items, page: 1, pageSize: 20, totalCount, totalPages: 1 };
}

describe('ProjectsListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows the projects the API returned', async () => {
    listProjectsMock.mockResolvedValue(page([riverside]));

    renderWithProviders(<ProjectsListPage />);

    expect(await screen.findByRole('link', { name: 'SITE-1' })).toBeInTheDocument();
    expect(screen.getByText('Riverside Tower')).toBeInTheDocument();
    expect(screen.getByText('Boğaziçi İnşaat')).toBeInTheDocument();
    expect(screen.getByText('1–1 of 1 · page 1 of 1')).toBeInTheDocument();
  });

  it('shows an empty state instead of an empty table', async () => {
    listProjectsMock.mockResolvedValue(page([]));

    renderWithProviders(<ProjectsListPage />);

    expect(await screen.findByText(/No projects match this filter/)).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('reports a failed request', async () => {
    listProjectsMock.mockRejectedValue(new ApiError(403, 'You may not view projects.'));

    renderWithProviders(<ProjectsListPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent('You may not view projects.');
  });

  it('passes the search term and the archive filter to the API', async () => {
    const user = userEvent.setup();

    listProjectsMock.mockResolvedValue(page([riverside]));

    renderWithProviders(<ProjectsListPage />);

    await screen.findByRole('link', { name: 'SITE-1' });

    await user.type(screen.getByLabelText('Search'), 'river');
    await user.click(screen.getByLabelText('Include archived'));

    await waitFor(() => {
      expect(listProjectsMock).toHaveBeenLastCalledWith(
        expect.objectContaining({ search: 'river', includeArchived: true, page: 1 }),
      );
    });
  });

  it('archives a project only after the action is confirmed', async () => {
    const user = userEvent.setup();

    listProjectsMock.mockResolvedValue(page([riverside]));
    archiveProjectMock.mockResolvedValue({ ...riverside, isArchived: true });

    renderWithProviders(<ProjectsListPage />);

    await screen.findByRole('link', { name: 'SITE-1' });

    await user.click(screen.getByRole('button', { name: 'Archive' }));

    expect(archiveProjectMock).not.toHaveBeenCalled();
    expect(screen.getByText('Archive SITE-1?')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Yes, archive' }));

    await waitFor(() => {
      // React Query passes a context object as a second argument; only the identifier
      // the page chose is this test's business.
      expect(archiveProjectMock.mock.calls[0]?.[0]).toBe(riverside.id);
    });
  });

  it('leaves the project alone when the archive action is cancelled', async () => {
    const user = userEvent.setup();

    listProjectsMock.mockResolvedValue(page([riverside]));

    renderWithProviders(<ProjectsListPage />);

    await screen.findByRole('link', { name: 'SITE-1' });

    await user.click(screen.getByRole('button', { name: 'Archive' }));
    await user.click(screen.getByRole('button', { name: 'Cancel' }));

    expect(archiveProjectMock).not.toHaveBeenCalled();
    expect(screen.getByRole('button', { name: 'Archive' })).toBeInTheDocument();
  });

  it('reports a failed archive without hiding the row', async () => {
    const user = userEvent.setup();

    listProjectsMock.mockResolvedValue(page([riverside]));
    archiveProjectMock.mockRejectedValue(new ApiError(409, 'This project is already archived.'));

    renderWithProviders(<ProjectsListPage />);

    await screen.findByRole('link', { name: 'SITE-1' });

    await user.click(screen.getByRole('button', { name: 'Archive' }));
    await user.click(screen.getByRole('button', { name: 'Yes, archive' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('This project is already archived.');
    expect(screen.getByRole('link', { name: 'SITE-1' })).toBeInTheDocument();
  });

  it('offers no archive action for an already archived project', async () => {
    listProjectsMock.mockResolvedValue(page([{ ...riverside, isArchived: true }]));

    renderWithProviders(<ProjectsListPage />);

    const row = (await screen.findByRole('link', { name: 'SITE-1' })).closest('tr')!;

    expect(within(row).getByText('Archived')).toBeInTheDocument();
    expect(within(row).queryByRole('button', { name: 'Archive' })).not.toBeInTheDocument();
  });
});
