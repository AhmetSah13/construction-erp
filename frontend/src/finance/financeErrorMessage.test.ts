import { describe, expect, it } from 'vitest';

import { ApiError } from '../api/http';
import { toFinanceErrorMessage } from './financeErrorMessage';

describe('toFinanceErrorMessage', () => {
  it.each([
    [
      'The selected financial account is archived and cannot be used for a payment.',
      'Arşivlenmiş finansal hesap bu işlemde kullanılamaz. Aktif bir hesap seçin.',
    ],
    [
      'The selected financial account is archived or unavailable.',
      'Arşivlenmiş finansal hesap bu işlemde kullanılamaz. Aktif bir hesap seçin.',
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
    [
      'This receivable has active posted collections. Reverse those collections first; drafts do not block reversal.',
      'Bu alacak için kesinleşmiş tahsilat bulunduğundan kayıt ters çevrilemez. Önce ilgili tahsilatları ters çevirin.',
    ],
    [
      'The customer must match the receivable customer.',
      'Seçilen müşteri alacağın müşterisiyle eşleşmiyor.',
    ],
    [
      'The selected party must have the Customer role.',
      'Seçilen cari Müşteri rolüne sahip değil. Yalnızca Müşteri rolündeki cariler için alacak kaydedilebilir.',
    ],
    [
      'Only a posted, non-reversed receivable can be collected.',
      'Yalnızca kesinleşmiş ve ters çevrilmemiş bir müşteri alacağı için tahsilat kaydedilebilir.',
    ],
    [
      'Due date cannot be earlier than receivable date.',
      'Vade tarihi, alacak tarihinden önce olamaz.',
    ],
    [
      'Only a draft receivable can be modified.',
      'Kesinleşmiş veya ters çevrilmiş kayıtlar düzenlenemez. Yalnızca taslak kayıtlar düzenlenebilir.',
    ],
    ['This receivable has already been reversed.', 'Bu kayıt zaten ters çevrilmiş.'],
    ['Only a draft collection can be posted.', 'Yalnızca taslak kayıtlar kesinleştirilebilir.'],
  ])('maps known Finance ProblemDetails', (detail, expected) => {
    expect(toFinanceErrorMessage(new ApiError(409, detail))).toBe(expected);
  });

  it('reports the authoritative remaining amount for an overcollection conflict', () => {
    expect(
      toFinanceErrorMessage(
        new ApiError(409, 'Collection would exceed the receivable. Remaining amount is 60000 TRY.'),
      ),
    ).toBe('Tahsilat tutarı alacağın kalan tutarını aşamaz. Kalan alacak: 60000 TRY.');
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
