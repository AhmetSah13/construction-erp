import { ApiError } from '../api/http';
import { toMessage } from '../api/errorMessage';

const ACTIVE_PAYMENT_BLOCKS_REVERSE =
  'Bu gider için kesinleşmiş ödeme bulunduğundan gider ters çevrilemez. Önce ilgili ödemeleri ters çevirin.';

/**
 * Surfaces expense post/reverse failures for the UI.
 *
 * The known "active posted payments block reverse" conflict is shown in clear
 * Turkish business language. Other ProblemDetails stay as the backend returned them.
 */
export function toExpenseActionMessage(error: unknown): string {
  if (!(error instanceof ApiError) || error.status !== 409) {
    return toMessage(error);
  }

  const detail = toMessage(error);

  if (/posted supplier payments/i.test(detail) || /kesinleşmiş ödeme/i.test(detail)) {
    return ACTIVE_PAYMENT_BLOCKS_REVERSE;
  }

  return detail;
}
