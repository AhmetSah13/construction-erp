/**
 * Display and form helpers for monetary amounts.
 *
 * Authoritative arithmetic (outstanding, settlement, overpayment) stays on the server.
 * The UI only formats values the API returned and validates that form text looks like a
 * positive amount with at most two decimal places before sending it as JSON.
 */

const tryDisplay = new Intl.NumberFormat('tr-TR', {
  style: 'currency',
  currency: 'TRY',
});

/** Formats an API decimal for users (e.g. `100000` → `₺100.000,00`). */
export function formatTry(amount: number): string {
  return tryDisplay.format(amount);
}

/**
 * Formats an API calendar date (`yyyy-MM-dd` or ISO datetime prefix) for list UIs
 * as `dd.MM.yyyy`. Does not change values sent back to the API.
 */
export function formatListDate(value: string | null | undefined): string {
  if (value === null || value === undefined || value === '') {
    return '—';
  }

  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(value);
  if (match === null) {
    return value;
  }

  return `${match[3]}.${match[2]}.${match[1]}`;
}

const AMOUNT_PATTERN = /^\d+(\.\d{1,2})?$/;

/**
 * Turns a form amount string into the number the API expects, or a validation message.
 * Commas are rejected so "1.000" cannot be misread as one thousand vs one.
 */
export function parseAmountInput(
  raw: string,
):
  { readonly ok: true; readonly value: number } | { readonly ok: false; readonly message: string } {
  const trimmed = raw.trim();

  if (trimmed === '') {
    return { ok: false, message: 'Tutar zorunludur.' };
  }

  if (!AMOUNT_PATTERN.test(trimmed)) {
    return {
      ok: false,
      message: 'En fazla iki ondalık basamaklı pozitif bir tutar girin (örnek: 100000 veya 40.50).',
    };
  }

  const value = Number(trimmed);

  if (!Number.isFinite(value) || value <= 0) {
    return { ok: false, message: 'Tutar sıfırdan büyük olmalıdır.' };
  }

  return { ok: true, value };
}

/** react-hook-form validator that reuses {@link parseAmountInput}. */
export function validateAmountInput(raw: string): true | string {
  const parsed = parseAmountInput(raw);

  return parsed.ok ? true : parsed.message;
}

const SIGNED_AMOUNT_PATTERN = /^-?\d+(\.\d{1,2})?$/;

/**
 * The signed variant, for a cash or bank opening balance.
 *
 * An account may start overdrawn, so a leading minus is accepted — but zero is
 * not, because an opening of nothing is not a position worth recording (ADR-010).
 */
export function parseSignedAmountInput(
  raw: string,
):
  { readonly ok: true; readonly value: number } | { readonly ok: false; readonly message: string } {
  const trimmed = raw.trim();

  if (trimmed === '') {
    return { ok: false, message: 'Tutar zorunludur.' };
  }

  if (!SIGNED_AMOUNT_PATTERN.test(trimmed)) {
    return {
      ok: false,
      message:
        'En fazla iki ondalık basamaklı bir tutar girin (örnek: 50000, 50000.75 veya -25000).',
    };
  }

  const value = Number(trimmed);

  if (!Number.isFinite(value)) {
    return { ok: false, message: 'Geçerli bir tutar girin.' };
  }

  if (value === 0) {
    return { ok: false, message: 'Açılış tutarı sıfır olamaz.' };
  }

  return { ok: true, value };
}

/** react-hook-form validator that reuses {@link parseSignedAmountInput}. */
export function validateSignedAmountInput(raw: string): true | string {
  const parsed = parseSignedAmountInput(raw);

  return parsed.ok ? true : parsed.message;
}
