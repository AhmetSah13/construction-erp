/**
 * Turkish labels and visual tones for the record lifecycles the product exposes.
 *
 * The wire value stays the English enum name the API sends; only what the user
 * reads is translated. Keeping the mapping here — rather than one copy per
 * module — is what makes "Kesinleşti" mean the same thing, and look the same,
 * on an expense as on a payment.
 */

/** How a status is coloured. The word always carries the meaning as well. */
export type StatusTone = 'neutral' | 'info' | 'success' | 'warning' | 'danger';

export const PROJECT_STATUS_LABELS_TR = {
  Draft: 'Taslak',
  Active: 'Aktif',
  OnHold: 'Beklemede',
  Completed: 'Tamamlandı',
  Cancelled: 'İptal Edildi',
  Archived: 'Arşivlendi',
} as const;

export type ProjectStatusKey = keyof typeof PROJECT_STATUS_LABELS_TR;

export const PROJECT_STATUS_TONES: Record<ProjectStatusKey, StatusTone> = {
  Draft: 'neutral',
  Active: 'success',
  OnHold: 'warning',
  Completed: 'info',
  Cancelled: 'danger',
  Archived: 'neutral',
};

/** Expenses and supplier payments share one lifecycle: Draft -> Posted -> Reversed. */
export const FINANCIAL_STATUS_LABELS_TR = {
  Draft: 'Taslak',
  Posted: 'Kesinleşti',
  Reversed: 'Ters Çevrildi',
} as const;

export type FinancialStatusKey = keyof typeof FINANCIAL_STATUS_LABELS_TR;

export const FINANCIAL_STATUS_TONES: Record<FinancialStatusKey, StatusTone> = {
  Draft: 'neutral',
  // "Posted" is the committed, trustworthy state, not an alarming one.
  Posted: 'success',
  // A reversal is a correction, not a failure — it is called out, not alarmed.
  Reversed: 'warning',
};
