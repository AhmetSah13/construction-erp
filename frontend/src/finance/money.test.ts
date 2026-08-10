import { describe, expect, it } from 'vitest';

import { formatListDate, formatTry, parseAmountInput, validateAmountInput } from './money';

describe('money helpers', () => {
  it('formats TRY amounts for display', () => {
    expect(formatTry(100_000)).toMatch(/100/);
    expect(formatTry(40_000.5)).toMatch(/40/);
  });

  it('formats API calendar dates as Turkish dd.MM.yyyy for lists', () => {
    expect(formatListDate('2026-07-30')).toBe('30.07.2026');
    expect(formatListDate('2026-07-30T10:00:00Z')).toBe('30.07.2026');
    expect(formatListDate(null)).toBe('—');
    expect(formatListDate('')).toBe('—');
  });

  it('accepts positive amounts with up to two decimal places', () => {
    expect(parseAmountInput('100000')).toEqual({ ok: true, value: 100_000 });
    expect(parseAmountInput('40.50')).toEqual({ ok: true, value: 40.5 });
  });

  it('rejects empty, zero and malformed amounts', () => {
    expect(parseAmountInput('').ok).toBe(false);
    expect(parseAmountInput('0').ok).toBe(false);
    expect(parseAmountInput('1,000').ok).toBe(false);
    expect(parseAmountInput('10.123').ok).toBe(false);
    expect(validateAmountInput('')).toEqual(expect.any(String));
  });
});
