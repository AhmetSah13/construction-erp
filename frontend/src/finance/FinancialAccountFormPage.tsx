import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { ApiError } from '../api/http';
import { ErrorState, LoadingState } from '../components/StateMessage';
import {
  createFinancialAccount,
  FINANCIAL_ACCOUNT_TYPE_LABELS,
  FINANCIAL_ACCOUNT_TYPES,
  getFinancialAccount,
  updateFinancialAccount,
  type FinancialAccountType,
  type FinancialAccountWriteRequest,
} from './financialAccountsApi';

interface AccountFormValues {
  code: string;
  name: string;
  type: FinancialAccountType;
}

const EMPTY_FORM: AccountFormValues = {
  code: '',
  name: '',
  type: 'Bank',
};

function toRequest(values: AccountFormValues): FinancialAccountWriteRequest {
  return {
    code: values.code.trim(),
    name: values.name.trim(),
    type: values.type,
    currency: 'TRY',
  };
}

export default function FinancialAccountFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['financial-account', id],
    queryFn: () => getFinancialAccount(id!),
    enabled: isEdit,
  });

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<AccountFormValues>({ defaultValues: EMPTY_FORM });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({
      code: existing.data.code,
      name: existing.data.name,
      type: existing.data.type,
    });
  }, [existing.data, reset]);

  const save = useMutation({
    mutationFn: (values: AccountFormValues) =>
      isEdit
        ? updateFinancialAccount(id, toRequest(values))
        : createFinancialAccount(toRequest(values)),
    onSuccess: async (account) => {
      await queryClient.invalidateQueries({ queryKey: ['financial-accounts'] });
      await queryClient.invalidateQueries({ queryKey: ['financial-account', account.id] });
      navigate(`/financial-accounts/${account.id}`);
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
    return <LoadingState label="Loading account…" />;
  }

  if (isEdit && existing.isError) {
    return <ErrorState error={existing.error} />;
  }

  if (isEdit && existing.data?.isArchived === true) {
    return (
      <p className="state state--error" role="alert">
        This account is archived and can no longer be edited.
      </p>
    );
  }

  return (
    <section>
      <h2>{isEdit ? 'Edit financial account' : 'New financial account'}</h2>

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

        <div className="record-form__row">
          <div className="record-form__field">
            <label htmlFor="code">Code</label>
            <input
              id="code"
              {...register('code', {
                required: 'Code is required.',
                maxLength: { value: 50, message: 'Code must be at most 50 characters.' },
              })}
              aria-invalid={errors.code !== undefined}
            />
            {errors.code && (
              <span className="field-error" role="alert">
                {errors.code.message}
              </span>
            )}
          </div>

          <div className="record-form__field">
            <label htmlFor="type">Type</label>
            <select id="type" {...register('type')}>
              {FINANCIAL_ACCOUNT_TYPES.map((value) => (
                <option key={value} value={value}>
                  {FINANCIAL_ACCOUNT_TYPE_LABELS[value]}
                </option>
              ))}
            </select>
          </div>
        </div>

        <div className="record-form__field">
          <label htmlFor="name">Name</label>
          <input
            id="name"
            {...register('name', {
              required: 'Name is required.',
              maxLength: { value: 200, message: 'Name must be at most 200 characters.' },
            })}
            aria-invalid={errors.name !== undefined}
          />
          {errors.name && (
            <span className="field-error" role="alert">
              {errors.name.message}
            </span>
          )}
        </div>

        <p className="muted">Currency is TRY for every account in this release.</p>

        <div className="record-form__actions">
          <button type="submit" disabled={isSubmitting || save.isPending}>
            {save.isPending ? 'Saving…' : 'Save account'}
          </button>
          <button
            type="button"
            onClick={() => navigate('/financial-accounts')}
            disabled={save.isPending}
          >
            Cancel
          </button>
        </div>
      </form>
    </section>
  );
}
