import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import ProjectMaterialReturnDetailPage from './ProjectMaterialReturnDetailPage';
import {
  getProjectMaterialReturn,
  postProjectMaterialReturn,
  reverseProjectMaterialReturn,
  type ProjectMaterialReturn,
} from './projectMaterialReturnsApi';

vi.mock('./projectMaterialReturnsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projectMaterialReturnsApi')>()),
  getProjectMaterialReturn: vi.fn(),
  postProjectMaterialReturn: vi.fn(),
  reverseProjectMaterialReturn: vi.fn(),
}));

const getReturnMock = vi.mocked(getProjectMaterialReturn);
const postMock = vi.mocked(postProjectMaterialReturn);
const reverseMock = vi.mocked(reverseProjectMaterialReturn);

const returnId = '0198f2d0-0000-7000-8000-000000002501';
const issueId = '0198f2d0-0000-7000-8000-000000002502';

const draftReturn: ProjectMaterialReturn = {
  id: returnId,
  returnNumber: 'PMR-20260808-000000002501',
  projectMaterialIssueId: issueId,
  projectMaterialIssueNumber: 'PMI-20260807-000000002502',
  projectId: '0198f2d0-0000-7000-8000-000000002503',
  projectCode: 'SITE-01',
  projectName: 'Kuzey Şantiyesi',
  warehouseId: '0198f2d0-0000-7000-8000-000000002504',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  returnDate: '2026-08-08',
  note: null,
  status: 'Draft',
  totalCost: 80,
  createdAtUtc: '2026-08-08T09:00:00Z',
  updatedAtUtc: '2026-08-08T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [
    {
      id: '0198f2d0-0000-7000-8000-000000002505',
      projectMaterialIssueLineId: '0198f2d0-0000-7000-8000-000000002506',
      productId: '0198f2d0-0000-7000-8000-000000002507',
      productCode: 'CEM-42',
      productName: 'Portland Cement',
      unitOfMeasureId: '0198f2d0-0000-7000-8000-000000002508',
      unitOfMeasureCode: 'KG',
      quantityScale: 0,
      issuedQuantity: 10,
      alreadyReturnedQuantity: 0,
      remainingReturnableQuantity: 10,
      quantity: 4,
      unitCost: 20,
      lineTotal: 80,
    },
  ],
};

const postedReturn: ProjectMaterialReturn = {
  ...draftReturn,
  status: 'Posted',
  totalCost: 80,
  postedAtUtc: '2026-08-08T10:00:00Z',
};

describe('ProjectMaterialReturnDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows Edit and Post for a draft return, not Reverse', async () => {
    getReturnMock.mockResolvedValue(draftReturn);

    renderWithProviders(<ProjectMaterialReturnDetailPage />, {
      route: `/inventory/project-material-returns/${returnId}`,
      path: '/inventory/project-material-returns/:id',
    });

    expect(await screen.findByText('Proje Malzeme İadesi Detayı')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kesinleştir' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ters Çevir' })).not.toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: draftReturn.projectMaterialIssueNumber }),
    ).toHaveAttribute('href', `/inventory/project-material-issues/${issueId}`);
    // Server-supplied indicative total — do not recompute in the test beyond matching display.
    expect(screen.getAllByText('Gösterge Tutar').length).toBeGreaterThan(0);
    expect(screen.getAllByText('₺80,00').length).toBeGreaterThan(0);
  });

  it('posts a draft return after confirmation', async () => {
    const user = userEvent.setup();
    getReturnMock.mockResolvedValue(draftReturn);
    postMock.mockResolvedValue(postedReturn);

    renderWithProviders(<ProjectMaterialReturnDetailPage />, {
      route: `/inventory/project-material-returns/${returnId}`,
      path: '/inventory/project-material-returns/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    expect(postMock).not.toHaveBeenCalled();

    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'İadeyi Kesinleştir' }),
    );

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(returnId);
    });
  });

  it('shows Reverse (not Edit) for a posted return and the server credited total', async () => {
    getReturnMock.mockResolvedValue(postedReturn);

    renderWithProviders(<ProjectMaterialReturnDetailPage />, {
      route: `/inventory/project-material-returns/${returnId}`,
      path: '/inventory/project-material-returns/:id',
    });

    expect(await screen.findByRole('button', { name: 'Ters Çevir' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.getByText('Toplam Kredi')).toBeInTheDocument();
    expect(screen.getByText('Kredi Tutarı')).toBeInTheDocument();
  });

  it('surfaces a reverse conflict in the confirm dialog', async () => {
    const user = userEvent.setup();
    getReturnMock.mockResolvedValue(postedReturn);
    reverseMock.mockRejectedValue(new ApiError(409, 'İade ters çevrilemez.'));

    renderWithProviders(<ProjectMaterialReturnDetailPage />, {
      route: `/inventory/project-material-returns/${returnId}`,
      path: '/inventory/project-material-returns/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    const dialog = screen.getByRole('alertdialog');
    await user.click(within(dialog).getByRole('button', { name: 'Ters Çevir' }));

    expect(await within(dialog).findByText('İade ters çevrilemez.')).toBeInTheDocument();
  });
});
