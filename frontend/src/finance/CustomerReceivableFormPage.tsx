import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useMemo, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams } from 'react-router-dom';

import { listParties } from '../parties/partiesApi';
import { listProjects } from '../projects/projectsApi';
import Button from '../ui/Button';
import { Card, CardBody, CardFooter, CardHeader } from '../ui/Card';
import { Input, Select, Textarea } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { RECEIVABLE_NATURE_NOTE } from './customerFinanceCopy';
import {
  createCustomerReceivable,
  getCustomerReceivable,
  updateCustomerReceivable,
  type CustomerReceivableWriteRequest,
} from './customerReceivablesApi';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { parseAmountInput, validateAmountInput } from './money';

interface ReceivableFormValues {
  customerPartyId: string;
  projectId: string;
  receivableDate: string;
  dueDate: string;
  description: string;
  amount: string;
}

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

function toRequest(values: ReceivableFormValues): CustomerReceivableWriteRequest {
  const amount = parseAmountInput(values.amount);

  if (!amount.ok) {
    throw new Error(amount.message);
  }

  return {
    customerPartyId: values.customerPartyId,
    projectId: values.projectId === '' ? null : values.projectId,
    receivableDate: values.receivableDate,
    dueDate: values.dueDate === '' ? null : values.dueDate,
    description: values.description.trim(),
    amount: amount.value,
    currency: 'TRY',
  };
}

export default function CustomerReceivableFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['customer-receivable', id],
    queryFn: () => getCustomerReceivable(id!),
    enabled: isEdit,
  });
  const customers = useQuery({
    queryKey: ['parties', { role: 'Customer', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Customer', pageSize: 200 }),
  });
  const projects = useQuery({
    queryKey: ['projects', { pageSize: 200, includeArchived: false }],
    queryFn: () => listProjects({ pageSize: 200, includeArchived: false }),
  });

  // Only active Customer-role parties can carry a receivable; the server enforces
  // the same rule, so this list is a convenience, not the guard.
  const customerOptions = useMemo(
    () =>
      (customers.data?.items ?? [])
        .filter((party) => !party.isArchived && party.roles.includes('Customer'))
        .sort((left, right) => left.displayName.localeCompare(right.displayName, 'tr')),
    [customers.data?.items],
  );
  const projectOptions = useMemo(
    () => (projects.data?.items ?? []).filter((project) => !project.isArchived),
    [projects.data?.items],
  );

  const {
    register,
    handleSubmit,
    reset,
    getValues,
    formState: { errors, isSubmitting },
  } = useForm<ReceivableFormValues>({
    defaultValues: {
      customerPartyId: '',
      projectId: '',
      receivableDate: todayIsoDate(),
      dueDate: '',
      description: '',
      amount: '',
    },
  });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({
      customerPartyId: existing.data.customerPartyId,
      projectId: existing.data.projectId ?? '',
      receivableDate: existing.data.receivableDate,
      dueDate: existing.data.dueDate ?? '',
      description: existing.data.description,
      amount: String(existing.data.amount),
    });
  }, [existing.data, reset]);

  const save = useMutation({
    mutationFn: (values: ReceivableFormValues) => {
      const request = toRequest(values);

      return isEdit ? updateCustomerReceivable(id, request) : createCustomerReceivable(request);
    },
    onSuccess: async (receivable) => {
      await queryClient.invalidateQueries({ queryKey: ['customer-receivables'] });
      await queryClient.invalidateQueries({ queryKey: ['customer-receivable', receivable.id] });
      navigate(`/customer-receivables/${receivable.id}`);
    },
    onError: (error: unknown) => setFormError(toFinanceErrorMessage(error)),
  });

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Müşteri alacağı yükleniyor…" rows={5} />;
  }

  if (isEdit && existing.isError) {
    return (
      <Alert tone="danger" title="Alacak yüklenemedi">
        {toFinanceErrorMessage(existing.error)}
      </Alert>
    );
  }

  if (isEdit && existing.data?.status !== 'Draft') {
    return (
      <Alert tone="danger" title="Alacak düzenlenemez">
        Yalnızca taslak alacak kayıtları düzenlenebilir.
      </Alert>
    );
  }

  /** Mirrors the server rule so the reader is told before the round trip, not after. */
  function validateDueDate(raw: string): true | string {
    if (raw === '') {
      return true;
    }

    const receivableDate = getValues('receivableDate');

    return receivableDate === '' || raw >= receivableDate
      ? true
      : 'Vade tarihi, alacak tarihinden önce olamaz.';
  }

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Alacağı Düzenle' : 'Yeni Alacak Kaydı'}
        description={
          isEdit
            ? 'Taslak müşteri alacağını güncelleyin.'
            : 'Bir müşteri için operasyonel alacak kaydı oluşturun.'
        }
      />

      <Alert tone="info" className="mb-4">
        {RECEIVABLE_NATURE_NOTE}
      </Alert>

      {formError !== null && (
        <Alert tone="danger" className="mb-4" title="Alacak kaydedilemedi">
          {formError}
        </Alert>
      )}
      {(customers.isError || projects.isError) && (
        <Alert tone="danger" className="mb-4" title="Form verileri yüklenemedi">
          {toFinanceErrorMessage(customers.error ?? projects.error)}
        </Alert>
      )}

      <form
        noValidate
        onSubmit={(event) => {
          setFormError(null);
          void handleSubmit((values) => save.mutateAsync(values).catch(() => undefined))(event);
        }}
      >
        <Card className="mb-4">
          <CardHeader
            title="Alacak Bilgileri"
            description="Alacağın müşterisini, projesini ve tarihlerini seçin."
          />
          <CardBody className="grid gap-4 sm:grid-cols-2">
            <Select
              label="Müşteri"
              hint="Yalnızca Müşteri rolündeki aktif cariler listelenir."
              error={errors.customerPartyId?.message}
              {...register('customerPartyId', { required: 'Müşteri zorunludur.' })}
            >
              <option value="">Müşteri seçin</option>
              {customerOptions.map((party) => (
                <option key={party.id} value={party.id}>
                  {party.displayName}
                </option>
              ))}
            </Select>
            <Select
              label="Proje"
              hint="İsteğe bağlıdır. Yalnızca arşivlenmemiş projeler listelenir."
              error={errors.projectId?.message}
              {...register('projectId')}
            >
              <option value="">Proje seçilmedi</option>
              {projectOptions.map((project) => (
                <option key={project.id} value={project.id}>
                  {project.code} · {project.name}
                </option>
              ))}
            </Select>
            <Input
              type="date"
              label="Alacak Tarihi"
              error={errors.receivableDate?.message}
              {...register('receivableDate', { required: 'Alacak tarihi zorunludur.' })}
            />
            <Input
              type="date"
              label="Vade Tarihi"
              hint="İsteğe bağlıdır ve alacak tarihinden önce olamaz."
              error={errors.dueDate?.message}
              {...register('dueDate', { validate: validateDueDate })}
            />
          </CardBody>
        </Card>

        <Card>
          <CardHeader title="Tutar ve Açıklama" />
          <CardBody className="grid gap-4 sm:grid-cols-2">
            <Input
              label="Tutar"
              inputMode="decimal"
              autoComplete="off"
              placeholder="100000.00"
              error={errors.amount?.message}
              {...register('amount', { validate: validateAmountInput })}
            />
            <Input label="Para Birimi" value="TRY" readOnly aria-readonly="true" />
            <Textarea
              label="Açıklama"
              className="sm:col-span-2"
              rows={3}
              error={errors.description?.message}
              {...register('description', {
                required: 'Açıklama zorunludur.',
                maxLength: { value: 500, message: 'Açıklama en fazla 500 karakter olabilir.' },
              })}
            />
          </CardBody>
          <CardFooter className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <Button
              variant="outline"
              onClick={() =>
                navigate(isEdit ? `/customer-receivables/${id}` : '/customer-receivables')
              }
              disabled={save.isPending}
            >
              İptal
            </Button>
            {/* Disabled while a save is in flight: the second click of a double
                click would otherwise create a second receivable. */}
            <Button type="submit" variant="primary" disabled={isSubmitting || save.isPending}>
              {save.isPending ? 'Kaydediliyor…' : 'Kaydet'}
            </Button>
          </CardFooter>
        </Card>
      </form>
    </section>
  );
}
