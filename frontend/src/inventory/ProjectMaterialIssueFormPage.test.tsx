import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import type { Project } from '../projects/projectsApi';
import { listProjects } from '../projects/projectsApi';
import { renderWithProviders } from '../test/renderWithProviders';
import ProjectMaterialIssueFormPage from './ProjectMaterialIssueFormPage';
import { createProjectMaterialIssue } from './projectMaterialIssuesApi';
import type { Product } from './productsApi';
import { listProducts } from './productsApi';
import type { Warehouse } from './warehousesApi';
import { listWarehouses } from './warehousesApi';

vi.mock('./productsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./productsApi')>()),
  listProducts: vi.fn(),
}));

vi.mock('./warehousesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./warehousesApi')>()),
  listWarehouses: vi.fn(),
}));

vi.mock('../projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../projects/projectsApi')>()),
  listProjects: vi.fn(),
}));

vi.mock('./projectMaterialIssuesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projectMaterialIssuesApi')>()),
  createProjectMaterialIssue: vi.fn(),
}));

const listProductsMock = vi.mocked(listProducts);
const listWarehousesMock = vi.mocked(listWarehouses);
const listProjectsMock = vi.mocked(listProjects);
const createIssueMock = vi.mocked(createProjectMaterialIssue);

const project: Project = {
  id: '0198f2d0-0000-7000-8000-000000002201',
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
  id: '0198f2d0-0000-7000-8000-000000002202',
  code: 'ANA-DEPO',
  name: 'Ana Depo',
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

const product: Product = {
  id: '0198f2d0-0000-7000-8000-000000002203',
  code: 'CEM-42',
  name: 'Portland Cement',
  baseUnitOfMeasureId: '0198f2d0-0000-7000-8000-000000002204',
  baseUnitOfMeasureCode: 'KG',
  barcode: null,
  isArchived: false,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 500, totalCount: items.length, totalPages: 1 };
}

describe('ProjectMaterialIssueFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listProjectsMock.mockResolvedValue(page([project]));
    listWarehousesMock.mockResolvedValue(page([warehouse]));
    listProductsMock.mockResolvedValue(page([product]));
  });

  it('submits a project, warehouse and product/quantity line — never a cost', async () => {
    const user = userEvent.setup();
    createIssueMock.mockResolvedValue({
      id: '0198f2d0-0000-7000-8000-000000002205',
      issueNumber: 'PMI-20260807-000000002205',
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
    });

    renderWithProviders(<ProjectMaterialIssueFormPage />);

    expect(await screen.findByRole('option', { name: 'SITE-01 - Kuzey Şantiyesi' })).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Proje *'), project.id);
    await user.selectOptions(screen.getByLabelText('Depo *'), warehouse.id);
    await user.selectOptions(screen.getByLabelText('Ürün *'), product.id);
    await user.clear(screen.getByLabelText('Miktar *'));
    await user.type(screen.getByLabelText('Miktar *'), '5');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createIssueMock).toHaveBeenCalledWith({
        projectId: project.id,
        warehouseId: warehouse.id,
        issueDate: expect.any(String),
        note: null,
        lines: [{ productId: product.id, quantity: 5 }],
      });
    });
  });
});
