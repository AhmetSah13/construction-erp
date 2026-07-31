import { ApiError } from '../api/http';

/**
 * Turkish presentation for the Finance module's RFC 9457 problem details.
 *
 * One table for the whole module: expenses, supplier payments, customer
 * receivables and customer collections all funnel through here, so the same
 * backend conflict cannot read one way on one screen and another way elsewhere.
 * Anything unrecognised is passed through as the backend wrote it — a specific
 * server sentence is more useful than a generic local guess.
 */
const KNOWN_MESSAGES: readonly {
  readonly pattern: RegExp;
  readonly message: (detail: string) => string;
}[] = [
  /* ---------------------------------------------------------------------
     Financial onboarding (ADR-010). Listed before the general settlement
     rules because "active posted payments" reads differently when the thing
     being reversed is an opening entry rather than an expense.
     --------------------------------------------------------------------- */
  {
    pattern: /already has an active posted opening balance|active posted opening/i,
    message: () =>
      'Bu finansal hesap için aktif bir açılış kaydı zaten bulunuyor. Önce mevcut kaydı ters ' +
      'çevirin, ardından yeni açılış kaydını oluşturun.',
  },
  {
    pattern: /opening entry has active posted payments/i,
    message: () =>
      'Bu açılış kaydı için kesinleşmiş ödeme bulunduğundan kayıt ters çevrilemez. Önce ilgili ' +
      'ödemeleri ters çevirin.',
  },
  {
    pattern: /opening entry has active posted collections/i,
    message: () =>
      'Bu açılış kaydı için kesinleşmiş tahsilat bulunduğundan kayıt ters çevrilemez. Önce ' +
      'ilgili tahsilatları ters çevirin.',
  },
  {
    pattern: /account balance opening is not a settlement target|not a settlement target/i,
    message: () =>
      'Kasa / Banka açılış tutarları ödeme veya tahsilat ile kapatılamaz. Bu tutar hesabın ' +
      'Sistem Bakiyesine doğrudan yansır.',
  },
  {
    pattern: /only a supplier payable opening entry can be settled/i,
    message: () => 'Yalnızca Tedarikçi Açılış Borcu türündeki kayıtlar için ödeme kaydedilebilir.',
  },
  {
    pattern: /only a customer receivable opening entry can be settled/i,
    message: () =>
      'Yalnızca Müşteri Açılış Alacağı türündeki kayıtlar için tahsilat kaydedilebilir.',
  },
  {
    pattern:
      /posted, non-reversed opening entry|active posted supplier opening|active posted customer opening|active posted opening entry can be/i,
    message: () =>
      'Yalnızca kesinleşmiş ve ters çevrilmemiş bir açılış kaydı için işlem yapılabilir.',
  },
  {
    pattern: /supply exactly one target/i,
    message: () =>
      'Tek bir hedef seçin: ya normal kayıt (gider / müşteri alacağı) ya da açılış kaydı.',
  },
  {
    pattern: /overpay the opening payable|exceed the opening receivable/i,
    message: (detail) => {
      const amount = remainingAmount(detail);

      return amount === null
        ? 'Tutar açılış kaydının kalan tutarını aşamaz.'
        : `Tutar açılış kaydının kalan tutarını aşamaz. Kalan tutar: ${amount}.`;
    },
  },
  {
    pattern: /supplier must match the opening entry party/i,
    message: () => 'Seçilen tedarikçi açılış kaydının carisiyle eşleşmiyor.',
  },
  {
    pattern: /customer must match the opening entry party/i,
    message: () => 'Seçilen müşteri açılış kaydının carisiyle eşleşmiyor.',
  },
  {
    pattern: /must match the opening entry currency/i,
    message: () => 'Para birimi açılış kaydının para birimiyle eşleşmelidir.',
  },
  {
    pattern: /must match the financial account currency|opening currency must match/i,
    message: () => 'Para birimi seçilen finansal hesabın para birimiyle eşleşmelidir.',
  },
  {
    pattern: /opening amount cannot be zero|amount cannot be zero/i,
    message: () => 'Açılış tutarı sıfır olamaz.',
  },
  {
    pattern: /opening amount must be greater than zero/i,
    message: () => 'Tedarikçi ve müşteri açılış tutarları sıfırdan büyük olmalıdır.',
  },
  {
    pattern: /opening entry cannot name a (party|project|financial account)/i,
    message: () => 'Seçilen açılış türü için geçersiz hedef alanları gönderildi.',
  },
  {
    pattern: /must have the supplier or subcontractor role/i,
    message: () => 'Seçilen cari Tedarikçi veya Taşeron rolüne sahip değil.',
  },

  {
    pattern: /posted supplier payments|active payments|kesinleşmiş ödeme/i,
    message: () =>
      'Bu gider için kesinleşmiş ödeme bulunduğundan gider ters çevrilemez. Önce ilgili ödemeleri ters çevirin.',
  },
  {
    pattern: /active posted collections|posted customer collections|kesinleşmiş tahsilat/i,
    message: () =>
      'Bu alacak için kesinleşmiş tahsilat bulunduğundan kayıt ters çevrilemez. Önce ilgili tahsilatları ters çevirin.',
  },
  {
    pattern: /remaining amount on this expense|would overpay|overpay/i,
    message: (detail) => {
      const amount = remainingAmount(detail);

      return amount === null
        ? 'Ödeme tutarı giderin kalan borcunu aşamaz.'
        : `Ödeme tutarı giderin kalan borcunu aşamaz. Kullanılabilir kalan tutar: ${amount}.`;
    },
  },
  {
    pattern: /exceed the receivable|would overcollect|overcollect/i,
    message: (detail) => {
      const amount = remainingAmount(detail);

      return amount === null
        ? 'Tahsilat tutarı alacağın kalan tutarını aşamaz.'
        : `Tahsilat tutarı alacağın kalan tutarını aşamaz. Kalan alacak: ${amount}.`;
    },
  },
  {
    pattern:
      /financial account.*archived|account is archived|account unavailable|archived or unavailable/i,
    message: () => 'Arşivlenmiş finansal hesap bu işlemde kullanılamaz. Aktif bir hesap seçin.',
  },
  {
    pattern: /supplier must match|supplier does not match/i,
    message: () => 'Seçilen tedarikçi giderin tedarikçisiyle eşleşmiyor.',
  },
  {
    pattern: /customer must match|customer does not match/i,
    message: () => 'Seçilen müşteri alacağın müşterisiyle eşleşmiyor.',
  },
  {
    pattern: /must have the customer role|invalid customer role/i,
    message: () =>
      'Seçilen cari Müşteri rolüne sahip değil. Yalnızca Müşteri rolündeki cariler için alacak kaydedilebilir.',
  },
  {
    pattern: /posted, non-reversed receivable|only a posted[^.]*receivable/i,
    message: () =>
      'Yalnızca kesinleşmiş ve ters çevrilmemiş bir müşteri alacağı için tahsilat kaydedilebilir.',
  },
  {
    pattern: /due date cannot be earlier/i,
    message: () => 'Vade tarihi, alacak tarihinden önce olamaz.',
  },
  {
    pattern: /only a draft [^.]* can be modified|not a draft|posted records? cannot be edited/i,
    message: () =>
      'Kesinleşmiş veya ters çevrilmiş kayıtlar düzenlenemez. Yalnızca taslak kayıtlar düzenlenebilir.',
  },
  {
    pattern: /already (?:been )?posted/i,
    message: () => 'Bu kayıt zaten kesinleştirilmiş.',
  },
  {
    pattern: /already (?:been )?reversed/i,
    message: () => 'Bu kayıt zaten ters çevrilmiş.',
  },
  {
    pattern: /only a draft [^.]* can be posted|cannot be posted/i,
    message: () => 'Yalnızca taslak kayıtlar kesinleştirilebilir.',
  },
  {
    pattern: /draft [^.]* cannot be reversed/i,
    message: () => 'Taslak kayıtlar ters çevrilemez. Önce kaydı kesinleştirin.',
  },
];

/** Pulls the remaining figure out of a sentence such as "Remaining amount is 60000 TRY." */
function remainingAmount(detail: string): string | null {
  const match = detail.match(
    /(?:is|kalan(?: tutar| alacak)?)[^0-9]*([0-9]+(?:[.,][0-9]+)?)(?:\s*(TRY))?/i,
  );

  return match === null ? null : `${match[1]} ${match[2] ?? 'TRY'}`;
}

function mapKnownMessage(detail: string): string {
  return KNOWN_MESSAGES.find(({ pattern }) => pattern.test(detail))?.message(detail) ?? detail;
}

/** Finance-specific Turkish presentation for RFC ProblemDetails responses. */
export function toFinanceErrorMessage(error: unknown): string {
  if (!(error instanceof ApiError)) {
    return error instanceof Error ? error.message : 'Sunucuya ulaşılamadı. Lütfen yeniden deneyin.';
  }

  const validation =
    error.validationErrors === null
      ? []
      : Object.values(error.validationErrors).flat().map(mapKnownMessage);

  return validation.length > 0 ? validation.join(' ') : mapKnownMessage(error.message);
}
