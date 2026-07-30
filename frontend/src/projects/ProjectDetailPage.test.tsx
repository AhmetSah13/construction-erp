import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { getProjectCostSummary } from '../finance/financeSummariesApi';
import { renderWithProviders } from '../test/renderWithProviders';
import ProjectDetailPage from './ProjectDetailPage';
import { getProject, restoreProject, type Project } from './projectsApi';

vi.mock('./projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projectsApi')>()),
  getProject: vi.fn(),
  archiveProject: vi.fn(),
  restoreProject: vi.fn(),
}));

vi.mock('../finance/financeSummariesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../finance/financeSummariesApi')>()),
  getProjectCostSummary: vi.fn(),
}));

const getProjectMock = vi.mocked(getProject);
const restoreProjectMock = vi.mocked(restoreProject);
const getCostMock = vi.mocked(getProjectCostSummary);

const riverside: Project = {
  id: '0198f2d0-0000-7000-8000-000000000001',
  code: 'SITE-1',
  name: 'Riverside Tower',
  customerPartyId: null,
  customerDisplayName: null,
  location: 'Ankara',
  startDate: '2026-08-01',
  expectedEndDate: null,
  status: 'Active',
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

describe('ProjectDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    getCostMock.mockResolvedValue({
      projectId: riverside.id,
      projectCode: riverside.code,
      projectName: riverside.name,
      currency: 'TRY',
      fromDate: null,
      toDate: null,
      postedExpenseAmount: 0,
      reversedExpenseAmount: 0,
      netProjectCost: 0,
      supplierPaymentAmount: 0,
      postedExpenseCount: 0,
      monthlyBreakdown: [],
    });
  });

  it('offers Restore on an archived project and refreshes after success', async () => {
    const user = userEvent.setup();
    const archived = { ...riverside, isArchived: true };
    const restored = { ...riverside, isArchived: false };

    getProjectMock.mockResolvedValueOnce(archived).mockResolvedValue(restored);
    restoreProjectMock.mockResolvedValue(restored);

    renderWithProviders(<ProjectDetailPage />, {
      route: `/projects/${riverside.id}`,
      path: '/projects/:id',
    });

    expect(await screen.findByText('Archived')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Restore' }));

    await waitFor(() => {
      expect(restoreProjectMock).toHaveBeenCalledWith(riverside.id);
    });

    await waitFor(() => {
      expect(screen.queryByText('Archived')).not.toBeInTheDocument();
      expect(screen.getByRole('link', { name: 'Edit' })).toBeInTheDocument();
    });
  });

  it('reports a failed restore without clearing the archived badge', async () => {
    const user = userEvent.setup();

    getProjectMock.mockResolvedValue({ ...riverside, isArchived: true });
    restoreProjectMock.mockRejectedValue(new ApiError(409, 'This project is not archived.'));

    renderWithProviders(<ProjectDetailPage />, {
      route: `/projects/${riverside.id}`,
      path: '/projects/:id',
    });

    await screen.findByText('Archived');
    await user.click(screen.getByRole('button', { name: 'Restore' }));

    expect(await screen.findByText('This project is not archived.')).toBeInTheDocument();
    expect(screen.getByText('Archived')).toBeInTheDocument();
  });

  it('does not offer Restore on an active project', async () => {
    getProjectMock.mockResolvedValue(riverside);

    renderWithProviders(<ProjectDetailPage />, {
      route: `/projects/${riverside.id}`,
      path: '/projects/:id',
    });

    await screen.findByRole('link', { name: 'Edit' });
    expect(screen.queryByRole('button', { name: 'Restore' })).not.toBeInTheDocument();
  });
});
