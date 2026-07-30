import { describe, expect, it } from 'vitest';

import { ApiError } from '../api/http';
import { toExpenseActionMessage } from './expenseActionMessage';

describe('toExpenseActionMessage', () => {
  it('maps the active-payment reverse conflict to Turkish business wording', () => {
    expect(
      toExpenseActionMessage(
        new ApiError(
          409,
          'This expense has posted supplier payments. Reverse those payments before reversing the expense.',
        ),
      ),
    ).toBe(
      'Bu gider için kesinleşmiş ödeme bulunduğundan gider ters çevrilemez. Önce ilgili ödemeleri ters çevirin.',
    );
  });

  it('maps already-reversed conflicts through the shared Turkish mapper', () => {
    expect(toExpenseActionMessage(new ApiError(409, 'Expense is already reversed.'))).toBe(
      'Bu kayıt zaten ters çevrilmiş.',
    );
  });
});
