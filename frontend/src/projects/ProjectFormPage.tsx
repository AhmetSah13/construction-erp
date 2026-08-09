import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { useUnsavedChangesWarning } from '../app/useUnsavedChangesWarning';
import { ApiError } from '../api/http';
import { listParties } from '../parties/partiesApi';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input, Select } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { useCancelHref } from '../app/backTarget';
import FormActions from '../ui/FormActions';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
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

  // "İptal" goes exactly where the back link above the title goes, so the two
  // can never point the reader at two different places.
  const cancelHref = useCancelHref('/projects');
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['project', id],
    queryFn: () => getProject(id!),
    enabled: isEdit,
  });

  const customers = useQuery({
    queryKey: ['parties', { role: 'Customer', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Customer', pageSize: 200 }),
  });

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting, isDirty },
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

  // Only once the reader has actually changed something: an untouched form
  // that argues about being left is a form nobody trusts.
  useUnsavedChangesWarning(isDirty && !isSubmitting);

  const busy = isSubmitting || save.isPending;

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Proje yükleniyor…" rows={5} />;
  }

  if (isEdit && existing.isError) {
    return <PageError title="Proje yüklenemedi">{toMessage(existing.error)}</PageError>;
  }

  if (isEdit && existing.data?.isArchived === true) {
    return (
      <PageError title="Düzenleme kapalı">Bu proje arşivlendiği için artık düzenlenemez.</PageError>
    );
  }

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Projeyi Düzenle' : 'Yeni Proje'}
        description={
          isEdit
            ? 'Proje bilgilerini güncelleyin. Kaydetmeden çıkmak için İptal’e basın.'
            : 'Yeni bir şantiye veya proje kaydı oluşturun.'
        }
      />

      <form
        noValidate
        onSubmit={(event) => {
          setFormError(null);
          void handleSubmit((values) => save.mutateAsync(values).catch(() => undefined))(event);
        }}
      >
        {formError !== null && (
          <Alert tone="danger" className="mb-4" title="Kayıt başarısız">
            {formError}
          </Alert>
        )}

        <Card className="mb-4">
          <CardHeader title="Temel Bilgiler" description="Zorunlu alanlar * ile işaretlenmiştir." />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Input
              label="Proje Kodu *"
              {...register('code', {
                required: 'Proje kodu zorunludur.',
                maxLength: { value: 50, message: 'Proje kodu en fazla 50 karakter olabilir.' },
              })}
              error={errors.code?.message}
            />

            <Select label="Durum *" {...register('status')}>
              {PROJECT_STATUSES.map((value) => (
                <option key={value} value={value}>
                  {PROJECT_STATUS_LABELS[value]}
                </option>
              ))}
            </Select>

            <Input
              label="Proje Adı *"
              className="md:col-span-2"
              {...register('name', {
                required: 'Proje adı zorunludur.',
                maxLength: { value: 200, message: 'Proje adı en fazla 200 karakter olabilir.' },
              })}
              error={errors.name?.message}
            />

            <Select
              label="Müşteri"
              className="md:col-span-2"
              {...register('customerPartyId')}
              error={customers.isError ? 'Müşteriler yüklenemedi.' : null}
            >
              <option value="">Müşteri yok</option>
              {customers.data?.items.map((party) => (
                <option key={party.id} value={party.id}>
                  {party.displayName}
                </option>
              ))}
            </Select>
          </CardBody>
        </Card>

        <Card className="mb-4">
          <CardHeader title="Konum ve Tarihler" />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Input
              label="Konum"
              className="md:col-span-2"
              {...register('location', { maxLength: 500 })}
            />

            <Input label="Başlangıç Tarihi" type="date" {...register('startDate')} />

            <Input
              label="Tahmini Bitiş Tarihi"
              type="date"
              {...register('expectedEndDate', {
                validate: (value, values) =>
                  value === '' ||
                  values.startDate === '' ||
                  value >= values.startDate ||
                  'Tahmini bitiş tarihi başlangıç tarihinden önce olamaz.',
              })}
              error={errors.expectedEndDate?.message}
            />
          </CardBody>

          <FormActions cancelHref={cancelHref} busy={busy} />
        </Card>
      </form>
    </section>
  );
}
