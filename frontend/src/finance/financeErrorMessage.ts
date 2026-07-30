import { ApiError } from '../api/http';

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
    pattern: /remaining amount on this expense|would overpay|overpay/i,
    message: (detail) => {
      const amount = detail.match(
        /(?:is|kalan(?: tutar)?)[^0-9]*([0-9]+(?:[.,][0-9]+)?)(?:\s*(TRY))?/i,
      );
      return amount === null
        ? 'Ödeme tutarı giderin kalan borcunu aşamaz.'
        : `Ödeme tutarı giderin kalan borcunu aşamaz. Kullanılabilir kalan tutar: ${amount[1]} ${amount[2] ?? 'TRY'}.`;
    },
  },
  {
    pattern: /financial account.*archived|account is archived|account unavailable/i,
    message: () => 'Arşivlenmiş finansal hesap ödemede kullanılamaz. Aktif bir hesap seçin.',
  },
  {
    pattern: /supplier must match|supplier does not match/i,
    message: () => 'Seçilen tedarikçi giderin tedarikçisiyle eşleşmiyor.',
  },
  {
    pattern: /only a draft .* can be modified|not a draft|posted records? cannot be edited/i,
    message: () =>
      'Kesinleşmiş veya ters çevrilmiş kayıtlar düzenlenemez. Yalnızca taslak kayıtlar düzenlenebilir.',
  },
  {
    pattern: /already (?:been )?posted|already posted/i,
    message: () => 'Bu kayıt zaten kesinleştirilmiş.',
  },
  {
    pattern: /already (?:been )?reversed|already reversed/i,
    message: () => 'Bu kayıt zaten ters çevrilmiş.',
  },
  {
    pattern: /only a draft payment can be posted|payment cannot be posted/i,
    message: () => 'Yalnızca taslak ödemeler kesinleştirilebilir.',
  },
];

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
