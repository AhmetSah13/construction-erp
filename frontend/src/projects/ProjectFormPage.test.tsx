import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { listParties } from '../parties/partiesApi';
import { renderWithProviders } from '../test/renderWithProviders';
import ProjectFormPage from './ProjectFormPage';
import { createProject, type Project } from './projectsApi';

vi.mock('./projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projectsApi')>()),
  createProject: vi.fn(),
  updateProject: vi.fn(),
  getProject: vi.fn(),
}));

vi.mock('../parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../parties/partiesApi')>()),
  listParties: vi.fn(),
}));

const createProjectMock = vi.mocked(createProject);
const listPartiesMock = vi.mocked(listParties);

const created: Project = {
  id: '0198f2d0-0000-7000-8000-000000000001',
  code: 'SITE-1',
  name: 'Riverside Tower',
  customerPartyId: null,
  customerDisplayName: null,
  location: null,
  startDate: null,
  expectedEndDate: null,
  status: 'Draft',
  isArchived: false,
  createdAtUtc: '2026-07-30T09:00:00Z',
  updatedAtUtc: '2026-07-30T09:00:00Z',
};

describe('ProjectFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();

    listPartiesMock.mockResolvedValue({
      items: [],
      page: 1,
      pageSize: 200,
      totalCount: 0,
      totalPages: 0,
    });
  });

  it('refuses to submit without a code and a name', async () => {
    const user = userEvent.setup();

    renderWithProviders(<ProjectFormPage />, { route: '/projects/new' });

    await user.click(screen.getByRole('button', { name: 'Save project' }));

    expect(await screen.findByText('Code is required.')).toBeInTheDocument();
    expect(screen.getByText('Name is required.')).toBeInTheDocument();
    expect(createProjectMock).not.toHaveBeenCalled();
  });

  it('refuses an expected end date that precedes the start date', async () => {
    const user = userEvent.setup();

    renderWithProviders(<ProjectFormPage />, { route: '/projects/new' });

    await user.type(screen.getByLabelText('Code'), 'SITE-1');
    await user.type(screen.getByLabelText('Name'), 'Riverside Tower');
    await user.type(screen.getByLabelText('Start date'), '2026-08-01');
    await user.type(screen.getByLabelText('Expected end date'), '2026-07-01');

    await user.click(screen.getByRole('button', { name: 'Save project' }));

    expect(
      await screen.findByText('The expected end date cannot be earlier than the start date.'),
    ).toBeInTheDocument();
    expect(createProjectMock).not.toHaveBeenCalled();
  });

  it('creates the project and leaves the form on success', async () => {
    const user = userEvent.setup();

    createProjectMock.mockResolvedValue(created);

    renderWithProviders(<ProjectFormPage />, { route: '/projects/new' });

    await user.type(screen.getByLabelText('Code'), 'SITE-1');
    await user.type(screen.getByLabelText('Name'), 'Riverside Tower');
    await user.type(screen.getByLabelText('Location'), '  Ankara  ');

    await user.click(screen.getByRole('button', { name: 'Save project' }));

    await waitFor(() => {
      expect(createProjectMock).toHaveBeenCalledWith({
        code: 'SITE-1',
        name: 'Riverside Tower',
        status: 'Draft',
        customerPartyId: null,
        location: 'Ankara',
        startDate: null,
        expectedEndDate: null,
      });
    });

    expect(await screen.findByTestId('navigated')).toBeInTheDocument();
  });

  it('lists only parties that hold the Customer role', async () => {
    renderWithProviders(<ProjectFormPage />, { route: '/projects/new' });

    await waitFor(() => {
      expect(listPartiesMock).toHaveBeenCalledWith(expect.objectContaining({ role: 'Customer' }));
    });
  });

  it('shows the problem the server reported', async () => {
    const user = userEvent.setup();

    createProjectMock.mockRejectedValue(
      new ApiError(409, "Another project already uses the code 'SITE-1'."),
    );

    renderWithProviders(<ProjectFormPage />, { route: '/projects/new' });

    await user.type(screen.getByLabelText('Code'), 'SITE-1');
    await user.type(screen.getByLabelText('Name'), 'Riverside Tower');
    await user.click(screen.getByRole('button', { name: 'Save project' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      "Another project already uses the code 'SITE-1'.",
    );
  });

  it('shows a field-level problem the server reported', async () => {
    const user = userEvent.setup();

    createProjectMock.mockRejectedValue(
      new ApiError(400, 'One or more validation errors occurred.', {
        customerPartyId: ['The selected party does not have the Customer role.'],
      }),
    );

    renderWithProviders(<ProjectFormPage />, { route: '/projects/new' });

    await user.type(screen.getByLabelText('Code'), 'SITE-1');
    await user.type(screen.getByLabelText('Name'), 'Riverside Tower');
    await user.click(screen.getByRole('button', { name: 'Save project' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'The selected party does not have the Customer role.',
    );
  });
});
