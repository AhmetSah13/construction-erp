import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { getProjectCostSummary } from '../finance/financeSummariesApi';
import { renderWithProviders } from '../test/renderWithProviders';
import ProjectDetailPage from './ProjectDetailPage';
import { archiveProject, getProject, restoreProject, type Project } from './projectsApi';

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
const archiveProjectMock = vi.mocked(archiveProject);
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

  it('shows project details, cost summary and edit action', async () => {
    getProjectMock.mockResolvedValue(riverside);

    renderWithProviders(<ProjectDetailPage />, {
      route: `/projects/${riverside.id}`,
      path: '/projects/:id',
    });

    expect(
      await screen.findByRole('heading', { name: 'SITE-1 · Riverside Tower' }),
    ).toBeInTheDocument();
    expect(screen.getByText('Proje Detayı')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Arşivle' })).toBeInTheDocument();
    expect(await screen.findByText('Kesinleşmiş giderler')).toBeInTheDocument();
    expect(
      screen.getByText(
        'Tedarikçi ödemeleri proje maliyetini azaltmaz; yalnızca tedarikçi borcunu kapatır.',
      ),
    ).toBeInTheDocument();
  });

  it('archives only after the confirmation dialog is accepted', async () => {
    const user = userEvent.setup();

    getProjectMock.mockResolvedValue(riverside);
    archiveProjectMock.mockResolvedValue({ ...riverside, isArchived: true });

    renderWithProviders(<ProjectDetailPage />, {
      route: `/projects/${riverside.id}`,
      path: '/projects/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Arşivle' }));
    expect(archiveProjectMock).not.toHaveBeenCalled();
    expect(
      screen.getByText(/Bu proje arşivlenecek. Arşivlenen proje yeni işlemlerde kullanılamaz/),
    ).toBeInTheDocument();

    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Arşivle' }),
    );

    await waitFor(() => {
      expect(archiveProjectMock).toHaveBeenCalledWith(riverside.id);
    });
  });

  it('offers Restore on an archived project and refreshes after confirmation', async () => {
    const user = userEvent.setup();
    const archived = { ...riverside, isArchived: true };
    const restored = { ...riverside, isArchived: false };

    getProjectMock.mockResolvedValueOnce(archived).mockResolvedValue(restored);
    restoreProjectMock.mockResolvedValue(restored);

    renderWithProviders(<ProjectDetailPage />, {
      route: `/projects/${riverside.id}`,
      path: '/projects/:id',
    });

    expect(await screen.findAllByText('Arşivlendi')).not.toHaveLength(0);
    expect(screen.queryByRole('link', { name: 'Düzenle' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Geri Yükle' }));
    expect(screen.getByText('Bu proje yeniden aktif kullanıma açılacak.')).toBeInTheDocument();
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Geri Yükle' }),
    );

    await waitFor(() => {
      expect(restoreProjectMock).toHaveBeenCalledWith(riverside.id);
    });

    await waitFor(() => {
      expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();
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

    await screen.findAllByText('Arşivlendi');
    await user.click(screen.getByRole('button', { name: 'Geri Yükle' }));
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Geri Yükle' }),
    );

    expect(await screen.findByText('This project is not archived.')).toBeInTheDocument();
    expect(screen.getAllByText('Arşivlendi').length).toBeGreaterThan(0);
  });

  it('does not offer Restore on an active project', async () => {
    getProjectMock.mockResolvedValue(riverside);

    renderWithProviders(<ProjectDetailPage />, {
      route: `/projects/${riverside.id}`,
      path: '/projects/:id',
    });

    await screen.findByRole('link', { name: 'Düzenle' });
    expect(screen.queryByRole('button', { name: 'Geri Yükle' })).not.toBeInTheDocument();
  });
});
