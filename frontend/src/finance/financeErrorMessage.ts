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
