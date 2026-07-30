import { describe, expect, it } from 'vitest';

import { ApiError } from '../api/http';
import { toFinanceErrorMessage } from './financeErrorMessage';

describe('toFinanceErrorMessage', () => {
  it.each([
    [
      'The selected financial account is archived and cannot be used for a payment.',
      'Arşivlenmiş finansal hesap ödemede kullanılamaz. Aktif bir hesap seçin.',
    ],
    [
      'The supplier must match the expense supplier.',
      'Seçilen tedarikçi giderin tedarikçisiyle eşleşmiyor.',
    ],
    [
      'Only a draft payment can be modified.',
      'Kesinleşmiş veya ters çevrilmiş kayıtlar düzenlenemez. Yalnızca taslak kayıtlar düzenlenebilir.',
    ],
    ['This payment has already been reversed.', 'Bu kayıt zaten ters çevrilmiş.'],
  ])('maps known Finance ProblemDetails', (detail, expected) => {
    expect(toFinanceErrorMessage(new ApiError(409, detail))).toBe(expected);
  });

  it('preserves unknown backend detail and useful validation field errors', () => {
    expect(toFinanceErrorMessage(new ApiError(409, 'Specific safe backend detail.'))).toBe(
      'Specific safe backend detail.',
    );
    expect(
      toFinanceErrorMessage(
        new ApiError(400, 'Validation failed.', {
          amount: ['Tutar alanı geçersiz.'],
          currency: ['Currency is required.'],
        }),
      ),
    ).toBe('Tutar alanı geçersiz. Currency is required.');
  });
});
