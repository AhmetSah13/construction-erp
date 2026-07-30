import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams } from 'react-router-dom';

import { ApiError } from '../api/http';
import { toMessage } from '../api/errorMessage';
import { ErrorState, LoadingState } from '../components/StateMessage';
import {
  createParty,
  getParty,
  PARTY_KINDS,
  PARTY_ROLES,
  updateParty,
  type PartyKind,
  type PartyRole,
  type PartyWriteRequest,
} from './partiesApi';

interface PartyFormValues {
  displayName: string;
  kind: PartyKind;
  roles: PartyRole[];
  taxNumber: string;
  taxOffice: string;
  email: string;
  phone: string;
  address: string;
}

const EMPTY_FORM: PartyFormValues = {
  displayName: '',
  kind: 'Organization',
  roles: [],
  taxNumber: '',
  taxOffice: '',
  email: '',
  phone: '',
  address: '',
};

/** An untouched optional field is sent as `null`, which is how the API stores "not provided". */
function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(values: PartyFormValues): PartyWriteRequest {
  return {
    displayName: values.displayName.trim(),
    kind: values.kind,
    roles: values.roles,
    taxNumber: orNull(values.taxNumber),
    taxOffice: orNull(values.taxOffice),
    email: orNull(values.email),
    phone: orNull(values.phone),
    address: orNull(values.address),
  };
}

export default function PartyFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['party', id],
    queryFn: () => getParty(id!),
    enabled: isEdit,
  });

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<PartyFormValues>({ defaultValues: EMPTY_FORM });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({
      displayName: existing.data.displayName,
      kind: existing.data.kind,
      roles: [...existing.data.roles],
      taxNumber: existing.data.taxNumber ?? '',
      taxOffice: existing.data.taxOffice ?? '',
      email: existing.data.email ?? '',
      phone: existing.data.phone ?? '',
      address: existing.data.address ?? '',
    });
  }, [existing.data, reset]);

  const save = useMutation({
    mutationFn: (values: PartyFormValues) =>
      isEdit ? updateParty(id, toRequest(values)) : createParty(toRequest(values)),
    onSuccess: async (party) => {
      await queryClient.invalidateQueries({ queryKey: ['parties'] });
      await queryClient.invalidateQueries({ queryKey: ['party', party.id] });

      navigate(`/parties/${party.id}`);
    },
    onError: (error: unknown) => {
      // Field-level messages the server produced are shown next to the fields the API named;
      // anything else is a single message above the form.
      setFormError(
        error instanceof ApiError && error.validationErrors !== null
          ? Object.values(error.validationErrors).flat().join(' ')
          : toMessage(error),
      );
    },
  });

  if (isEdit && existing.isPending) {
    return <LoadingState label="Loading party…" />;
  }

  if (isEdit && existing.isError) {
    return <ErrorState error={existing.error} />;
  }

  if (isEdit && existing.data?.isArchived === true) {
    return (
      <p className="state state--error" role="alert">
        This party is archived and can no longer be edited.
      </p>
    );
  }

  return (
    <section>
      <h2>{isEdit ? 'Edit party' : 'New party'}</h2>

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
          <label htmlFor="displayName">Display name</label>
          <input
            id="displayName"
            {...register('displayName', {
              required: 'Display name is required.',
              maxLength: { value: 200, message: 'Display name must be at most 200 characters.' },
            })}
            aria-invalid={errors.displayName !== undefined}
          />
          {errors.displayName && (
            <span className="field-error" role="alert">
              {errors.displayName.message}
            </span>
          )}
        </div>

        <div className="record-form__field">
          <label htmlFor="kind">Kind</label>
          <select id="kind" {...register('kind')}>
            {PARTY_KINDS.map((kind) => (
              <option key={kind} value={kind}>
                {kind}
              </option>
            ))}
          </select>
        </div>

        <fieldset className="record-form__field">
          <legend>Roles</legend>

          {PARTY_ROLES.map((role) => (
            <label key={role} className="checkbox">
              <input
                type="checkbox"
                value={role}
                {...register('roles', { required: 'Select at least one role.' })}
              />
              <span>{role}</span>
            </label>
          ))}

          {errors.roles && (
            <span className="field-error" role="alert">
              {errors.roles.message}
            </span>
          )}
        </fieldset>

        <div className="record-form__row">
          <div className="record-form__field">
            <label htmlFor="taxNumber">Tax number</label>
            <input id="taxNumber" {...register('taxNumber', { maxLength: 20 })} />
          </div>

          <div className="record-form__field">
            <label htmlFor="taxOffice">Tax office</label>
            <input id="taxOffice" {...register('taxOffice', { maxLength: 100 })} />
          </div>
        </div>

        <div className="record-form__row">
          <div className="record-form__field">
            <label htmlFor="email">Email</label>
            <input
              id="email"
              type="email"
              {...register('email', {
                pattern: { value: /^\S+@\S+\.\S+$/, message: 'Enter a valid email address.' },
              })}
              aria-invalid={errors.email !== undefined}
            />
            {errors.email && (
              <span className="field-error" role="alert">
                {errors.email.message}
              </span>
            )}
          </div>

          <div className="record-form__field">
            <label htmlFor="phone">Phone</label>
            <input id="phone" {...register('phone', { maxLength: 50 })} />
          </div>
        </div>

        <div className="record-form__field">
          <label htmlFor="address">Address</label>
          <textarea id="address" rows={3} {...register('address', { maxLength: 1000 })} />
        </div>

        <div className="record-form__actions">
          <button type="submit" disabled={isSubmitting || save.isPending}>
            {save.isPending ? 'Saving…' : 'Save party'}
          </button>
          <button type="button" onClick={() => navigate('/parties')} disabled={save.isPending}>
            Cancel
          </button>
        </div>
      </form>
    </section>
  );
}
