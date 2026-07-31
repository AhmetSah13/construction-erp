import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useMemo, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';

import Button from '../ui/Button';
import { Card, CardBody, CardFooter, CardHeader } from '../ui/Card';
import { Input, Select, Textarea } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  createCustomerCollection,
  getCustomerCollection,
  updateCustomerCollection,
  type CustomerCollectionWriteRequest,
} from './customerCollectionsApi';
import {
  getCustomerReceivable,
  getReceivableSettlementSummary,
  isCollectible,
  listCustomerReceivables,
} from './customerReceivablesApi';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { FINANCIAL_ACCOUNT_TYPE_LABELS, listFinancialAccounts } from './financialAccountsApi';
import { formatTry, parseAmountInput, validateAmountInput } from './money';

interface CollectionFormValues {
  customerReceivableId: string;
  financialAccountId: string;
  collectionDate: string;
  description: string;
  amount: string;
}

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

function toRequest(
  values: CollectionFormValues,
  customerPartyId: string,
): CustomerCollectionWriteRequest {
  const amount = parseAmountInput(values.amount);

  if (!amount.ok) {
    throw new Error(amount.message);
  }

  return {
    customerReceivableId: values.customerReceivableId,
    customerPartyId,
    financialAccountId: values.financialAccountId,
    collectionDate: values.collectionDate,
    description: values.description.trim() === '' ? null : values.description.trim(),
    amount: amount.value,
    currency: 'TRY',
  };
}

export default function CustomerCollectionFormPage() {
  const { id } = useParams<{ id: string }>();
  const [searchParams] = useSearchParams();
  const presetReceivableId = searchParams.get('receivableId') ?? '';
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [formError, setFormError] = useState<string | null>(null);
  const [selectedReceivableId, setSelectedReceivableId] = useState(presetReceivableId);

  const existing = useQuery({
    queryKey: ['customer-collection', id],
    queryFn: () => getCustomerCollection(id!),
    enabled: isEdit,
  });
  const postedReceivables = useQuery({
    queryKey: ['customer-receivables', { status: 'Posted', pageSize: 200 }],
    queryFn: () => listCustomerReceivables({ status: 'Posted', pageSize: 200 }),
  });
  const effectiveReceivableId = isEdit
    ? (existing.data?.customerReceivableId ?? '')
    : selectedReceivableId;
  const selectedReceivableQuery = useQuery({
    queryKey: ['customer-receivable', effectiveReceivableId],
    queryFn: () => getCustomerReceivable(effectiveReceivableId),
    enabled: effectiveReceivableId !== '',
  });
  const settlement = useQuery({
    queryKey: ['receivable-settlement', effectiveReceivableId],
    queryFn: () => getReceivableSettlementSummary(effectiveReceivableId),
    enabled: effectiveReceivableId !== '',
    staleTime: 0,
  });
  const accounts = useQuery({
    queryKey: ['financial-accounts', { pageSize: 200, includeArchived: false }],
    queryFn: () => listFinancialAccounts({ pageSize: 200, includeArchived: false }),
  });

  // Only posted, non-reversed receivables can be collected. A receivable reached
  // through the detail page's "Tahsilat Kaydet" may sit outside the first 200,
  // so it is folded in explicitly rather than silently missing from the list.
  const receivableOptions = useMemo(() => {
    const options = (postedReceivables.data?.items ?? []).filter(isCollectible);
    const selected = selectedReceivableQuery.data;

    return selected !== undefined &&
      isCollectible(selected) &&
      !options.some((item) => item.id === selected.id)
      ? [selected, ...options]
      : options;
  }, [postedReceivables.data?.items, selectedReceivableQuery.data]);

  const {
    register,
    handleSubmit,
    reset,
    setValue,
    formState: { errors, isSubmitting },
  } = useForm<CollectionFormValues>({
    defaultValues: {
      customerReceivableId: presetReceivableId,
      financialAccountId: '',
      collectionDate: todayIsoDate(),
      description: '',
      amount: '',
    },
  });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({
      customerReceivableId: existing.data.customerReceivableId,
      financialAccountId: existing.data.financialAccountId,
      collectionDate: existing.data.collectionDate,
      description: existing.data.description ?? '',
      amount: String(existing.data.amount),
    });
  }, [existing.data, reset]);

  useEffect(() => {
    if (!isEdit && presetReceivableId !== '' && selectedReceivableQuery.isSuccess) {
      setValue('customerReceivableId', presetReceivableId);
    }
  }, [isEdit, presetReceivableId, selectedReceivableQuery.isSuccess, setValue]);

  const save = useMutation({
    mutationFn: (values: CollectionFormValues) => {
      const receivable = selectedReceivableQuery.data;

      if (
        receivable === undefined ||
        receivable.id !== values.customerReceivableId ||
        !isCollectible(receivable)
      ) {
        throw new Error('Geçerli, kesinleşmiş ve ters çevrilmemiş bir müşteri alacağı seçin.');
      }

      const request = toRequest(values, receivable.customerPartyId);

      return isEdit ? updateCustomerCollection(id, request) : createCustomerCollection(request);
    },
    onSuccess: async (collection) => {
      await queryClient.invalidateQueries({ queryKey: ['customer-collections'] });
      await queryClient.invalidateQueries({ queryKey: ['customer-collection', collection.id] });
      await queryClient.invalidateQueries({
        queryKey: ['receivable-settlement', collection.customerReceivableId],
      });
      navigate(`/customer-collections/${collection.id}`);
    },
    onError: (error: unknown) => setFormError(toFinanceErrorMessage(error)),
  });

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Tahsilat yükleniyor…" rows={5} />;
  }

  if (isEdit && existing.isError) {
    return (
      <Alert tone="danger" title="Tahsilat yüklenemedi">
        {toFinanceErrorMessage(existing.error)}
      </Alert>
    );
  }

  if (isEdit && existing.data?.status !== 'Draft') {
    return (
      <Alert tone="danger" title="Tahsilat düzenlenemez">
        Yalnızca taslak tahsilatlar düzenlenebilir.
      </Alert>
    );
  }

  const activeAccounts = accounts.data?.items.filter((account) => !account.isArchived) ?? [];
  const selectedReceivable = selectedReceivableQuery.data;

  /**
   * Guidance, not enforcement: the remaining amount can change between this
   * render and the POST, so the server stays the authority on overcollection.
   */
  function validateCollectionAmount(raw: string): true | string {
    const shape = validateAmountInput(raw);

    if (shape !== true) {
      return shape;
    }

    const parsed = parseAmountInput(raw);

    if (
      parsed.ok &&
      settlement.data !== undefined &&
      parsed.value > settlement.data.remainingAmount
    ) {
      return `Tahsilat tutarı kalan alacağı aşamaz (${formatTry(settlement.data.remainingAmount)}).`;
    }

    return true;
  }

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Tahsilatı Düzenle' : 'Yeni Tahsilat'}
        description={
          isEdit
            ? 'Taslak müşteri tahsilatını güncelleyin.'
            : 'Kesinleşmiş bir müşteri alacağı için tahsilat oluşturun.'
        }
      />

      {formError !== null && (
        <Alert tone="danger" className="mb-4" title="Tahsilat kaydedilemedi">
          {formError}
        </Alert>
      )}
      {(postedReceivables.isError ||
        accounts.isError ||
        selectedReceivableQuery.isError ||
        settlement.isError) && (
        <Alert tone="danger" className="mb-4" title="Form verileri yüklenemedi">
          {toFinanceErrorMessage(
            postedReceivables.error ??
              accounts.error ??
              selectedReceivableQuery.error ??
              settlement.error,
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
            title="Tahsilat Bilgileri"
            description="Tahsilatın bağlı olduğu alacağı, hesabı ve tarihi seçin."
          />
          <CardBody className="grid gap-4 sm:grid-cols-2">
            <Select
              label="Müşteri Alacağı"
              hint="Yalnızca kesinleşmiş ve ters çevrilmemiş alacaklar listelenir."
              error={errors.customerReceivableId?.message}
              disabled={isEdit}
              {...register('customerReceivableId', {
                required: 'Müşteri alacağı zorunludur.',
                onChange: (event) => setSelectedReceivableId(event.target.value as string),
              })}
            >
              <option value="">Kesinleşmiş alacak seçin</option>
              {receivableOptions.map((receivable) => (
                <option key={receivable.id} value={receivable.id}>
                  {receivable.receivableNumber} · {receivable.customerDisplayName ?? 'Müşteri'} ·{' '}
                  {formatTry(receivable.amount)}
                </option>
              ))}
            </Select>
            <Select
              label="Finansal Hesap"
              hint="Yalnızca aktif Kasa ve Banka hesapları listelenir."
              error={errors.financialAccountId?.message}
              {...register('financialAccountId', { required: 'Finansal hesap zorunludur.' })}
            >
              <option value="">Aktif hesap seçin</option>
              {activeAccounts.map((account) => (
                <option key={account.id} value={account.id}>
                  {account.code} · {account.name} ({FINANCIAL_ACCOUNT_TYPE_LABELS[account.type]})
                </option>
              ))}
            </Select>
            <Input
              type="date"
              label="Tahsilat Tarihi"
              error={errors.collectionDate?.message}
              {...register('collectionDate', { required: 'Tahsilat tarihi zorunludur.' })}
            />
          </CardBody>
        </Card>

        {selectedReceivable !== undefined && (
          <Card className="mb-4">
            <CardHeader
              title="Alacak ve Müşteri Özeti"
              description="Tutarlar sunucunun güncel settlement-summary yanıtından gelir."
            />
            <CardBody>
              <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Müşteri</dt>
                  <dd className="mt-1 text-sm">
                    {selectedReceivable.customerDisplayName ?? selectedReceivable.customerPartyId}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Alacak Tutarı</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums">
                    {settlement.data === undefined
                      ? '—'
                      : formatTry(settlement.data.receivableAmount)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Tahsil Edilen</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums">
                    {settlement.data === undefined
                      ? '—'
                      : formatTry(settlement.data.postedCollectionAmount)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Kalan Alacak</dt>
                  <dd className="mt-1 font-mono text-base font-semibold tabular-nums">
                    {settlement.data === undefined
                      ? '—'
                      : formatTry(settlement.data.remainingAmount)}
                  </dd>
                </div>
              </dl>

              {settlement.data !== undefined && settlement.data.remainingAmount > 0 && (
                <Button
                  variant="outline"
                  size="sm"
                  className="mt-3"
                  onClick={() => setValue('amount', String(settlement.data.remainingAmount))}
                >
                  Kalan tutarı kullan
                </Button>
              )}
            </CardBody>
          </Card>
        )}

        <Card>
          <CardHeader title="Tutar ve Açıklama" />
          <CardBody className="grid gap-4 sm:grid-cols-2">
            <Input
              label="Tutar"
              inputMode="decimal"
              autoComplete="off"
              placeholder="40000.00"
              error={errors.amount?.message}
              {...register('amount', { validate: validateCollectionAmount })}
            />
            <Input label="Para Birimi" value="TRY" readOnly aria-readonly="true" />
            <Textarea
              label="Açıklama"
              className="sm:col-span-2"
              rows={3}
              error={errors.description?.message}
              {...register('description', {
                maxLength: { value: 500, message: 'Açıklama en fazla 500 karakter olabilir.' },
              })}
            />
          </CardBody>
          <CardFooter className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <Button
              variant="outline"
              onClick={() =>
                navigate(isEdit ? `/customer-collections/${id}` : '/customer-collections')
              }
              disabled={save.isPending}
            >
              İptal
            </Button>
            {/* Disabled while a save is in flight so a double click cannot create
                two collections against the same receivable. */}
            <Button type="submit" variant="primary" disabled={isSubmitting || save.isPending}>
              {save.isPending ? 'Kaydediliyor…' : 'Kaydet'}
            </Button>
          </CardFooter>
        </Card>
      </form>
    </section>
  );
}
