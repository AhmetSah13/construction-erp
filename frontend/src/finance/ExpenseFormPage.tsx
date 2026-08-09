import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useMemo, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { useUnsavedChangesWarning } from '../app/useUnsavedChangesWarning';
import { ApiError } from '../api/http';
import { listParties } from '../parties/partiesApi';
import { listProjects } from '../projects/projectsApi';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input, Select, Textarea } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { useCancelHref } from '../app/backTarget';
import FormActions from '../ui/FormActions';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import { expensePartyOptionLabel, mergeAssignableExpenseParties } from './expenseAssignableParties';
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

export default function ExpenseFormPage() {
  // "İptal" lands where the back link above the title lands.
  const cancelHref = useCancelHref('/expenses');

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
    () => mergeAssignableExpenseParties(suppliers.data?.items, subcontractors.data?.items),
    [suppliers.data?.items, subcontractors.data?.items],
  );

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting, isDirty },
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

  // Only once the reader has actually changed something: an untouched form
  // that argues about being left is a form nobody trusts.
  useUnsavedChangesWarning(isDirty && !isSubmitting);

  const busy = isSubmitting || save.isPending;
  const lookupsPending = suppliers.isPending || subcontractors.isPending || projects.isPending;

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Gider yükleniyor…" rows={5} />;
  }

  if (isEdit && existing.isError) {
    return <PageError title="Gider yüklenemedi">{toMessage(existing.error)}</PageError>;
  }

  if (isEdit && existing.data !== undefined && existing.data.status !== 'Draft') {
    return <PageError title="Düzenleme kapalı">Yalnızca taslak giderler düzenlenebilir.</PageError>;
  }

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Gideri Düzenle' : 'Yeni Gider'}
        description={
          isEdit
            ? 'Taslak gider bilgilerini güncelleyin. Kaydetmeden çıkmak için İptal’e basın.'
            : 'Yeni bir tedarikçi gideri oluşturun. Kaydettikten sonra kesinleştirme ayrı bir adımdır.'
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

        {lookupsPending && (
          <LoadingBlock className="mb-4" label="Seçenekler yükleniyor…" rows={2} />
        )}

        <Card className="mb-4">
          <CardHeader
            title="Gider Bilgileri"
            description="Zorunlu alanlar * ile işaretlenmiştir."
          />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Select
              label="Tedarikçi *"
              className="md:col-span-2"
              {...register('supplierPartyId', { required: 'Tedarikçi zorunludur.' })}
              error={errors.supplierPartyId?.message}
            >
              <option value="">Tedarikçi seçin</option>
              {assignableSuppliers.map((party) => (
                <option key={party.id} value={party.id}>
                  {expensePartyOptionLabel(party)}
                </option>
              ))}
            </Select>

            <Select label="Proje" {...register('projectId')}>
              <option value="">Proje yok</option>
              {projects.data?.items
                .filter((project) => !project.isArchived && project.status !== 'Cancelled')
                .map((project) => (
                  <option key={project.id} value={project.id}>
                    {project.code} · {project.name}
                  </option>
                ))}
            </Select>

            <Input
              type="date"
              label="Gider Tarihi *"
              {...register('expenseDate', { required: 'Gider tarihi zorunludur.' })}
              error={errors.expenseDate?.message}
            />
          </CardBody>
        </Card>

        <Card className="mb-4">
          <CardHeader title="Tutar ve Açıklama" />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Input
              label="Tutar *"
              inputMode="decimal"
              autoComplete="off"
              placeholder="100000.00"
              hint="Nokta ile ondalık ayırın; binlik ayırıcı kullanmayın."
              {...register('amount', { validate: validateAmountInput })}
              error={errors.amount?.message}
            />

            <Input
              label="Para Birimi"
              value="TRY"
              disabled
              readOnly
              hint="Bu sürümde tüm giderler TRY para birimindedir."
            />

            <Textarea
              label="Açıklama *"
              rows={3}
              className="md:col-span-2"
              {...register('description', {
                required: 'Açıklama zorunludur.',
                maxLength: { value: 500, message: 'Açıklama en fazla 500 karakter olabilir.' },
              })}
              error={errors.description?.message}
            />
          </CardBody>

          <FormActions cancelHref={cancelHref} busy={busy} />
        </Card>
      </form>
    </section>
  );
}
