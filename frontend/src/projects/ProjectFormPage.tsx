import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams } from 'react-router-dom';

import { ApiError } from '../api/http';
import { toMessage } from '../api/errorMessage';
import { ErrorState, LoadingState } from '../components/StateMessage';
import { listParties } from '../parties/partiesApi';
import {
  createProject,
  getProject,
  PROJECT_STATUS_LABELS,
  PROJECT_STATUSES,
  updateProject,
  type ProjectStatus,
  type ProjectWriteRequest,
} from './projectsApi';

interface ProjectFormValues {
  code: string;
  name: string;
  status: ProjectStatus;
  customerPartyId: string;
  location: string;
  startDate: string;
  expectedEndDate: string;
}

const EMPTY_FORM: ProjectFormValues = {
  code: '',
  name: '',
  status: 'Draft',
  customerPartyId: '',
  location: '',
  startDate: '',
  expectedEndDate: '',
};

/** An untouched optional field is sent as `null`, which is how the API stores "not provided". */
function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(values: ProjectFormValues): ProjectWriteRequest {
  return {
    code: values.code.trim(),
    name: values.name.trim(),
    status: values.status,
    customerPartyId: orNull(values.customerPartyId),
    location: orNull(values.location),
    startDate: orNull(values.startDate),
    expectedEndDate: orNull(values.expectedEndDate),
  };
}

export default function ProjectFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['project', id],
    queryFn: () => getProject(id!),
    enabled: isEdit,
  });

  // Only parties that hold the Customer role can be selected; the server enforces the same
  // rule, so a stale list produces a validation error rather than a bad record.
  const customers = useQuery({
    queryKey: ['parties', { role: 'Customer', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Customer', pageSize: 200 }),
  });

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<ProjectFormValues>({ defaultValues: EMPTY_FORM });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({
      code: existing.data.code,
      name: existing.data.name,
      status: existing.data.status,
      customerPartyId: existing.data.customerPartyId ?? '',
      location: existing.data.location ?? '',
      startDate: existing.data.startDate ?? '',
      expectedEndDate: existing.data.expectedEndDate ?? '',
    });
  }, [existing.data, reset]);

  const save = useMutation({
    mutationFn: (values: ProjectFormValues) =>
      isEdit ? updateProject(id, toRequest(values)) : createProject(toRequest(values)),
    onSuccess: async (project) => {
      await queryClient.invalidateQueries({ queryKey: ['projects'] });
      await queryClient.invalidateQueries({ queryKey: ['project', project.id] });

      navigate(`/projects/${project.id}`);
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
    return <LoadingState label="Loading project…" />;
  }

  if (isEdit && existing.isError) {
    return <ErrorState error={existing.error} />;
  }

  if (isEdit && existing.data?.isArchived === true) {
    return (
      <p className="state state--error" role="alert">
        This project is archived and can no longer be edited.
      </p>
    );
  }

  return (
    <section>
      <h2>{isEdit ? 'Edit project' : 'New project'}</h2>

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
            <label htmlFor="status">Status</label>
            <select id="status" {...register('status')}>
              {PROJECT_STATUSES.map((value) => (
                <option key={value} value={value}>
                  {PROJECT_STATUS_LABELS[value]}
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

        <div className="record-form__field">
          <label htmlFor="customerPartyId">Customer</label>
          <select id="customerPartyId" {...register('customerPartyId')}>
            <option value="">No customer</option>
            {customers.data?.items.map((party) => (
              <option key={party.id} value={party.id}>
                {party.displayName}
              </option>
            ))}
          </select>
          {customers.isError && (
            <span className="field-error" role="alert">
              Customers could not be loaded.
            </span>
          )}
        </div>

        <div className="record-form__field">
          <label htmlFor="location">Location</label>
          <input id="location" {...register('location', { maxLength: 500 })} />
        </div>

        <div className="record-form__row">
          <div className="record-form__field">
            <label htmlFor="startDate">Start date</label>
            <input id="startDate" type="date" {...register('startDate')} />
          </div>

          <div className="record-form__field">
            <label htmlFor="expectedEndDate">Expected end date</label>
            <input
              id="expectedEndDate"
              type="date"
              {...register('expectedEndDate', {
                // The validator receives the whole form, so the rule reads the start date
                // without a `watch` subscription that re-renders on every keystroke.
                validate: (value, values) =>
                  value === '' ||
                  values.startDate === '' ||
                  value >= values.startDate ||
                  'The expected end date cannot be earlier than the start date.',
              })}
              aria-invalid={errors.expectedEndDate !== undefined}
            />
            {errors.expectedEndDate && (
              <span className="field-error" role="alert">
                {errors.expectedEndDate.message}
              </span>
            )}
          </div>
        </div>

        <div className="record-form__actions">
          <button type="submit" disabled={isSubmitting || save.isPending}>
            {save.isPending ? 'Saving…' : 'Save project'}
          </button>
          <button type="button" onClick={() => navigate('/projects')} disabled={save.isPending}>
            Cancel
          </button>
        </div>
      </form>
    </section>
  );
}
