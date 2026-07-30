import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import type { PagedResult } from '../api/pagination';
import { renderWithProviders } from '../test/renderWithProviders';
import ProjectsListPage from './ProjectsListPage';
import { archiveProject, listProjects, restoreProject, type Project } from './projectsApi';

vi.mock('./projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projectsApi')>()),
  listProjects: vi.fn(),
  archiveProject: vi.fn(),
  restoreProject: vi.fn(),
}));

const listProjectsMock = vi.mocked(listProjects);
const archiveProjectMock = vi.mocked(archiveProject);
const restoreProjectMock = vi.mocked(restoreProject);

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

async function openRowMenu(user: ReturnType<typeof userEvent.setup>, code: string): Promise<void> {
  await user.click(screen.getByRole('button', { name: `${code} işlemleri` }));
}

describe('ProjectsListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows Turkish list chrome and the projects the API returned', async () => {
    listProjectsMock.mockResolvedValue(page([riverside]));

    renderWithProviders(<ProjectsListPage />);

    expect(await screen.findByRole('heading', { name: 'Projeler' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni Proje' })).toBeInTheDocument();
    expect(await screen.findByRole('link', { name: 'SITE-1' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Proje Kodu' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Proje Adı' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Müşteri' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Durum' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'İşlemler' })).toBeInTheDocument();

    expect(screen.getByText('Riverside Tower')).toBeInTheDocument();
    expect(screen.getByText('Boğaziçi İnşaat')).toBeInTheDocument();
    expect(screen.getAllByText('Aktif').length).toBeGreaterThan(0);
    expect(screen.getByText('1–1 / 1 · sayfa 1 / 1')).toBeInTheDocument();
  });

  it('shows a loading skeleton while the list is pending', () => {
    listProjectsMock.mockReturnValue(new Promise(() => undefined));

    renderWithProviders(<ProjectsListPage />);

    expect(screen.getByRole('status')).toHaveTextContent('Projeler yükleniyor…');
  });

  it('shows an empty state instead of an empty table', async () => {
    listProjectsMock.mockResolvedValue(page([]));

    renderWithProviders(<ProjectsListPage />);

    expect(await screen.findByText('Proje bulunamadı')).toBeInTheDocument();
    expect(screen.getByText(/Bu filtreye uyan proje yok/)).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('reports a failed request', async () => {
    listProjectsMock.mockRejectedValue(new ApiError(403, 'You may not view projects.'));

    renderWithProviders(<ProjectsListPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent('You may not view projects.');
  });

  it('passes the search term, status and archive filter to the API', async () => {
    const user = userEvent.setup();

    listProjectsMock.mockResolvedValue(page([riverside]));

    renderWithProviders(<ProjectsListPage />);

    await screen.findByRole('link', { name: 'SITE-1' });

    await user.type(screen.getByLabelText('Ara'), 'river');
    await user.selectOptions(screen.getByLabelText('Durum'), 'Active');
    await user.click(screen.getByLabelText('Arşivlenenleri Göster'));

    await waitFor(() => {
      expect(listProjectsMock).toHaveBeenLastCalledWith(
        expect.objectContaining({
          search: 'river',
          status: 'Active',
          includeArchived: true,
          page: 1,
        }),
      );
    });
  });

  it('archives a project from the action menu only after confirmation', async () => {
    const user = userEvent.setup();

    listProjectsMock.mockResolvedValue(page([riverside]));
    archiveProjectMock.mockResolvedValue({ ...riverside, isArchived: true });

    renderWithProviders(<ProjectsListPage />);

    await screen.findByRole('link', { name: 'SITE-1' });
    await openRowMenu(user, 'SITE-1');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));

    expect(archiveProjectMock).not.toHaveBeenCalled();
    expect(
      screen.getByText(/Bu proje arşivlenecek. Arşivlenen proje yeni işlemlerde kullanılamaz/),
    ).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Arşivle' }));

    await waitFor(() => {
      expect(archiveProjectMock.mock.calls[0]?.[0]).toBe(riverside.id);
    });
  });

  it('leaves the project alone when the archive action is cancelled', async () => {
    const user = userEvent.setup();

    listProjectsMock.mockResolvedValue(page([riverside]));

    renderWithProviders(<ProjectsListPage />);

    await screen.findByRole('link', { name: 'SITE-1' });
    await openRowMenu(user, 'SITE-1');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));
    await user.click(screen.getByRole('button', { name: 'İptal' }));

    expect(archiveProjectMock).not.toHaveBeenCalled();
  });

  it('reports a failed archive without hiding the row', async () => {
    const user = userEvent.setup();

    listProjectsMock.mockResolvedValue(page([riverside]));
    archiveProjectMock.mockRejectedValue(new ApiError(409, 'This project is already archived.'));

    renderWithProviders(<ProjectsListPage />);

    await screen.findByRole('link', { name: 'SITE-1' });
    await openRowMenu(user, 'SITE-1');
    await user.click(screen.getByRole('menuitem', { name: 'Arşivle' }));
    await user.click(screen.getByRole('button', { name: 'Arşivle' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('This project is already archived.');
    expect(screen.getByRole('link', { name: 'SITE-1' })).toBeInTheDocument();
  });

  it('offers restore instead of archive for an archived project', async () => {
    const user = userEvent.setup();

    listProjectsMock.mockResolvedValue(page([{ ...riverside, isArchived: true }]));
    restoreProjectMock.mockResolvedValue(riverside);

    renderWithProviders(<ProjectsListPage />);

    const row = (await screen.findByRole('link', { name: 'SITE-1' })).closest('tr')!;

    expect(within(row).getAllByText('Arşivlendi').length).toBeGreaterThan(0);
    await openRowMenu(user, 'SITE-1');
    expect(screen.queryByRole('menuitem', { name: 'Arşivle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Geri Yükle' })).toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'İncele' })).toBeInTheDocument();
  });

  it('exposes İncele and Düzenle in the row action menu', async () => {
    const user = userEvent.setup();

    listProjectsMock.mockResolvedValue(page([riverside]));

    renderWithProviders(<ProjectsListPage />);

    await screen.findByRole('link', { name: 'SITE-1' });
    await openRowMenu(user, 'SITE-1');

    expect(screen.getByRole('menuitem', { name: 'İncele' })).toHaveAttribute(
      'href',
      `/projects/${riverside.id}`,
    );
    expect(screen.getByRole('menuitem', { name: 'Düzenle' })).toHaveAttribute(
      'href',
      `/projects/${riverside.id}/edit`,
    );
  });
});
