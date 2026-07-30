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
    return { ok: false, message: 'Amount is required.' };
  }

  if (!AMOUNT_PATTERN.test(trimmed)) {
    return {
      ok: false,
      message:
        'Enter a positive amount with up to two decimal places (for example 100000 or 40.50).',
    };
  }

  const value = Number(trimmed);

  if (!Number.isFinite(value) || value <= 0) {
    return { ok: false, message: 'Amount must be greater than zero.' };
  }

  return { ok: true, value };
}

/** react-hook-form validator that reuses {@link parseAmountInput}. */
export function validateAmountInput(raw: string): true | string {
  const parsed = parseAmountInput(raw);

  return parsed.ok ? true : parsed.message;
}
