import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { renderWithProviders } from '../test/renderWithProviders';
import type { ProjectMaterialIssue } from './projectMaterialIssuesApi';
import {
  getProjectMaterialIssue,
  listProjectMaterialIssues,
} from './projectMaterialIssuesApi';
import ProjectMaterialReturnFormPage from './ProjectMaterialReturnFormPage';
import { createProjectMaterialReturn } from './projectMaterialReturnsApi';

vi.mock('./projectMaterialIssuesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projectMaterialIssuesApi')>()),
  listProjectMaterialIssues: vi.fn(),
  getProjectMaterialIssue: vi.fn(),
}));

vi.mock('./projectMaterialReturnsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projectMaterialReturnsApi')>()),
  createProjectMaterialReturn: vi.fn(),
}));

const listIssuesMock = vi.mocked(listProjectMaterialIssues);
const getIssueMock = vi.mocked(getProjectMaterialIssue);
const createReturnMock = vi.mocked(createProjectMaterialReturn);

const issueId = '0198f2d0-0000-7000-8000-000000002601';
const issueLineId = '0198f2d0-0000-7000-8000-000000002602';

const postedIssue: ProjectMaterialIssue = {
  id: issueId,
  issueNumber: 'PMI-20260807-000000002601',
  projectId: '0198f2d0-0000-7000-8000-000000002603',
  projectCode: 'SITE-01',
  projectName: 'Kuzey Şantiyesi',
  warehouseId: '0198f2d0-0000-7000-8000-000000002604',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  issueDate: '2026-08-07',
  note: null,
  status: 'Posted',
  totalCost: 200,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T10:00:00Z',
  postedAtUtc: '2026-08-07T10:00:00Z',
  reversedAtUtc: null,
  lines: [
    {
      id: issueLineId,
      productId: '0198f2d0-0000-7000-8000-000000002605',
      productCode: 'CEM-42',
      productName: 'Portland Cement',
      unitOfMeasureId: '0198f2d0-0000-7000-8000-000000002606',
      unitOfMeasureCode: 'KG',
      quantityScale: 0,
      quantity: 10,
      unitCost: 20,
      lineCost: 200,
      alreadyReturnedQuantity: 0,
      remainingReturnableQuantity: 10,
    },
  ],
};

function page<T>(items: T[]) {
  return { items, page: 1, pageSize: 200, totalCount: items.length, totalPages: 1 };
}

describe('ProjectMaterialReturnFormPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    listIssuesMock.mockResolvedValue(page([postedIssue]));
    getIssueMock.mockResolvedValue(postedIssue);
  });

  it('submits only issue-line id and quantity — never a recomputed cost', async () => {
    const user = userEvent.setup();
    createReturnMock.mockResolvedValue({
      id: '0198f2d0-0000-7000-8000-000000002607',
      returnNumber: 'PMR-20260808-000000002607',
      projectMaterialIssueId: issueId,
      projectMaterialIssueNumber: postedIssue.issueNumber,
      projectId: postedIssue.projectId,
      projectCode: postedIssue.projectCode,
      projectName: postedIssue.projectName,
      warehouseId: postedIssue.warehouseId,
      warehouseCode: postedIssue.warehouseCode,
      warehouseName: postedIssue.warehouseName,
      returnDate: '2026-08-08',
      note: null,
      status: 'Draft',
      totalCost: 80,
      createdAtUtc: '2026-08-08T09:00:00Z',
      updatedAtUtc: '2026-08-08T09:00:00Z',
      postedAtUtc: null,
      reversedAtUtc: null,
      lines: [],
    });

    renderWithProviders(<ProjectMaterialReturnFormPage />, {
      route: '/inventory/project-material-returns/new',
      path: '/inventory/project-material-returns/new',
    });

    expect(
      await screen.findByRole('option', {
        name: 'PMI-20260807-000000002601 · SITE-01 - Kuzey Şantiyesi',
      }),
    ).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Malzeme Çıkışı *'), issueId);
    expect(await screen.findByRole('option', { name: /CEM-42/ })).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Çıkış Satırı *'), issueLineId);
    await user.clear(screen.getByLabelText('Miktar *'));
    await user.type(screen.getByLabelText('Miktar *'), '4');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => {
      expect(createReturnMock).toHaveBeenCalledWith({
        projectMaterialIssueId: issueId,
        returnDate: expect.any(String),
        note: null,
        lines: [{ projectMaterialIssueLineId: issueLineId, quantity: 4 }],
      });
    });
  });

  it('prefills the source issue from the query string', async () => {
    renderWithProviders(<ProjectMaterialReturnFormPage />, {
      route: `/inventory/project-material-returns/new?projectMaterialIssueId=${issueId}`,
      path: '/inventory/project-material-returns/new',
    });

    expect(
      await screen.findByRole('option', {
        name: 'PMI-20260807-000000002601 · SITE-01 - Kuzey Şantiyesi',
      }),
    ).toBeInTheDocument();
    expect(screen.getByLabelText('Malzeme Çıkışı *')).toHaveValue(issueId);
    expect(await screen.findByLabelText('Çıkış Satırı *')).toBeInTheDocument();
  });
});
