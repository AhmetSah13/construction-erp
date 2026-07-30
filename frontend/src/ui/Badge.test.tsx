import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { StatusBadge } from './Badge';
import { EXPENSE_STATUS_LABELS } from '../finance/expensesApi';
import { PAYMENT_STATUS_LABELS } from '../finance/supplierPaymentsApi';
import { PROJECT_STATUS_LABELS } from '../projects/projectsApi';

describe('StatusBadge', () => {
  it.each([
    ['Draft', 'Taslak'],
    ['Active', 'Aktif'],
    ['OnHold', 'Beklemede'],
    ['Completed', 'Tamamlandı'],
    ['Cancelled', 'İptal Edildi'],
    ['Archived', 'Arşivlendi'],
  ] as const)('labels the project status %s as %s', (status, label) => {
    render(<StatusBadge status={status} />);

    expect(screen.getByText(label)).toBeInTheDocument();
  });

  it.each([
    ['Draft', 'Taslak'],
    ['Posted', 'Kesinleşti'],
    ['Reversed', 'Ters Çevrildi'],
  ] as const)('labels the financial record status %s as %s', (status, label) => {
    render(<StatusBadge status={status} />);

    expect(screen.getByText(label)).toBeInTheDocument();
  });

  it('never relies on colour alone: the state is always spelled out', () => {
    render(<StatusBadge status="Reversed" />);

    // A reader who cannot distinguish the tone still reads the word.
    expect(screen.getByText('Ters Çevrildi')).toBeVisible();
  });
});

describe('status labels shared with the business pages', () => {
  it('uses the same Turkish wording in the project list as in the badge', () => {
    expect(PROJECT_STATUS_LABELS).toMatchObject({
      Draft: 'Taslak',
      Active: 'Aktif',
      OnHold: 'Beklemede',
      Completed: 'Tamamlandı',
      Cancelled: 'İptal Edildi',
    });
  });

  it('gives expenses and supplier payments one identical lifecycle vocabulary', () => {
    const lifecycle = { Draft: 'Taslak', Posted: 'Kesinleşti', Reversed: 'Ters Çevrildi' };

    expect(EXPENSE_STATUS_LABELS).toMatchObject(lifecycle);
    expect(PAYMENT_STATUS_LABELS).toMatchObject(lifecycle);
  });
});
