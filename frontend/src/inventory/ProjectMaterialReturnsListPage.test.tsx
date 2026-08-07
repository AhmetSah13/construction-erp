import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import type { Project } from '../projects/projectsApi';
import { listProjects } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import ProjectMaterialReturnsListPage from './ProjectMaterialReturnsListPage';
import {
  listProjectMaterialReturns,
  postProjectMaterialReturn,
  type ProjectMaterialReturn,
} from './projectMaterialReturnsApi';
import type { Warehouse } from './warehousesApi';
import { listWarehouses } from './warehousesApi';

vi.mock('./projectMaterialReturnsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projectMaterialReturnsApi')>()),
  listProjectMaterialReturns: vi.fn(),
  postProjectMaterialReturn: vi.fn(),
}));

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  listProjects: vi.fn(),
}));

const listReturnsMock = vi.mocked(listProjectMaterialReturns);
const postMock = vi.mocked(postProjectMaterialReturn);
const listWarehousesMock = vi.mocked(listWarehouses);
const listProjectsMock = vi.mocked(listProjects);

const project: Project = {
  id: '0198f2d0-0000-7000-8000-000000002301',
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
  id: '0198f2d0-0000-7000-8000-000000002302',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

const draftReturn: ProjectMaterialReturn = {
  id: '0198f2d0-0000-7000-8000-000000002303',
  returnNumber: 'PMR-20260807-000000002303',
  projectMaterialIssueId: '0198f2d0-0000-7000-8000-000000002304',
  projectMaterialIssueNumber: 'PMI-20260807-000000002304',
  projectId: project.id,
  projectCode: project.code,
  projectName: project.name,
  warehouseId: warehouse.id,
  warehouseCode: warehouse.code,
  warehouseName: warehouse.name,
  returnDate: '2026-08-08',
  note: null,
  status: 'Draft',
  totalCost: 50,
  createdAtUtc: '2026-08-08T09:00:00Z',
  updatedAtUtc: '2026-08-08T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [],
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 };
}

describe('ProjectMaterialReturnsListPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listWarehousesMock.mockResolvedValue(page([warehouse]));
    listProjectsMock.mockResolvedValue(page([project]));
  });

  it('lists draft returns, links to the source issue and posts via the row action menu', async () => {
    const user = userEvent.setup();
    listReturnsMock.mockResolvedValue(page([draftReturn]));
    postMock.mockResolvedValue({ ...draftReturn, status: 'Posted' });

    renderWithProviders(<ProjectMaterialReturnsListPage />);

    expect(await screen.findByRole('link', { name: draftReturn.returnNumber })).toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: draftReturn.projectMaterialIssueNumber }),
    ).toHaveAttribute('href', `/inventory/project-material-issues/${draftReturn.projectMaterialIssueId}`);

    await user.click(screen.getByRole('button', { name: `${draftReturn.returnNumber} işlemleri` }));
    await user.click(screen.getByRole('menuitem', { name: 'Kesinleştir' }));
    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'İadeyi Kesinleştir' }),
    );

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(draftReturn.id);
    });
  });

  it('shows an empty state instead of an empty table', async () => {
    listReturnsMock.mockResolvedValue(page([]));

    renderWithProviders(<ProjectMaterialReturnsListPage />);

    expect(await screen.findByText('Proje malzeme iadesi bulunamadı')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });
});
