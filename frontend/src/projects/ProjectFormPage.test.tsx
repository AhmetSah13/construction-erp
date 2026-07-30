import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { listParties } from '../parties/partiesApi';
import { renderWithProviders } from '../test/renderWithProviders';
import ProjectFormPage from './ProjectFormPage';
import { createProject, getProject, updateProject, type Project } from './projectsApi';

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
const updateProjectMock = vi.mocked(updateProject);
const getProjectMock = vi.mocked(getProject);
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

    expect(screen.getByRole('heading', { name: 'Yeni Proje' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Proje kodu zorunludur.')).toBeInTheDocument();
    expect(screen.getByText('Proje adı zorunludur.')).toBeInTheDocument();
    expect(createProjectMock).not.toHaveBeenCalled();
  });

  it('refuses an expected end date that precedes the start date', async () => {
    const user = userEvent.setup();

    renderWithProviders(<ProjectFormPage />, { route: '/projects/new' });

    await user.type(screen.getByLabelText(/Proje Kodu/), 'SITE-1');
    await user.type(screen.getByLabelText(/Proje Adı/), 'Riverside Tower');
    await user.type(screen.getByLabelText('Başlangıç Tarihi'), '2026-08-01');
    await user.type(screen.getByLabelText('Tahmini Bitiş Tarihi'), '2026-07-01');

    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(
      await screen.findByText('Tahmini bitiş tarihi başlangıç tarihinden önce olamaz.'),
    ).toBeInTheDocument();
    expect(createProjectMock).not.toHaveBeenCalled();
  });

  it('creates the project and leaves the form on success', async () => {
    const user = userEvent.setup();

    createProjectMock.mockResolvedValue(created);

    renderWithProviders(<ProjectFormPage />, { route: '/projects/new' });

    await user.type(screen.getByLabelText(/Proje Kodu/), 'SITE-1');
    await user.type(screen.getByLabelText(/Proje Adı/), 'Riverside Tower');
    await user.type(screen.getByLabelText('Konum'), '  Ankara  ');

    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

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

  it('loads an existing project for edit and saves updates', async () => {
    const user = userEvent.setup();

    getProjectMock.mockResolvedValue(created);
    updateProjectMock.mockResolvedValue({ ...created, name: 'Riverside Tower Updated' });

    renderWithProviders(<ProjectFormPage />, {
      route: `/projects/${created.id}/edit`,
      path: '/projects/:id/edit',
    });

    expect(await screen.findByRole('heading', { name: 'Projeyi Düzenle' })).toBeInTheDocument();
    expect(screen.getByLabelText(/Proje Kodu/)).toHaveValue('SITE-1');

    await user.clear(screen.getByLabelText(/Proje Adı/));
    await user.type(screen.getByLabelText(/Proje Adı/), 'Riverside Tower Updated');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(updateProjectMock).toHaveBeenCalledWith(
        created.id,
        expect.objectContaining({ name: 'Riverside Tower Updated' }),
      );
    });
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

    await user.type(screen.getByLabelText(/Proje Kodu/), 'SITE-1');
    await user.type(screen.getByLabelText(/Proje Adı/), 'Riverside Tower');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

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

    await user.type(screen.getByLabelText(/Proje Kodu/), 'SITE-1');
    await user.type(screen.getByLabelText(/Proje Adı/), 'Riverside Tower');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'The selected party does not have the Customer role.',
    );
  });

  it('blocks editing when the project is archived', async () => {
    getProjectMock.mockResolvedValue({ ...created, isArchived: true });

    renderWithProviders(<ProjectFormPage />, {
      route: `/projects/${created.id}/edit`,
      path: '/projects/:id/edit',
    });

    expect(
      await screen.findByText('Bu proje arşivlendiği için artık düzenlenemez.'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
  });
});
