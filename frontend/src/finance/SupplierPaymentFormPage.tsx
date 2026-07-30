import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { ApiError } from '../api/http';
import { ErrorState, LoadingState } from '../components/StateMessage';
import { listExpenses, getExpenseSettlementSummary } from './expensesApi';
import { listFinancialAccounts } from './financialAccountsApi';
import { formatTry, parseAmountInput, validateAmountInput } from './money';
import {
  createSupplierPayment,
  getSupplierPayment,
  updateSupplierPayment,
  type SupplierPaymentWriteRequest,
} from './supplierPaymentsApi';

interface PaymentFormValues {
  expenseId: string;
  financialAccountId: string;
  paymentDate: string;
  description: string;
  amount: string;
}

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(
  values: PaymentFormValues,
  supplierPartyId: string,
): SupplierPaymentWriteRequest {
  const amount = parseAmountInput(values.amount);

  if (!amount.ok) {
    throw new Error(amount.message);
  }

  return {
    expenseId: values.expenseId,
    supplierPartyId,
    financialAccountId: values.financialAccountId,
    paymentDate: values.paymentDate,
    description: orNull(values.description),
    amount: amount.value,
    currency: 'TRY',
  };
}

export default function SupplierPaymentFormPage() {
  const { id } = useParams<{ id: string }>();
  const [searchParams] = useSearchParams();
  const presetExpenseId = searchParams.get('expenseId') ?? '';
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['payment', id],
    queryFn: () => getSupplierPayment(id!),
    enabled: isEdit,
  });

  const postedExpenses = useQuery({
    queryKey: ['expenses', { status: 'Posted', pageSize: 200 }],
    queryFn: () => listExpenses({ status: 'Posted', pageSize: 200 }),
  });

  const accounts = useQuery({
    queryKey: ['financial-accounts', { pageSize: 200, includeArchived: false }],
    queryFn: () => listFinancialAccounts({ pageSize: 200, includeArchived: false }),
  });

  const {
    register,
    handleSubmit,
    reset,
    setValue,
    formState: { errors, isSubmitting },
  } = useForm<PaymentFormValues>({
    defaultValues: {
      expenseId: presetExpenseId,
      financialAccountId: '',
      paymentDate: todayIsoDate(),
      description: '',
      amount: '',
    },
  });

  // Create-mode selection is tracked locally so settlement can load without RHF `watch`.
  const [createExpenseId, setCreateExpenseId] = useState(presetExpenseId);
  const settlementExpenseId = isEdit ? (existing.data?.expenseId ?? '') : createExpenseId;

  const settlement = useQuery({
    queryKey: ['expense-settlement', settlementExpenseId],
    queryFn: () => getExpenseSettlementSummary(settlementExpenseId),
    enabled: settlementExpenseId !== '',
  });

  const selectedExpense = postedExpenses.data?.items.find(
    (expense) => expense.id === settlementExpenseId,
  );

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({
      expenseId: existing.data.expenseId,
      financialAccountId: existing.data.financialAccountId,
      paymentDate: existing.data.paymentDate,
      description: existing.data.description ?? '',
      amount: String(existing.data.amount),
    });
  }, [existing.data, reset]);

  // Options arrive after mount; re-apply the query-string expense once the list is ready so
  // the select does not stay empty after the browser drops an unknown option value.
  useEffect(() => {
    if (isEdit || presetExpenseId === '' || !postedExpenses.isSuccess) {
      return;
    }

    setValue('expenseId', presetExpenseId);
  }, [isEdit, presetExpenseId, postedExpenses.isSuccess, setValue]);

  const save = useMutation({
    mutationFn: (values: PaymentFormValues) => {
      const expense =
        postedExpenses.data?.items.find((item) => item.id === values.expenseId) ??
        (existing.data !== undefined && existing.data.expenseId === values.expenseId
          ? {
              supplierPartyId: existing.data.supplierPartyId,
            }
          : undefined);

      if (expense === undefined) {
        throw new Error('Select a posted expense.');
      }

      const request = toRequest(values, expense.supplierPartyId);

      return isEdit ? updateSupplierPayment(id, request) : createSupplierPayment(request);
    },
    onSuccess: async (payment) => {
      await queryClient.invalidateQueries({ queryKey: ['payments'] });
      await queryClient.invalidateQueries({ queryKey: ['payment', payment.id] });
      await queryClient.invalidateQueries({
        queryKey: ['expense-settlement', payment.expenseId],
      });
      navigate(`/payments/${payment.id}`);
    },
    onError: (error: unknown) => {
      setFormError(
        error instanceof ApiError && error.validationErrors !== null
          ? Object.values(error.validationErrors).flat().join(' ')
          : toMessage(error),
      );
    },
  });

  if (isEdit && existing.isPending) {
    return <LoadingState label="Loading payment…" />;
  }

  if (isEdit && existing.isError) {
    return <ErrorState error={existing.error} />;
  }

  if (isEdit && existing.data !== undefined && existing.data.status !== 'Draft') {
    return (
      <p className="state state--error" role="alert">
        Only a draft payment can be edited.
      </p>
    );
  }

  const activeAccounts = accounts.data?.items.filter((account) => !account.isArchived) ?? [];

  return (
    <section>
      <h2>{isEdit ? 'Edit supplier payment' : 'New supplier payment'}</h2>

      <form
        className="record-form"
        noValidate
        onSubmit={(event) => {
          setFormError(null);
          void handleSubmit((values) => save.mutateAsync(values).catch(() => undefined))(event);
        }}
      >
        {formError !== null && (
          <p className="state state--error" role="alert">
            {formError}
          </p>
        )}

        <div className="record-form__field">
          <label htmlFor="expenseId">Posted expense</label>
          <select
            id="expenseId"
            {...register('expenseId', {
              required: 'Expense is required.',
              onChange: (event) => setCreateExpenseId(event.target.value),
            })}
            aria-invalid={errors.expenseId !== undefined}
            disabled={isEdit}
          >
            <option value="">Select a posted expense</option>
            {postedExpenses.data?.items
              .filter((expense) => expense.reversalOfExpenseId === null)
              .map((expense) => (
                <option key={expense.id} value={expense.id}>
                  {expense.expenseNumber} · {expense.supplierDisplayName} ·{' '}
                  {formatTry(expense.amount)}
                </option>
              ))}
          </select>
          {errors.expenseId && (
            <span className="field-error" role="alert">
              {errors.expenseId.message}
            </span>
          )}
        </div>

        {selectedExpense !== undefined && (
          <p className="muted">
            Supplier: {selectedExpense.supplierDisplayName ?? selectedExpense.supplierPartyId}
          </p>
        )}

        {settlement.isSuccess && (
          <p className="settlement-hint" role="status">
            Remaining on this expense: {formatTry(settlement.data.remainingAmount)} (posted payments{' '}
            {formatTry(settlement.data.postedPaymentAmount)} of{' '}
            {formatTry(settlement.data.expenseAmount)})
          </p>
        )}

        <div className="record-form__field">
          <label htmlFor="financialAccountId">Financial account</label>
          <select
            id="financialAccountId"
            {...register('financialAccountId', { required: 'Financial account is required.' })}
            aria-invalid={errors.financialAccountId !== undefined}
          >
            <option value="">Select an account</option>
            {activeAccounts.map((account) => (
              <option key={account.id} value={account.id}>
                {account.code} · {account.name} ({account.type})
              </option>
            ))}
          </select>
          {errors.financialAccountId && (
            <span className="field-error" role="alert">
              {errors.financialAccountId.message}
            </span>
          )}
        </div>

        <div className="record-form__row">
          <div className="record-form__field">
            <label htmlFor="paymentDate">Payment date</label>
            <input
              id="paymentDate"
              type="date"
              {...register('paymentDate', { required: 'Payment date is required.' })}
              aria-invalid={errors.paymentDate !== undefined}
            />
            {errors.paymentDate && (
              <span className="field-error" role="alert">
                {errors.paymentDate.message}
              </span>
            )}
          </div>

          <div className="record-form__field">
            <label htmlFor="amount">Amount (TRY)</label>
            <input
              id="amount"
              inputMode="decimal"
              autoComplete="off"
              placeholder="40000.00"
              {...register('amount', { validate: validateAmountInput })}
              aria-invalid={errors.amount !== undefined}
            />
            {errors.amount && (
              <span className="field-error" role="alert">
                {errors.amount.message}
              </span>
            )}
          </div>
        </div>

        <div className="record-form__field">
          <label htmlFor="description">Description</label>
          <textarea
            id="description"
            rows={3}
            {...register('description', {
              maxLength: { value: 500, message: 'Description must be at most 500 characters.' },
            })}
          />
        </div>

        <div className="record-form__actions">
          <button type="submit" disabled={isSubmitting || save.isPending}>
            {save.isPending ? 'Saving…' : 'Save payment'}
          </button>
          <button type="button" onClick={() => navigate('/payments')} disabled={save.isPending}>
            Cancel
          </button>
        </div>
      </form>
    </section>
  );
}
