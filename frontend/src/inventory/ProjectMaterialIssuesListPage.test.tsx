import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import type { Project } from '../projects/projectsApi';
import { listProjects } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import ProjectMaterialIssuesListPage from './ProjectMaterialIssuesListPage';
import {
  listProjectMaterialIssues,
  postProjectMaterialIssue,
  type ProjectMaterialIssue,
} from './projectMaterialIssuesApi';
import type { Warehouse } from './warehousesApi';
import { listWarehouses } from './warehousesApi';

vi.mock('./projectMaterialIssuesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projectMaterialIssuesApi')>()),
  listProjectMaterialIssues: vi.fn(),
  postProjectMaterialIssue: vi.fn(),
}));

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  listProjects: vi.fn(),
}));

const listIssuesMock = vi.mocked(listProjectMaterialIssues);
const postMock = vi.mocked(postProjectMaterialIssue);
const listWarehousesMock = vi.mocked(listWarehouses);
const listProjectsMock = vi.mocked(listProjects);

const project: Project = {
  id: '0198f2d0-0000-7000-8000-000000002101',
  code: 'SITE-01',
  name: 'Kuzey Şantiyesi',
  customerPartyId: null,
  customerDisplayName: null,
  location: null,
  startDate: null,
  expectedEndDate: null,
  status: 'Active',
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

const warehouse: Warehouse = {
  id: '0198f2d0-0000-7000-8000-000000002102',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

const draftIssue: ProjectMaterialIssue = {
  id: '0198f2d0-0000-7000-8000-000000002103',
  issueNumber: 'PMI-20260807-000000002103',
  projectId: project.id,
  projectCode: project.code,
  projectName: project.name,
  warehouseId: warehouse.id,
  warehouseCode: warehouse.code,
  warehouseName: warehouse.name,
  issueDate: '2026-08-07',
  note: null,
  status: 'Draft',
  totalCost: 0,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [],
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 };
}

describe('ProjectMaterialIssuesListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listWarehousesMock.mockResolvedValue(page([warehouse]));
    listProjectsMock.mockResolvedValue(page([project]));
  });

  it('lists draft issues, links to the project and posts via the row action menu', async () => {
    const user = userEvent.setup();
    listIssuesMock.mockResolvedValue(page([draftIssue]));
    postMock.mockResolvedValue({ ...draftIssue, status: 'Posted' });

    renderWithProviders(<ProjectMaterialIssuesListPage />);

    expect(await screen.findByRole('link', { name: draftIssue.issueNumber })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: `${project.code} · ${project.name}` })).toHaveAttribute(
      'href',
      `/projects/${project.id}`,
    );

    await user.click(screen.getByRole('button', { name: `${draftIssue.issueNumber} işlemleri` }));
    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Çıkışı Kesinleştir' }),
    );

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(draftIssue.id);
    });
  });

  it('shows an empty state instead of an empty table', async () => {
    listIssuesMock.mockResolvedValue(page([]));

    renderWithProviders(<ProjectMaterialIssuesListPage />);

    expect(await screen.findByText('Proje malzeme çıkışı bulunamadı')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });
});
