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

  describe('financial onboarding conflicts', () => {
    it('explains an existing active account opening', () => {
      expect(
        toFinanceErrorMessage(
          new ApiError(
            409,
            'This financial account already has an active posted opening balance in this currency. Reverse the existing opening before posting a new one.',
          ),
        ),
      ).toBe(
        'Bu finansal hesap için aktif bir açılış kaydı zaten bulunuyor. Önce mevcut kaydı ters çevirin, ardından yeni açılış kaydını oluşturun.',
      );
    });

    it('distinguishes payment-blocked from collection-blocked opening reversal', () => {
      expect(
        toFinanceErrorMessage(
          new ApiError(
            409,
            'This opening entry has active posted payments. Reverse those payments first; drafts do not block reversal.',
          ),
        ),
      ).toBe(
        'Bu açılış kaydı için kesinleşmiş ödeme bulunduğundan kayıt ters çevrilemez. Önce ilgili ödemeleri ters çevirin.',
      );

      expect(
        toFinanceErrorMessage(
          new ApiError(
            409,
            'This opening entry has active posted collections. Reverse those collections first; drafts do not block reversal.',
          ),
        ),
      ).toBe(
        'Bu açılış kaydı için kesinleşmiş tahsilat bulunduğundan kayıt ters çevrilemez. Önce ilgili tahsilatları ters çevirin.',
      );
    });

    it('explains that an account opening cannot be settled', () => {
      expect(
        toFinanceErrorMessage(
          new ApiError(
            400,
            'A financial account balance opening is not a settlement target. It has no payments or collections; read the account summary instead.',
          ),
        ),
      ).toContain('ödeme veya tahsilat ile kapatılamaz');
    });

    it('explains a wrong opening type for a payment or a collection', () => {
      expect(
        toFinanceErrorMessage(
          new ApiError(400, 'Only a supplier payable opening entry can be settled by a payment.'),
        ),
      ).toBe('Yalnızca Tedarikçi Açılış Borcu türündeki kayıtlar için ödeme kaydedilebilir.');

      expect(
        toFinanceErrorMessage(
          new ApiError(
            400,
            'Only a customer receivable opening entry can be settled by a collection.',
          ),
        ),
      ).toBe('Yalnızca Müşteri Açılış Alacağı türündeki kayıtlar için tahsilat kaydedilebilir.');
    });

    it('explains an unposted or reversed opening target', () => {
      expect(
        toFinanceErrorMessage(
          new ApiError(400, 'Only a posted, non-reversed opening entry can be paid.'),
        ),
      ).toBe('Yalnızca kesinleşmiş ve ters çevrilmemiş bir açılış kaydı için işlem yapılabilir.');
    });

    it('explains a party mismatch against the opening entry', () => {
      expect(
        toFinanceErrorMessage(
          new ApiError(400, 'The supplier must match the opening entry party.'),
        ),
      ).toBe('Seçilen tedarikçi açılış kaydının carisiyle eşleşmiyor.');

      expect(
        toFinanceErrorMessage(
          new ApiError(400, 'The customer must match the opening entry party.'),
        ),
      ).toBe('Seçilen müşteri açılış kaydının carisiyle eşleşmiyor.');
    });

    it('explains a currency mismatch', () => {
      expect(
        toFinanceErrorMessage(
          new ApiError(400, 'The payment currency must match the opening entry currency.'),
        ),
      ).toBe('Para birimi açılış kaydının para birimiyle eşleşmelidir.');
    });

    it('explains the exactly-one-target rule', () => {
      expect(
        toFinanceErrorMessage(
          new ApiError(
            400,
            'Supply exactly one target: either expenseId or supplierOpeningEntryId.',
          ),
        ),
      ).toBe('Tek bir hedef seçin: ya normal kayıt (gider / müşteri alacağı) ya da açılış kaydı.');
    });

    it('reports the remaining amount when an opening would be over-settled', () => {
      expect(
        toFinanceErrorMessage(
          new ApiError(
            409,
            'Payment would overpay the opening payable. Remaining amount is 60000 TRY.',
          ),
        ),
      ).toBe('Tutar açılış kaydının kalan tutarını aşamaz. Kalan tutar: 60000 TRY.');

      expect(
        toFinanceErrorMessage(
          new ApiError(
            409,
            'Collection would exceed the opening receivable. Remaining amount on this opening entry is 60000 TRY.',
          ),
        ),
      ).toContain('Tutar açılış kaydının kalan tutarını aşamaz');
    });

    it('explains a zero or non-positive opening amount', () => {
      expect(
        toFinanceErrorMessage(new ApiError(400, 'An account opening amount cannot be zero.')),
      ).toBe('Açılış tutarı sıfır olamaz.');

      expect(
        toFinanceErrorMessage(
          new ApiError(400, 'A supplier opening amount must be greater than zero.'),
        ),
      ).toBe('Tedarikçi ve müşteri açılış tutarları sıfırdan büyük olmalıdır.');
    });

    it('still refuses to edit a posted opening entry with the shared wording', () => {
      expect(
        toFinanceErrorMessage(new ApiError(409, 'Only a draft opening entry can be modified.')),
      ).toBe(
        'Kesinleşmiş veya ters çevrilmiş kayıtlar düzenlenemez. Yalnızca taslak kayıtlar düzenlenebilir.',
      );
    });

    it('keeps the already-posted and already-reversed wording', () => {
      expect(
        toFinanceErrorMessage(new ApiError(409, 'This opening entry has already been reversed.')),
      ).toBe('Bu kayıt zaten ters çevrilmiş.');
    });
  });
});
