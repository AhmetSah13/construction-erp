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
import {
  getOpeningEntry,
  getOpeningEntrySettlementSummary,
  OPENING_ENTRY_TYPE_LABELS,
} from './openingEntriesApi';
import { CUSTOMER_OPENING_SETTLEMENT_NOTE } from './openingEntryCopy';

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

/**
 * A collection settles exactly one receivable source. `openingEntryId` is set
 * only when the form was opened from an opening entry, and the two fields are
 * mutually exclusive in the request — never both, never neither.
 */
function toRequest(
  values: CollectionFormValues,
  customerPartyId: string,
  openingEntryId: string | null,
): CustomerCollectionWriteRequest {
  const amount = parseAmountInput(values.amount);

  if (!amount.ok) {
    throw new Error(amount.message);
  }

  return {
    customerReceivableId: openingEntryId === null ? values.customerReceivableId : null,
    customerOpeningEntryId: openingEntryId,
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
  const presetOpeningEntryId = searchParams.get('openingEntryId') ?? '';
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

  // The target is fixed for the lifetime of the form: opening mode when the URL
  // named an opening entry, or when the draft being edited already targets one.
  const openingEntryId = isEdit
    ? (existing.data?.customerOpeningEntryId ?? '')
    : presetOpeningEntryId;
  const opening = openingEntryId !== '';

  const openingEntry = useQuery({
    queryKey: ['opening-entry', openingEntryId],
    queryFn: () => getOpeningEntry(openingEntryId),
    enabled: opening,
  });
  const openingSettlement = useQuery({
    queryKey: ['opening-entry-settlement', openingEntryId],
    queryFn: () => getOpeningEntrySettlementSummary(openingEntryId),
    enabled: opening,
    staleTime: 0,
  });

  const postedReceivables = useQuery({
    queryKey: ['customer-receivables', { status: 'Posted', pageSize: 200 }],
    queryFn: () => listCustomerReceivables({ status: 'Posted', pageSize: 200 }),
    enabled: !opening,
  });
  const effectiveReceivableId = opening
    ? ''
    : isEdit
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
      customerReceivableId: existing.data.customerReceivableId ?? '',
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
      let customerPartyId: string;

      if (opening) {
        const entry = openingEntry.data;

        if (
          entry === undefined ||
          entry.type !== 'CustomerReceivable' ||
          entry.status !== 'Posted' ||
          entry.reversalOfOpeningEntryId !== null ||
          entry.partyId === null
        ) {
          throw new Error(
            'Geçerli, kesinleşmiş ve ters çevrilmemiş bir Müşteri Açılış Alacağı kaydı seçin.',
          );
        }

        customerPartyId = entry.partyId;
      } else {
        const receivable = selectedReceivableQuery.data;

        if (
          receivable === undefined ||
          receivable.id !== values.customerReceivableId ||
          !isCollectible(receivable)
        ) {
          throw new Error('Geçerli, kesinleşmiş ve ters çevrilmemiş bir müşteri alacağı seçin.');
        }

        customerPartyId = receivable.customerPartyId;
      }

      const request = toRequest(values, customerPartyId, opening ? openingEntryId : null);

      return isEdit ? updateCustomerCollection(id, request) : createCustomerCollection(request);
    },
    onSuccess: async (collection) => {
      await queryClient.invalidateQueries({ queryKey: ['customer-collections'] });
      await queryClient.invalidateQueries({ queryKey: ['customer-collection', collection.id] });
      if (collection.customerReceivableId !== null) {
        await queryClient.invalidateQueries({
          queryKey: ['receivable-settlement', collection.customerReceivableId],
        });
      }
      if (collection.customerOpeningEntryId !== null) {
        await queryClient.invalidateQueries({
          queryKey: ['opening-entry-settlement', collection.customerOpeningEntryId],
        });
      }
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
  const remaining = opening
    ? openingSettlement.data?.remainingAmount
    : settlement.data?.remainingAmount;

  function validateCollectionAmount(raw: string): true | string {
    const shape = validateAmountInput(raw);

    if (shape !== true) {
      return shape;
    }

    const parsed = parseAmountInput(raw);

    if (parsed.ok && remaining !== undefined && parsed.value > remaining) {
      return `Tahsilat tutarı kalan alacağı aşamaz (${formatTry(remaining)}).`;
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
            : opening
              ? 'Kesinleşmiş bir Müşteri Açılış Alacağı için tahsilat oluşturun.'
              : 'Kesinleşmiş bir müşteri alacağı için tahsilat oluşturun.'
        }
      />

      {opening && (
        <Alert tone="info" className="mb-4" title="Açılış alacağı tahsilatı">
          {CUSTOMER_OPENING_SETTLEMENT_NOTE}
        </Alert>
      )}

      {formError !== null && (
        <Alert tone="danger" className="mb-4" title="Tahsilat kaydedilemedi">
          {formError}
        </Alert>
      )}
      {(postedReceivables.isError ||
        accounts.isError ||
        selectedReceivableQuery.isError ||
        settlement.isError ||
        openingEntry.isError ||
        openingSettlement.isError) && (
        <Alert tone="danger" className="mb-4" title="Form verileri yüklenemedi">
          {toFinanceErrorMessage(
            postedReceivables.error ??
              accounts.error ??
              selectedReceivableQuery.error ??
              settlement.error ??
              openingEntry.error ??
              openingSettlement.error,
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
            {opening ? (
              // The target is fixed and authoritative; it is displayed, never
              // re-picked, so the opening id in the URL is what gets submitted.
              <Input
                label="Tahsil Edilecek Açılış Kaydı"
                value={
                  openingEntry.data === undefined
                    ? '…'
                    : `${openingEntry.data.openingNumber} · ${OPENING_ENTRY_TYPE_LABELS[openingEntry.data.type]}`
                }
                readOnly
                aria-readonly="true"
              />
            ) : (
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
            )}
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

        {opening && openingEntry.data !== undefined && (
          <Card className="mb-4">
            <CardHeader
              title="Açılış Alacağı Özeti"
              description="Tutarlar sunucunun güncel settlement-summary yanıtından gelir."
            />
            <CardBody>
              <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Müşteri</dt>
                  <dd className="mt-1 text-sm">
                    {openingEntry.data.partyDisplayName ?? openingEntry.data.partyId}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Açılış Tutarı</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums">
                    {openingSettlement.data === undefined
                      ? '—'
                      : formatTry(openingSettlement.data.openingAmount)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Kapatılan Tutar</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums">
                    {openingSettlement.data === undefined
                      ? '—'
                      : formatTry(openingSettlement.data.postedCollectionAmount)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Kalan Tutar</dt>
                  <dd className="mt-1 font-mono text-base font-semibold tabular-nums">
                    {openingSettlement.data === undefined
                      ? '—'
                      : formatTry(openingSettlement.data.remainingAmount)}
                  </dd>
                </div>
              </dl>

              {openingSettlement.data !== undefined &&
                openingSettlement.data.remainingAmount > 0 && (
                  <Button
                    variant="outline"
                    size="sm"
                    className="mt-3"
                    onClick={() =>
                      setValue('amount', String(openingSettlement.data.remainingAmount))
                    }
                  >
                    Kalan tutarı kullan
                  </Button>
                )}
            </CardBody>
          </Card>
        )}

        {!opening && selectedReceivable !== undefined && (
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
