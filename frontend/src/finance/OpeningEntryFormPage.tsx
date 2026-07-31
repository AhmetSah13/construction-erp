import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useMemo, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';

import { listParties } from '../parties/partiesApi';
import { listProjects } from '../projects/projectsApi';
import Button from '../ui/Button';
import { Card, CardBody, CardFooter, CardHeader } from '../ui/Card';
import { Input, Select, Textarea } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { mergeAssignableExpenseParties, expensePartyOptionLabel } from './expenseAssignableParties';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { FINANCIAL_ACCOUNT_TYPE_LABELS, listFinancialAccounts } from './financialAccountsApi';
import {
  parseAmountInput,
  parseSignedAmountInput,
  validateAmountInput,
  validateSignedAmountInput,
} from './money';
import {
  createOpeningEntry,
  getOpeningEntry,
  updateOpeningEntry,
  OPENING_ENTRY_TYPE_LABELS,
  OPENING_ENTRY_TYPES,
  type OpeningEntryType,
  type OpeningEntryWriteRequest,
} from './openingEntriesApi';
import {
  NEGATIVE_ACCOUNT_OPENING_HINT,
  OPENING_NATURE_NOTE,
  OPENING_REPLACEMENT_NOTE,
} from './openingEntryCopy';

interface OpeningFormValues {
  type: OpeningEntryType;
  partyId: string;
  financialAccountId: string;
  projectId: string;
  openingDate: string;
  description: string;
  amount: string;
}

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

function isAccountOpening(type: OpeningEntryType): boolean {
  return type === 'FinancialAccountBalance';
}

/**
 * Builds the request for the selected type only.
 *
 * The fields that do not belong to the chosen type are sent as `null` rather
 * than as whatever the user typed before switching: the exactly-one-target rule
 * is enforced by the server and the database, and a stale identifier would be a
 * confusing 400 at best and the wrong target at worst.
 */
function toRequest(values: OpeningFormValues): OpeningEntryWriteRequest {
  const account = isAccountOpening(values.type);
  const amount = account ? parseSignedAmountInput(values.amount) : parseAmountInput(values.amount);

  if (!amount.ok) {
    throw new Error(amount.message);
  }

  return {
    type: values.type,
    partyId: account ? null : values.partyId,
    financialAccountId: account ? values.financialAccountId : null,
    projectId: account || values.projectId === '' ? null : values.projectId,
    openingDate: values.openingDate,
    description: values.description.trim(),
    amount: amount.value,
    currency: 'TRY',
  };
}

export default function OpeningEntryFormPage() {
  const { id } = useParams<{ id: string }>();
  const [searchParams] = useSearchParams();
  const replaceId = searchParams.get('replaceId') ?? '';
  const isEdit = id !== undefined;
  const isReplacement = !isEdit && replaceId !== '';
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['opening-entry', id],
    queryFn: () => getOpeningEntry(id!),
    enabled: isEdit,
  });
  // The reversed entry a replacement is based on. It is read for convenience
  // only: the save below always creates a new draft and never touches it.
  const replaced = useQuery({
    queryKey: ['opening-entry', replaceId],
    queryFn: () => getOpeningEntry(replaceId),
    enabled: isReplacement,
  });

  const suppliers = useQuery({
    queryKey: ['parties', { role: 'Supplier', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Supplier', pageSize: 200 }),
  });
  const subcontractors = useQuery({
    queryKey: ['parties', { role: 'Subcontractor', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Subcontractor', pageSize: 200 }),
  });
  const customers = useQuery({
    queryKey: ['parties', { role: 'Customer', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Customer', pageSize: 200 }),
  });
  const accounts = useQuery({
    queryKey: ['financial-accounts', { pageSize: 200, includeArchived: false }],
    queryFn: () => listFinancialAccounts({ pageSize: 200, includeArchived: false }),
  });
  const projects = useQuery({
    queryKey: ['projects', { pageSize: 200 }],
    queryFn: () => listProjects({ pageSize: 200 }),
  });

  const {
    register,
    handleSubmit,
    reset,
    setValue,
    watch,
    formState: { errors, isSubmitting },
  } = useForm<OpeningFormValues>({
    defaultValues: {
      type: 'SupplierPayable',
      partyId: '',
      financialAccountId: '',
      projectId: '',
      openingDate: todayIsoDate(),
      description: '',
      amount: '',
    },
  });

  const type = watch('type');
  const account = isAccountOpening(type);

  useEffect(() => {
    const source = existing.data ?? replaced.data;

    if (source === undefined) {
      return;
    }

    reset({
      type: source.type,
      partyId: source.partyId ?? '',
      financialAccountId: source.financialAccountId ?? '',
      projectId: source.projectId ?? '',
      openingDate: source.openingDate,
      // A replacement starts from the reversed entry's wording but is a new record.
      description: source.description,
      amount: String(source.amount),
    });
  }, [existing.data, replaced.data, reset]);

  /**
   * Clears the target fields the newly chosen type does not use.
   *
   * Without this a supplier chosen before switching to "Kasa / Banka" would stay
   * in the form state and be submitted as a hidden, stale identifier.
   */
  function handleTypeChange(next: OpeningEntryType): void {
    if (isAccountOpening(next)) {
      setValue('partyId', '');
      setValue('projectId', '');
    } else {
      setValue('financialAccountId', '');
    }

    setFormError(null);
  }

  const partyOptions = useMemo(() => {
    if (type === 'SupplierPayable') {
      return mergeAssignableExpenseParties(suppliers.data?.items, subcontractors.data?.items);
    }

    return (customers.data?.items ?? [])
      .filter((party) => !party.isArchived)
      .toSorted((left, right) => left.displayName.localeCompare(right.displayName, 'tr'));
  }, [type, suppliers.data?.items, subcontractors.data?.items, customers.data?.items]);

  const save = useMutation({
    mutationFn: (values: OpeningFormValues) => {
      const request = toRequest(values);

      return isEdit ? updateOpeningEntry(id, request) : createOpeningEntry(request);
    },
    onSuccess: async (entry) => {
      await queryClient.invalidateQueries({ queryKey: ['opening-entries'] });
      await queryClient.invalidateQueries({ queryKey: ['opening-entry', entry.id] });
      await queryClient.invalidateQueries({ queryKey: ['financial-account-summary'] });
      navigate(`/opening-entries/${entry.id}`);
    },
    onError: (error: unknown) => setFormError(toFinanceErrorMessage(error)),
  });

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Açılış kaydı yükleniyor…" rows={5} />;
  }

  if (isEdit && existing.isError) {
    return (
      <Alert tone="danger" title="Açılış kaydı yüklenemedi">
        {toFinanceErrorMessage(existing.error)}
      </Alert>
    );
  }

  if (isEdit && existing.data?.status !== 'Draft') {
    return (
      <Alert tone="danger" title="Açılış kaydı düzenlenemez">
        Yalnızca taslak açılış kayıtları düzenlenebilir. Kesinleşmiş bir kaydı değiştirmek için önce
        ters çevirin, ardından yenisiyle değiştirin.
      </Alert>
    );
  }

  const activeAccounts = accounts.data?.items.filter((item) => !item.isArchived) ?? [];
  const partyLabel = type === 'SupplierPayable' ? 'Tedarikçi / Taşeron' : 'Müşteri';

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Açılış Kaydını Düzenle' : 'Yeni Açılış Kaydı'}
        description={
          isEdit
            ? 'Taslak açılış kaydını güncelleyin.'
            : 'Sisteme geçmeden önce var olan bir borç, alacak veya hesap tutarını kaydedin.'
        }
      />

      <Alert tone="info" className="mb-4">
        {OPENING_NATURE_NOTE}
      </Alert>

      {isReplacement && (
        <Alert tone="warning" className="mb-4" title="Yenisiyle Değiştir">
          {OPENING_REPLACEMENT_NOTE}
        </Alert>
      )}

      {formError !== null && (
        <Alert tone="danger" className="mb-4" title="Açılış kaydı kaydedilemedi">
          {formError}
        </Alert>
      )}
      {(suppliers.isError ||
        subcontractors.isError ||
        customers.isError ||
        accounts.isError ||
        projects.isError) && (
        <Alert tone="danger" className="mb-4" title="Form verileri yüklenemedi">
          {toFinanceErrorMessage(
            suppliers.error ??
              subcontractors.error ??
              customers.error ??
              accounts.error ??
              projects.error,
          )}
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
            title="Açılış Türü"
            description="Tür, hangi hedef alanlarının doldurulacağını belirler."
          />
          <CardBody>
            <Select
              label="Açılış Türü *"
              className="sm:max-w-md"
              hint="Tür değiştirildiğinde ilgisiz hedef alanları temizlenir."
              error={errors.type?.message}
              disabled={isEdit}
              {...register('type', {
                required: 'Açılış türü zorunludur.',
                onChange: (event) => handleTypeChange(event.target.value as OpeningEntryType),
              })}
            >
              {OPENING_ENTRY_TYPES.map((value) => (
                <option key={value} value={value}>
                  {OPENING_ENTRY_TYPE_LABELS[value]}
                </option>
              ))}
            </Select>
          </CardBody>
        </Card>

        <Card className="mb-4">
          <CardHeader
            title="Hedef"
            description={
              account
                ? 'Kasa / Banka açılışları bir cariye veya projeye bağlanmaz.'
                : 'Açılış tutarının ait olduğu cariyi seçin. Proje isteğe bağlıdır.'
            }
          />
          <CardBody className="grid gap-4 sm:grid-cols-2">
            {account ? (
              <Select
                label="Finansal Hesap *"
                hint="Yalnızca aktif Kasa ve Banka hesapları listelenir."
                error={errors.financialAccountId?.message}
                {...register('financialAccountId', {
                  validate: (value) =>
                    !isAccountOpening(type) || value !== '' || 'Finansal hesap zorunludur.',
                })}
              >
                <option value="">Aktif hesap seçin</option>
                {activeAccounts.map((item) => (
                  <option key={item.id} value={item.id}>
                    {item.code} · {item.name} ({FINANCIAL_ACCOUNT_TYPE_LABELS[item.type]})
                  </option>
                ))}
              </Select>
            ) : (
              <>
                <Select
                  label={`${partyLabel} *`}
                  hint={
                    type === 'SupplierPayable'
                      ? 'Yalnızca aktif Tedarikçi ve Taşeron rolündeki cariler listelenir.'
                      : 'Yalnızca aktif Müşteri rolündeki cariler listelenir.'
                  }
                  error={errors.partyId?.message}
                  {...register('partyId', {
                    validate: (value) =>
                      isAccountOpening(type) || value !== '' || `${partyLabel} zorunludur.`,
                  })}
                >
                  <option value="">Cari seçin</option>
                  {partyOptions.map((party) => (
                    <option key={party.id} value={party.id}>
                      {expensePartyOptionLabel(party)}
                    </option>
                  ))}
                </Select>
                <Select label="Proje" hint="İsteğe bağlı." {...register('projectId')}>
                  <option value="">Proje seçilmedi</option>
                  {projects.data?.items.map((project) => (
                    <option key={project.id} value={project.id}>
                      {project.code} · {project.name}
                    </option>
                  ))}
                </Select>
              </>
            )}
          </CardBody>
        </Card>

        <Card>
          <CardHeader title="Tutar ve Tarih" />
          <CardBody className="grid gap-4 sm:grid-cols-2">
            <Input
              type="date"
              label="Açılış Tarihi *"
              error={errors.openingDate?.message}
              {...register('openingDate', { required: 'Açılış tarihi zorunludur.' })}
            />
            <Input
              label="Tutar *"
              inputMode={account ? 'text' : 'decimal'}
              autoComplete="off"
              placeholder={account ? '50000 veya -25000' : '100000.00'}
              hint={account ? NEGATIVE_ACCOUNT_OPENING_HINT : undefined}
              error={errors.amount?.message}
              {...register('amount', {
                validate: (value) =>
                  isAccountOpening(type)
                    ? validateSignedAmountInput(value)
                    : validateAmountInput(value),
              })}
            />
            <Input label="Para Birimi" value="TRY" readOnly aria-readonly="true" />
            <Textarea
              label="Açıklama *"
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
              onClick={() => navigate(isEdit ? `/opening-entries/${id}` : '/opening-entries')}
              disabled={save.isPending}
            >
              İptal
            </Button>
            {/* Disabled while a save is in flight so a double click cannot create
                two opening entries for the same position. */}
            <Button type="submit" variant="primary" disabled={isSubmitting || save.isPending}>
              {save.isPending ? 'Kaydediliyor…' : 'Kaydet'}
            </Button>
          </CardFooter>
        </Card>
      </form>
    </section>
  );
}
