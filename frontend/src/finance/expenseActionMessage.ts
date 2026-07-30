import { toFinanceErrorMessage } from './financeErrorMessage';

/**
 * Surfaces expense post/reverse failures for the UI.
 *
 * The known "active posted payments block reverse" conflict is shown in clear
 * Turkish business language. Other ProblemDetails stay as the backend returned them.
 */
export function toExpenseActionMessage(error: unknown): string {
  return toFinanceErrorMessage(error);
}
