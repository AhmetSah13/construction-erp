import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useMemo, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { ApiError } from '../api/http';
import { ErrorState, LoadingState } from '../components/StateMessage';
import { listParties, type Party } from '../parties/partiesApi';
import { listProjects } from '../projects/projectsApi';
import { createExpense, getExpense, updateExpense, type ExpenseWriteRequest } from './expensesApi';
import { parseAmountInput, validateAmountInput } from './money';

interface ExpenseFormValues {
  supplierPartyId: string;
  projectId: string;
  expenseDate: string;
  description: string;
  amount: string;
}

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

const EMPTY_FORM: ExpenseFormValues = {
  supplierPartyId: '',
  projectId: '',
  expenseDate: todayIsoDate(),
  description: '',
  amount: '',
};

function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(values: ExpenseFormValues): ExpenseWriteRequest {
  const amount = parseAmountInput(values.amount);

  if (!amount.ok) {
    throw new Error(amount.message);
  }

  return {
    supplierPartyId: values.supplierPartyId,
    projectId: orNull(values.projectId),
    expenseDate: values.expenseDate,
    description: values.description.trim(),
    amount: amount.value,
    currency: 'TRY',
  };
}

function mergeAssignableSuppliers(
  suppliers: readonly Party[] | undefined,
  subcontractors: readonly Party[] | undefined,
): Party[] {
  const byId = new Map<string, Party>();

  for (const party of [...(suppliers ?? []), ...(subcontractors ?? [])]) {
    if (!party.isArchived) {
      byId.set(party.id, party);
    }
  }

  return [...byId.values()].sort((left, right) =>
    left.displayName.localeCompare(right.displayName, 'tr'),
  );
}

export default function ExpenseFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['expense', id],
    queryFn: () => getExpense(id!),
    enabled: isEdit,
  });

  const suppliers = useQuery({
    queryKey: ['parties', { role: 'Supplier', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Supplier', pageSize: 200 }),
  });

  const subcontractors = useQuery({
    queryKey: ['parties', { role: 'Subcontractor', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Subcontractor', pageSize: 200 }),
  });

  const projects = useQuery({
    queryKey: ['projects', { pageSize: 200 }],
    queryFn: () => listProjects({ pageSize: 200 }),
  });

  const assignableSuppliers = useMemo(
    () => mergeAssignableSuppliers(suppliers.data?.items, subcontractors.data?.items),
    [suppliers.data?.items, subcontractors.data?.items],
  );

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<ExpenseFormValues>({ defaultValues: EMPTY_FORM });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({
      supplierPartyId: existing.data.supplierPartyId,
      projectId: existing.data.projectId ?? '',
      expenseDate: existing.data.expenseDate,
      description: existing.data.description,
      amount: String(existing.data.amount),
    });
  }, [existing.data, reset]);

  const save = useMutation({
    mutationFn: (values: ExpenseFormValues) =>
      isEdit ? updateExpense(id, toRequest(values)) : createExpense(toRequest(values)),
    onSuccess: async (expense) => {
      await queryClient.invalidateQueries({ queryKey: ['expenses'] });
      await queryClient.invalidateQueries({ queryKey: ['expense', expense.id] });
      navigate(`/expenses/${expense.id}`);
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
    return <LoadingState label="Loading expense…" />;
  }

  if (isEdit && existing.isError) {
    return <ErrorState error={existing.error} />;
  }

  if (isEdit && existing.data !== undefined && existing.data.status !== 'Draft') {
    return (
      <p className="state state--error" role="alert">
        Only a draft expense can be edited.
      </p>
    );
  }

  return (
    <section>
      <h2>{isEdit ? 'Edit expense' : 'New expense'}</h2>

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
          <label htmlFor="supplierPartyId">Supplier</label>
          <select
            id="supplierPartyId"
            {...register('supplierPartyId', { required: 'Supplier is required.' })}
            aria-invalid={errors.supplierPartyId !== undefined}
          >
            <option value="">Select a supplier</option>
            {assignableSuppliers.map((party) => (
              <option key={party.id} value={party.id}>
                {party.displayName}
              </option>
            ))}
          </select>
          {errors.supplierPartyId && (
            <span className="field-error" role="alert">
              {errors.supplierPartyId.message}
            </span>
          )}
        </div>

        <div className="record-form__field">
          <label htmlFor="projectId">Project</label>
          <select id="projectId" {...register('projectId')}>
            <option value="">No project</option>
            {projects.data?.items
              .filter((project) => !project.isArchived)
              .map((project) => (
                <option key={project.id} value={project.id}>
                  {project.code} · {project.name}
                </option>
              ))}
          </select>
        </div>

        <div className="record-form__row">
          <div className="record-form__field">
            <label htmlFor="expenseDate">Expense date</label>
            <input
              id="expenseDate"
              type="date"
              {...register('expenseDate', { required: 'Expense date is required.' })}
              aria-invalid={errors.expenseDate !== undefined}
            />
            {errors.expenseDate && (
              <span className="field-error" role="alert">
                {errors.expenseDate.message}
              </span>
            )}
          </div>

          <div className="record-form__field">
            <label htmlFor="amount">Amount (TRY)</label>
            <input
              id="amount"
              inputMode="decimal"
              autoComplete="off"
              placeholder="100000.00"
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
              required: 'Description is required.',
              maxLength: { value: 500, message: 'Description must be at most 500 characters.' },
            })}
            aria-invalid={errors.description !== undefined}
          />
          {errors.description && (
            <span className="field-error" role="alert">
              {errors.description.message}
            </span>
          )}
        </div>

        <div className="record-form__actions">
          <button type="submit" disabled={isSubmitting || save.isPending}>
            {save.isPending ? 'Saving…' : 'Save expense'}
          </button>
          <button type="button" onClick={() => navigate('/expenses')} disabled={save.isPending}>
            Cancel
          </button>
        </div>
      </form>
    </section>
  );
}
