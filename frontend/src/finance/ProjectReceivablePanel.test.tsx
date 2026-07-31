import { screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import { getProjectRevenueSummary, type ProjectRevenueSummary } from './financeSummariesApi';
import ProjectReceivablePanel from './ProjectReceivablePanel';

vi.mock('./financeSummariesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./financeSummariesApi')>()),
  getProjectRevenueSummary: vi.fn(),
}));

const projectId = '0198f2d0-0000-7000-8000-000000000801';

const summary: ProjectRevenueSummary = {
  projectId,
  projectCode: 'SITE-1',
  projectName: 'Kadıköy Rezidans',
  currency: 'TRY',
  postedReceivableAmount: 100_000,
  reversedReceivableAmount: 0,
  netReceivableAmount: 100_000,
  collectedAmount: 40_000,
  outstandingAmount: 60_000,
  receivableCount: 1,
};

describe('ProjectReceivablePanel', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('shows the operational receivable figures under a non-accounting heading', async () => {
    vi.mocked(getProjectRevenueSummary).mockResolvedValue(summary);

    renderWithProviders(<ProjectReceivablePanel projectId={projectId} />);

    expect(
      await screen.findByRole('heading', { name: 'Müşteri Alacak Özeti' }),
    ).toBeInTheDocument();
    await screen.findByText('Kesinleşmiş Alacaklar');

    for (const label of [
      'Kesinleşmiş Alacaklar',
      'Ters Çevrilen Alacaklar',
      'Net Müşteri Alacağı',
      'Tahsil Edilen',
      'Kalan Alacak',
      'Alacak Kaydı Sayısı',
    ]) {
      expect(screen.getByText(label)).toBeInTheDocument();
    }

    expect(screen.getByText('₺40.000,00')).toBeInTheDocument();
    expect(screen.getByText('₺60.000,00')).toBeInTheDocument();
    expect(screen.getAllByText('₺100.000,00')).toHaveLength(2);
    expect(screen.getByText('1')).toBeInTheDocument();

    // The section must not read as profit, accounting revenue or invoiced income.
    expect(
      screen.queryByText(/Kâr|Muhasebe Geliri|Faturalandırılmış Gelir/i),
    ).not.toBeInTheDocument();
  });

  it('explains that collections reduce the outstanding amount, not the net receivable', async () => {
    vi.mocked(getProjectRevenueSummary).mockResolvedValue(summary);

    renderWithProviders(<ProjectReceivablePanel projectId={projectId} />);

    expect(
      await screen.findByText(
        'Tahsilatlar net alacak kaydını değiştirmez; müşteriden kalan tahsil edilecek tutarı azaltır.',
      ),
    ).toBeInTheDocument();
  });

  it('shows loading and error states', async () => {
    vi.mocked(getProjectRevenueSummary).mockReturnValue(new Promise(() => undefined));

    const view = renderWithProviders(<ProjectReceivablePanel projectId={projectId} />);
    expect(screen.getByText('Müşteri alacak özeti yükleniyor…')).toBeInTheDocument();
    view.unmount();

    vi.mocked(getProjectRevenueSummary).mockRejectedValue(new ApiError(500, 'Summary failed.'));

    renderWithProviders(<ProjectReceivablePanel projectId={projectId} />);
    expect(await screen.findByText('Summary failed.')).toBeInTheDocument();
  });
});
