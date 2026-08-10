import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useMemo, useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';

import { listGoodsReceipts } from '../inventory/goodsReceiptsApi';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input, Select, Textarea } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { useCancelHref } from '../app/backTarget';
import FormActions from '../ui/FormActions';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import { getExpense, getExpenseSettlementSummary, listExpenses, type Expense } from './expensesApi';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { FINANCIAL_ACCOUNT_TYPE_LABELS, listFinancialAccounts } from './financialAccountsApi';
import { formatTry, parseAmountInput, validateAmountInput } from './money';
import {
  getOpeningEntry,
  getOpeningEntrySettlementSummary,
  OPENING_ENTRY_TYPE_LABELS,
} from './openingEntriesApi';
import { SUPPLIER_OPENING_SETTLEMENT_NOTE } from './openingEntryCopy';
import {
  createSupplierPayment,
  getSupplierPayment,
  updateSupplierPayment,
  type SupplierPaymentWriteRequest,
} from './supplierPaymentsApi';

interface PaymentFormValues {
  expenseId: string;
  financialAccountId: string;
  paymentDate: string;
  description: string;
  amount: string;
}

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

/**
 * A payment settles exactly one payable source. `openingEntryId` is set only when
 * the form was opened from an opening entry, and the two fields are mutually
 * exclusive in the request — never both, never neither.
 */
function toRequest(
  values: PaymentFormValues,
  supplierPartyId: string,
  openingEntryId: string | null,
): SupplierPaymentWriteRequest {
  const amount = parseAmountInput(values.amount);
  if (!amount.ok) throw new Error(amount.message);
  return {
    expenseId: openingEntryId === null ? values.expenseId : null,
    supplierOpeningEntryId: openingEntryId,
    supplierPartyId,
    financialAccountId: values.financialAccountId,
    paymentDate: values.paymentDate,
    description: values.description.trim() === '' ? null : values.description.trim(),
    amount: amount.value,
    currency: 'TRY',
  };
}

function payable(expense: Expense): boolean {
  return expense.status === 'Posted' && expense.reversalOfExpenseId === null;
}

export default function SupplierPaymentFormPage() {
  const { id } = useParams<{ id: string }>();
  const [searchParams] = useSearchParams();
  const presetExpenseId = searchParams.get('expenseId') ?? '';
  const presetOpeningEntryId = searchParams.get('openingEntryId') ?? '';
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  // "İptal" lands where the back link above the title lands: the record the
  // reader came from, or the list this form belongs to.
  const cancelHref = useCancelHref('/payments');
  const queryClient = useQueryClient();
  const [formError, setFormError] = useState<string | null>(null);
  const [selectedExpenseId, setSelectedExpenseId] = useState(presetExpenseId);

  const existing = useQuery({
    queryKey: ['payment', id],
    queryFn: () => getSupplierPayment(id!),
    enabled: isEdit,
  });

  // The target is fixed for the lifetime of the form: opening mode when the URL
  // named an opening entry, or when the draft being edited already targets one.
  const openingEntryId = isEdit
    ? (existing.data?.supplierOpeningEntryId ?? '')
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

  const postedExpenses = useQuery({
    queryKey: ['expenses', { status: 'Posted', pageSize: 200 }],
    queryFn: () => listExpenses({ status: 'Posted', pageSize: 200 }),
    enabled: !opening,
  });

  /**
   * The purchases the reader can pay.
   *
   * `GET /api/expenses` is scoped to manually entered expenses, so before UX-02
   * this form could not offer a goods receipt at all: the only way to pay for
   * delivered materials was to find the receipt first and follow its "Ödeme
   * Kaydet" button, which left "Tedarikçi Ödemeleri → Yeni Ödeme" a dead end for
   * the one thing purchasing does most. A posted receipt carries its own
   * `expenseId`, which is the same authoritative payable id the request needs,
   * so the two sources merge into one list without any new backend contract.
   */
  const postedReceipts = useQuery({
    queryKey: ['goods-receipts', { status: 'Posted', pageSize: 200 }],
    queryFn: () => listGoodsReceipts({ status: 'Posted', pageSize: 200 }),
    enabled: !opening && !isEdit,
  });
  const effectiveExpenseId = opening
    ? ''
    : isEdit
      ? (existing.data?.expenseId ?? '')
      : selectedExpenseId;
  const selectedExpenseQuery = useQuery({
    queryKey: ['expense', effectiveExpenseId],
    queryFn: () => getExpense(effectiveExpenseId),
    enabled: effectiveExpenseId !== '',
  });
  const settlement = useQuery({
    queryKey: ['expense-settlement', effectiveExpenseId],
    queryFn: () => getExpenseSettlementSummary(effectiveExpenseId),
    enabled: effectiveExpenseId !== '',
    staleTime: 0,
  });
  const accounts = useQuery({
    queryKey: ['financial-accounts', { pageSize: 200, includeArchived: false }],
    queryFn: () => listFinancialAccounts({ pageSize: 200, includeArchived: false }),
  });

  /**
   * The two kinds of payable, each already worded the way the reader thinks of
   * it: a delivery from a supplier, or an expense somebody typed in. Both are
   * carried by the same authoritative expense id, which is what the request
   * sends — the grouping is presentation only.
   */
  const payableOptions = useMemo(() => {
    const receipts = (postedReceipts.data?.items ?? [])
      .filter((receipt) => receipt.expenseId !== null)
      .map((receipt) => ({
        id: receipt.expenseId!,
        label: `${receipt.supplierDisplayName} · ${receipt.receiptDate} · ${formatTry(receipt.totalAmount)}`,
      }));

    const manual = (postedExpenses.data?.items ?? []).filter(payable).map((expense) => ({
      id: expense.id,
      label: `${expense.supplierDisplayName ?? 'Tedarikçi'} · ${expense.expenseDate} · ${formatTry(expense.amount)}`,
    }));

    // A payable opened straight from its own record (a goods receipt's "Ödeme
    // Kaydet"), or the one a draft already targets, is always offered even when
    // neither list above happens to contain it — the URL already named it, so
    // dropping it would leave the form pointing at nothing. Which group it joins
    // is read from its own `sourceType`, never guessed.
    const selected = selectedExpenseQuery.data;

    if (
      selected !== undefined &&
      payable(selected) &&
      !receipts.some((item) => item.id === selected.id) &&
      !manual.some((item) => item.id === selected.id)
    ) {
      const entry = {
        id: selected.id,
        label: `${selected.supplierDisplayName ?? 'Tedarikçi'} · ${selected.expenseDate} · ${formatTry(selected.amount)}`,
      };

      if (selected.sourceType === 'Manual') {
        manual.unshift(entry);
      } else {
        receipts.unshift(entry);
      }
    }

    return { receipts, manual };
  }, [postedExpenses.data?.items, postedReceipts.data?.items, selectedExpenseQuery.data]);

  const {
    register,
    handleSubmit,
    reset,
    setValue,
    formState: { errors, isSubmitting },
  } = useForm<PaymentFormValues>({
    defaultValues: {
      expenseId: presetExpenseId,
      financialAccountId: '',
      paymentDate: todayIsoDate(),
      description: '',
      amount: '',
    },
  });

  useEffect(() => {
    if (existing.data === undefined) return;
    reset({
      expenseId: existing.data.expenseId ?? '',
      financialAccountId: existing.data.financialAccountId,
      paymentDate: existing.data.paymentDate,
      description: existing.data.description ?? '',
      amount: String(existing.data.amount),
    });
  }, [existing.data, reset]);

  useEffect(() => {
    if (!isEdit && presetExpenseId !== '' && selectedExpenseQuery.isSuccess) {
      setValue('expenseId', presetExpenseId);
    }
  }, [isEdit, presetExpenseId, selectedExpenseQuery.isSuccess, setValue]);

  const save = useMutation({
    mutationFn: (values: PaymentFormValues) => {
      let supplierPartyId: string;

      if (opening) {
        const entry = openingEntry.data;

        if (
          entry === undefined ||
          entry.type !== 'SupplierPayable' ||
          entry.status !== 'Posted' ||
          entry.reversalOfOpeningEntryId !== null ||
          entry.partyId === null
        ) {
          throw new Error(
            'Geçerli, kesinleşmiş ve ters çevrilmemiş bir Tedarikçi Açılış Borcu kaydı seçin.',
          );
        }

        supplierPartyId = entry.partyId;
      } else {
        const expense = selectedExpenseQuery.data;

        if (expense === undefined || expense.id !== values.expenseId || !payable(expense)) {
          throw new Error('Geçerli, kesinleşmiş ve ters çevrilmemiş bir gider seçin.');
        }

        supplierPartyId = expense.supplierPartyId;
      }

      const request = toRequest(values, supplierPartyId, opening ? openingEntryId : null);
      return isEdit ? updateSupplierPayment(id, request) : createSupplierPayment(request);
    },
    onSuccess: async (payment) => {
      await queryClient.invalidateQueries({ queryKey: ['payments'] });
      await queryClient.invalidateQueries({ queryKey: ['payment', payment.id] });
      if (payment.expenseId !== null) {
        await queryClient.invalidateQueries({
          queryKey: ['expense-settlement', payment.expenseId],
        });
      }
      if (payment.supplierOpeningEntryId !== null) {
        await queryClient.invalidateQueries({
          queryKey: ['opening-entry-settlement', payment.supplierOpeningEntryId],
        });
      }
      navigate(`/payments/${payment.id}`);
    },
    onError: (error: unknown) => setFormError(toFinanceErrorMessage(error)),
  });

  if (isEdit && existing.isPending) return <LoadingBlock label="Ödeme yükleniyor…" rows={5} />;
  if (isEdit && existing.isError)
    return <PageError title="Ödeme yüklenemedi">{toFinanceErrorMessage(existing.error)}</PageError>;
  if (isEdit && existing.data?.status !== 'Draft') {
    return (
      <PageError title="Ödeme düzenlenemez">Yalnızca taslak ödemeler düzenlenebilir.</PageError>
    );
  }

  const activeAccounts = accounts.data?.items.filter((account) => !account.isArchived) ?? [];
  const selectedExpense = selectedExpenseQuery.data;

  // Guidance, not enforcement: the remaining amount can change between this
  // render and the POST, so the server stays the authority on overpayment.
  const remaining = opening
    ? openingSettlement.data?.remainingAmount
    : settlement.data?.remainingAmount;

  function validatePaymentAmount(raw: string): true | string {
    const shape = validateAmountInput(raw);
    if (shape !== true) return shape;
    const parsed = parseAmountInput(raw);
    if (parsed.ok && remaining !== undefined && parsed.value > remaining) {
      return `Tutar kalan borcu aşamaz (${formatTry(remaining)}).`;
    }
    return true;
  }

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Ödemeyi Düzenle' : 'Yeni Ödeme'}
        description={
          isEdit
            ? 'Taslak tedarikçi ödemesini güncelleyin.'
            : opening
              ? 'Kesinleşmiş bir Tedarikçi Açılış Borcu için ödeme oluşturun.'
              : 'Hangi alışın ödemesi olduğunu, hangi kasa veya bankadan çıktığını ve tutarı girin.'
        }
      />

      {opening && (
        <Alert tone="info" className="mb-4" title="Açılış borcu ödemesi">
          {SUPPLIER_OPENING_SETTLEMENT_NOTE}
        </Alert>
      )}

      {formError !== null && (
        <Alert tone="danger" className="mb-4" title="Ödeme kaydedilemedi">
          {formError}
        </Alert>
      )}
      {(postedExpenses.isError ||
        postedReceipts.isError ||
        accounts.isError ||
        selectedExpenseQuery.isError ||
        settlement.isError ||
        openingEntry.isError ||
        openingSettlement.isError) && (
        <Alert tone="danger" className="mb-4" title="Form verileri yüklenemedi">
          {toFinanceErrorMessage(
            postedExpenses.error ??
              postedReceipts.error ??
              accounts.error ??
              selectedExpenseQuery.error ??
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
            title="Ödeme Bilgileri"
            description="Ödemenin hangi borcu kapattığını, hangi hesaptan çıktığını ve tarihini seçin."
          />
          <CardBody className="grid gap-4 sm:grid-cols-2">
            {opening ? (
              // The target is fixed and authoritative; it is displayed, never
              // re-picked, so the opening id in the URL is what gets submitted.
              <Input
                label="Ödenecek Açılış Kaydı"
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
                label="Ödenecek borç *"
                hint="Hangi alışın ödemesi olduğunu seçin. Yalnızca kesinleşmiş kayıtlar ödenebilir."
                error={errors.expenseId?.message}
                disabled={isEdit}
                {...register('expenseId', {
                  required: 'Ödenecek borcu seçin.',
                  onChange: (event) => setSelectedExpenseId(event.target.value as string),
                })}
              >
                <option value="">Ödenecek borcu seçin</option>

                {payableOptions.receipts.length > 0 && (
                  <optgroup label="Mal girişleri">
                    {payableOptions.receipts.map((option) => (
                      <option key={option.id} value={option.id}>
                        {option.label}
                      </option>
                    ))}
                  </optgroup>
                )}

                {payableOptions.manual.length > 0 && (
                  <optgroup label="Elle girilen giderler">
                    {payableOptions.manual.map((option) => (
                      <option key={option.id} value={option.id}>
                        {option.label}
                      </option>
                    ))}
                  </optgroup>
                )}
              </Select>
            )}
            <Select
              label="Ödemenin çıktığı hesap *"
              hint="Parayı hangi kasadan veya banka hesabından ödediğinizi seçin."
              error={errors.financialAccountId?.message}
              {...register('financialAccountId', { required: 'Ödemenin çıktığı hesabı seçin.' })}
            >
              <option value="">Hesap seçin</option>
              {activeAccounts.map((account) => (
                <option key={account.id} value={account.id}>
                  {account.code} · {account.name} ({FINANCIAL_ACCOUNT_TYPE_LABELS[account.type]})
                </option>
              ))}
            </Select>
            <Input
              type="date"
              label="Ödeme Tarihi *"
              error={errors.paymentDate?.message}
              {...register('paymentDate', { required: 'Ödeme tarihi zorunludur.' })}
            />
          </CardBody>
        </Card>

        {opening && openingEntry.data !== undefined && (
          <Card className="mb-4">
            <CardHeader
              title="Açılış Borcu Özeti"
              description="Tutarlar sunucunun güncel settlement-summary yanıtından gelir."
            />
            <CardBody>
              <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Tedarikçi</dt>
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
                      : formatTry(openingSettlement.data.postedPaymentAmount)}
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
            </CardBody>
          </Card>
        )}

        {!opening && selectedExpense !== undefined && (
          <Card className="mb-4">
            <CardHeader
              title="Ödenecek borcun durumu"
              description="Tutarlar sunucudan gelir ve her ödemeden sonra güncellenir."
            />
            <CardBody>
              <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Tedarikçi</dt>
                  <dd className="mt-1 text-sm">
                    <Link
                      className="text-accent-700 hover:underline"
                      to={`/parties/${selectedExpense.supplierPartyId}`}
                    >
                      {selectedExpense.supplierDisplayName ?? selectedExpense.supplierPartyId}
                    </Link>
                  </dd>
                </div>
                {/* Which purchase this is, read from the authoritative source id
                    rather than from the expense's description text. */}
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Kaynak</dt>
                  <dd className="mt-1 text-sm">
                    {selectedExpense.sourceType === 'PurchaseReceipt' &&
                    selectedExpense.sourceDocumentId !== null ? (
                      <Link
                        className="text-accent-700 hover:underline"
                        to={`/inventory/goods-receipts/${selectedExpense.sourceDocumentId}`}
                      >
                        Mal girişi
                      </Link>
                    ) : (
                      'Elle girilen gider'
                    )}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Borç Tutarı</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums">
                    {settlement.data === undefined ? '—' : formatTry(settlement.data.expenseAmount)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Ödenen Tutar</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums">
                    {settlement.data === undefined
                      ? '—'
                      : formatTry(settlement.data.postedPaymentAmount)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-neutral-500">Kalan Borç</dt>
                  <dd className="mt-1 font-mono text-base font-semibold tabular-nums">
                    {settlement.data === undefined
                      ? '—'
                      : formatTry(settlement.data.remainingAmount)}
                  </dd>
                </div>
              </dl>
            </CardBody>
          </Card>
        )}

        <Card>
          <CardHeader title="Tutar ve Açıklama" />
          <CardBody className="grid gap-4 sm:grid-cols-2">
            <Input
              label="Tutar *"
              hint="Kalan borçtan fazlasını ödeyemezsiniz."
              inputMode="decimal"
              autoComplete="off"
              placeholder="40000.00"
              error={errors.amount?.message}
              {...register('amount', { validate: validatePaymentAmount })}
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
          <FormActions
            cancelHref={cancelHref}
            busy={save.isPending}
            submitDisabled={isSubmitting}
            sticky
          />
        </Card>
      </form>
    </section>
  );
}
