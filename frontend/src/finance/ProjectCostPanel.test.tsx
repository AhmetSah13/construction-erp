import { screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { renderWithProviders } from '../test/renderWithProviders';
import ProjectCostPanel from './ProjectCostPanel';
import { getProjectCostSummary, type ProjectCostSummary } from './financeSummariesApi';

vi.mock('./financeSummariesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financeSummariesApi')>()),
  getProjectCostSummary: vi.fn(),
}));

const getCostMock = vi.mocked(getProjectCostSummary);

const projectId = '0198f2d0-0000-7000-8000-000000000701';

const summary: ProjectCostSummary = {
  projectId,
  projectCode: 'SITE-1',
  projectName: 'Riverside',
  currency: 'TRY',
  fromDate: null,
  toDate: null,
  postedExpenseAmount: 100_000,
  reversedExpenseAmount: 0,
  netProjectCost: 100_000,
  supplierPaymentAmount: 40_000,
  postedExpenseCount: 1,
  monthlyBreakdown: [
    {
      year: 2026,
      month: 7,
      postedExpenseAmount: 100_000,
      reversedExpenseAmount: 0,
      netProjectCost: 100_000,
      supplierPaymentAmount: 40_000,
    },
  ],
};

describe('ProjectCostPanel', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows net project cost and clarifies that payments do not reduce it', async () => {
    getCostMock.mockResolvedValue(summary);

    renderWithProviders(<ProjectCostPanel projectId={projectId} />);

    expect(await screen.findByRole('heading', { name: 'Proje Maliyeti' })).toBeInTheDocument();
    expect(
      screen.getByText(
        'Tedarikçi ödemeleri proje maliyetini azaltmaz; yalnızca tedarikçi borcunu kapatır.',
      ),
    ).toBeInTheDocument();
    expect(await screen.findByText('Kesinleşmiş giderler')).toBeInTheDocument();
    expect(screen.getByText('Ters çevrilen giderler')).toBeInTheDocument();
    expect(screen.getByText('Net proje maliyeti')).toBeInTheDocument();
    expect(screen.getByText('Tedarikçi ödemeleri')).toBeInTheDocument();
    expect(await screen.findAllByText('₺100.000,00')).not.toHaveLength(0);
    expect(screen.getAllByText('₺40.000,00')).not.toHaveLength(0);
    expect(screen.getByText('2026-07')).toBeInTheDocument();
  });
});
