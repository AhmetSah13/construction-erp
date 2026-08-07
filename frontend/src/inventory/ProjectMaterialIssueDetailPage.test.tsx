import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import ProjectMaterialIssueDetailPage from './ProjectMaterialIssueDetailPage';
import {
  getProjectMaterialIssue,
  postProjectMaterialIssue,
  reverseProjectMaterialIssue,
  type ProjectMaterialIssue,
} from './projectMaterialIssuesApi';

vi.mock('./projectMaterialIssuesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projectMaterialIssuesApi')>()),
  getProjectMaterialIssue: vi.fn(),
  postProjectMaterialIssue: vi.fn(),
  reverseProjectMaterialIssue: vi.fn(),
}));

const getIssueMock = vi.mocked(getProjectMaterialIssue);
const postMock = vi.mocked(postProjectMaterialIssue);
const reverseMock = vi.mocked(reverseProjectMaterialIssue);

const issueId = '0198f2d0-0000-7000-8000-000000002401';

const draftIssue: ProjectMaterialIssue = {
  id: issueId,
  issueNumber: 'PMI-20260807-000000002401',
  projectId: '0198f2d0-0000-7000-8000-000000002402',
  projectCode: 'SITE-01',
  projectName: 'Kuzey Şantiyesi',
  warehouseId: '0198f2d0-0000-7000-8000-000000002403',
  warehouseCode: 'ANA-DEPO',
  warehouseName: 'Ana Depo',
  issueDate: '2026-08-07',
  note: null,
  status: 'Draft',
  totalCost: 0,
  createdAtUtc: '2026-08-07T09:00:00Z',
  updatedAtUtc: '2026-08-07T09:00:00Z',
  postedAtUtc: null,
  reversedAtUtc: null,
  lines: [
    {
      id: '0198f2d0-0000-7000-8000-000000002404',
      productId: '0198f2d0-0000-7000-8000-000000002405',
      productCode: 'CEM-42',
      productName: 'Portland Cement',
      unitOfMeasureId: '0198f2d0-0000-7000-8000-000000002406',
      unitOfMeasureCode: 'KG',
      quantityScale: 0,
      quantity: 10,
      unitCost: null,
      lineCost: null,
      alreadyReturnedQuantity: 0,
      remainingReturnableQuantity: 0,
    },
  ],
};

const postedIssue: ProjectMaterialIssue = {
  ...draftIssue,
  status: 'Posted',
  totalCost: 200,
  postedAtUtc: '2026-08-07T10:00:00Z',
  lines: [
    {
      ...draftIssue.lines[0]!,
      unitCost: 20,
      lineCost: 200,
      remainingReturnableQuantity: 10,
    },
  ],
};

describe('ProjectMaterialIssueDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows Edit and Post for a draft issue, not Reverse, and hides frozen cost', async () => {
    getIssueMock.mockResolvedValue(draftIssue);

    renderWithProviders(<ProjectMaterialIssueDetailPage />, {
      route: `/inventory/project-material-issues/${issueId}`,
      path: '/inventory/project-material-issues/:id',
    });

    expect(await screen.findByText('Proje Malzeme Çıkışı Detayı')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Düzenle' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kesinleştir' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ters Çevir' })).not.toBeInTheDocument();
    expect(screen.getByText('Maliyet (henüz belirlenmedi)')).toBeInTheDocument();
    expect(screen.getAllByText('—').length).toBeGreaterThan(0);
  });

  it('posts a draft issue after confirmation', async () => {
    const user = userEvent.setup();
    getIssueMock.mockResolvedValue(draftIssue);
    postMock.mockResolvedValue(postedIssue);

    renderWithProviders(<ProjectMaterialIssueDetailPage />, {
      route: `/inventory/project-material-issues/${issueId}`,
      path: '/inventory/project-material-issues/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    expect(postMock).not.toHaveBeenCalled();

    await user.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Çıkışı Kesinleştir' }),
    );

    await waitFor(() => {
      expect(postMock).toHaveBeenCalledWith(issueId);
    });
  });

  it('shows server-frozen cost, return link and Reverse for a posted issue', async () => {
    getIssueMock.mockResolvedValue(postedIssue);

    renderWithProviders(<ProjectMaterialIssueDetailPage />, {
      route: `/inventory/project-material-issues/${issueId}`,
      path: '/inventory/project-material-issues/:id',
    });

    expect(await screen.findByRole('button', { name: 'Ters Çevir' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: 'Malzeme İade Et' }),
    ).toHaveAttribute(
      'href',
      `/inventory/project-material-returns/new?projectMaterialIssueId=${issueId}`,
    );
    expect(screen.getByText('Toplam Maliyet')).toBeInTheDocument();
    expect(screen.getByRole('cell', { name: '₺200,00' })).toBeInTheDocument();
    expect(screen.getAllByText('10 KG').length).toBeGreaterThan(0);
  });

  it('reverses a posted issue and surfaces a server conflict in the dialog', async () => {
    const user = userEvent.setup();
    getIssueMock.mockResolvedValue(postedIssue);
    reverseMock.mockRejectedValue(
      new ApiError(409, 'Bu çıkış için açık bir malzeme iadesi var.'),
    );

    renderWithProviders(<ProjectMaterialIssueDetailPage />, {
      route: `/inventory/project-material-issues/${issueId}`,
      path: '/inventory/project-material-issues/:id',
    });

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    const dialog = screen.getByRole('alertdialog');
    await user.click(within(dialog).getByRole('button', { name: 'Ters Çevir' }));

    expect(
      await within(dialog).findByText('Bu çıkış için açık bir malzeme iadesi var.'),
    ).toBeInTheDocument();
  });
});
