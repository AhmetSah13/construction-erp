import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Trash2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { formatTry } from '../finance/money';
import Button from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input, Select, Textarea } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { useCancelHref } from '../app/backTarget';
import FormActions from '../ui/FormActions';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import { getGoodsReceipt, listGoodsReceipts, type GoodsReceiptLine } from './goodsReceiptsApi';
import {
  createSupplierReturn,
  getSupplierReturn,
  updateSupplierReturn,
  type SupplierReturnWriteRequest,
} from './supplierReturnsApi';

interface LineForm {
  readonly key: string;
  goodsReceiptLineId: string;
  quantity: string;
}

interface FormState {
  goodsReceiptId: string;
  returnDate: string;
  externalReference: string;
  note: string;
  lines: LineForm[];
}

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

function emptyLine(): LineForm {
  return { key: crypto.randomUUID(), goodsReceiptLineId: '', quantity: '' };
}

function initialState(presetGoodsReceiptId: string): FormState {
  return {
    goodsReceiptId: presetGoodsReceiptId,
    returnDate: todayIsoDate(),
    externalReference: '',
    note: '',
    lines: [emptyLine()],
  };
}

function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(form: FormState): SupplierReturnWriteRequest {
  return {
    goodsReceiptId: form.goodsReceiptId,
    returnDate: form.returnDate,
    externalReference: orNull(form.externalReference),
    note: orNull(form.note),
    lines: form.lines
      .filter((line) => line.goodsReceiptLineId !== '')
      .map((line) => ({
        goodsReceiptLineId: line.goodsReceiptLineId,
        quantity: Number(line.quantity),
      })),
  };
}

/** Lines a picker may offer: not yet used by another row in this form, or already this row's own selection. */
function availableLinesFor(
  sourceLines: readonly GoodsReceiptLine[],
  lines: readonly LineForm[],
  currentKey: string,
): readonly GoodsReceiptLine[] {
  const usedElsewhere = new Set(
    lines.filter((line) => line.key !== currentKey).map((line) => line.goodsReceiptLineId),
  );

  return sourceLines.filter(
    (line) => !usedElsewhere.has(line.id) && line.remainingReturnableQuantity > 0,
  );
}

export default function SupplierReturnFormPage() {
  const { id } = useParams<{ id: string }>();
  const [searchParams] = useSearchParams();
  const presetGoodsReceiptId = searchParams.get('goodsReceiptId') ?? '';
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  // "İptal" lands where the back link above the title lands: the record the
  // reader came from, or the list this form belongs to.
  const cancelHref = useCancelHref('/inventory/supplier-returns');
  const queryClient = useQueryClient();
  const [form, setForm] = useState<FormState>(() => initialState(presetGoodsReceiptId));
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['supplier-return', id],
    queryFn: () => getSupplierReturn(id!),
    enabled: isEdit,
  });

  const postedReceipts = useQuery({
    queryKey: ['goods-receipts', { status: 'Posted', pageSize: 200 }],
    queryFn: () => listGoodsReceipts({ status: 'Posted', pageSize: 200 }),
    enabled: !isEdit,
  });

  const sourceReceipt = useQuery({
    queryKey: ['goods-receipt', form.goodsReceiptId],
    queryFn: () => getGoodsReceipt(form.goodsReceiptId),
    enabled: form.goodsReceiptId !== '',
  });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    const data = existing.data;
    const nextForm: FormState = {
      goodsReceiptId: data.goodsReceiptId,
      returnDate: data.returnDate,
      externalReference: data.externalReference ?? '',
      note: data.note ?? '',
      lines: data.lines.map((line) => ({
        key: line.id,
        goodsReceiptLineId: line.goodsReceiptLineId,
        quantity: String(line.quantity),
      })),
    };

    queueMicrotask(() => setForm(nextForm));
  }, [existing.data]);

  const save = useMutation({
    mutationFn: () =>
      isEdit ? updateSupplierReturn(id!, toRequest(form)) : createSupplierReturn(toRequest(form)),
    onSuccess: async (supplierReturn) => {
      await queryClient.invalidateQueries({ queryKey: ['supplier-returns'] });
      await queryClient.invalidateQueries({ queryKey: ['supplier-return', supplierReturn.id] });
      await queryClient.invalidateQueries({
        queryKey: ['goods-receipt', supplierReturn.goodsReceiptId],
      });
      navigate(`/inventory/supplier-returns/${supplierReturn.id}`);
    },
    onError: (error: unknown) => setFormError(toMessage(error)),
  });

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Tedarikçi iadesi yükleniyor..." rows={6} />;
  }

  if (isEdit && existing.isError) {
    return <PageError title="Tedarikçi iadesi yüklenemedi">{toMessage(existing.error)}</PageError>;
  }

  if (isEdit && existing.data?.status !== 'Draft') {
    return (
      <PageError title="Düzenleme kapalı">
        Yalnızca taslak tedarikçi iadeleri düzenlenebilir.
      </PageError>
    );
  }

  const sourceLines = sourceReceipt.data?.lines ?? [];
  const receiptReady = form.goodsReceiptId !== '' && sourceReceipt.isSuccess;
  const selectorsPending =
    (!isEdit && postedReceipts.isPending) ||
    (form.goodsReceiptId !== '' && sourceReceipt.isPending);
  const selectorsUnavailable =
    (!isEdit && postedReceipts.isError) ||
    sourceReceipt.isError ||
    (!isEdit && postedReceipts.data?.items.length === 0);

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Tedarikçi İadesini Düzenle' : 'Yeni Tedarikçi İadesi'}
        description="Depodan tedarikçiye geri gönderdiğiniz malzemeleri kaydedin. Önce hangi mal girişinden geldiklerini seçin; ürün ve fiyat oradan gelir, siz yalnızca miktarı girersiniz."
      />

      {selectorsPending && <LoadingBlock label="Mal girişleri yükleniyor..." rows={2} />}
      {!isEdit && postedReceipts.isError && (
        <Alert tone="danger" className="mb-4" title="Mal girişleri yüklenemedi">
          {toMessage(postedReceipts.error)}
        </Alert>
      )}
      {sourceReceipt.isError && (
        <Alert tone="danger" className="mb-4" title="Mal girişi yüklenemedi">
          {toMessage(sourceReceipt.error)}
        </Alert>
      )}
      {!isEdit && postedReceipts.isSuccess && postedReceipts.data.items.length === 0 && (
        <Alert tone="warning" className="mb-4" title="Kesinleşmiş mal girişi bulunamadı">
          Tedarikçi iadesi oluşturmak için önce bir mal girişini kesinleştirin.
        </Alert>
      )}

      <form
        noValidate
        onSubmit={(event) => {
          event.preventDefault();
          setFormError(null);
          save.mutate();
        }}
      >
        {formError !== null && (
          <Alert tone="danger" className="mb-4" title="Kayıt başarısız">
            {formError}
          </Alert>
        )}

        <Card className="mb-4">
          <CardHeader
            title="Hangi alıştan iade ediliyor"
            description="İade her zaman kesinleşmiş bir mal girişine bağlıdır."
          />
          <CardBody className="grid gap-4 md:grid-cols-2">
            {isEdit ? (
              <Input
                label="Mal Girişi"
                value={
                  existing.data === undefined
                    ? '…'
                    : `${existing.data.goodsReceiptNumber} · ${existing.data.supplierDisplayName}`
                }
                readOnly
                aria-readonly="true"
              />
            ) : (
              <Select
                label="Mal Girişi *"
                hint="Malzemenin geldiği kesinleşmiş mal girişini seçin."
                value={form.goodsReceiptId}
                onChange={(event) =>
                  setForm({
                    ...form,
                    goodsReceiptId: event.target.value,
                    lines: [emptyLine()],
                  })
                }
              >
                <option value="">Kesinleşmiş mal girişi seçin</option>
                {(postedReceipts.data?.items ?? []).map((receipt) => (
                  <option key={receipt.id} value={receipt.id}>
                    {receipt.receiptNumber} · {receipt.supplierDisplayName} ·{' '}
                    {formatTry(receipt.totalAmount)}
                  </option>
                ))}
              </Select>
            )}

            <Input
              type="date"
              label="İade Tarihi *"
              hint="Malzemenin depodan çıktığı tarih."
              value={form.returnDate}
              onChange={(event) => setForm({ ...form, returnDate: event.target.value })}
            />

            <Input
              label="Referans"
              hint="Varsa tedarikçinin iade irsaliye numarası."
              value={form.externalReference}
              onChange={(event) => setForm({ ...form, externalReference: event.target.value })}
            />

            <Textarea
              label="Açıklama"
              className="md:col-span-2"
              value={form.note}
              onChange={(event) => setForm({ ...form, note: event.target.value })}
            />
          </CardBody>
        </Card>

        {form.goodsReceiptId === '' ? (
          <Alert tone="info">Satırları düzenlemek için önce bir mal girişi seçin.</Alert>
        ) : (
          <Card>
            <CardHeader
              title="Geri Gönderilen Malzemeler"
              description="Ürün, birim ve fiyat seçtiğiniz mal girişinden gelir; yalnızca miktarı girin."
            />
            <CardBody className="space-y-4">
              {!receiptReady && sourceReceipt.isPending && (
                <LoadingBlock label="Mal girişi satırları yükleniyor..." rows={2} />
              )}

              {receiptReady &&
                form.lines.map((line, index) => {
                  const options = availableLinesFor(sourceLines, form.lines, line.key);
                  const selected = sourceLines.find((item) => item.id === line.goodsReceiptLineId);

                  return (
                    <div
                      key={line.key}
                      className="grid gap-3 rounded-md border border-border p-3 md:grid-cols-4"
                    >
                      <Select
                        label="Mal Girişi Satırı *"
                        className="md:col-span-2"
                        value={line.goodsReceiptLineId}
                        onChange={(event) =>
                          updateLine(index, { goodsReceiptLineId: event.target.value })
                        }
                      >
                        <option value="">Satır seçin</option>
                        {options.map((option) => (
                          <option key={option.id} value={option.id}>
                            {option.productCode} - {option.productName} · Kalan:{' '}
                            {option.remainingReturnableQuantity} {option.unitOfMeasureCode}
                          </option>
                        ))}
                      </Select>

                      <Input
                        label="Miktar *"
                        type="number"
                        min="0.000001"
                        step="0.000001"
                        max={selected?.remainingReturnableQuantity}
                        hint={
                          selected === undefined
                            ? undefined
                            : `Kalan iade edilebilir miktar: ${selected.remainingReturnableQuantity} ${selected.unitOfMeasureCode}`
                        }
                        value={line.quantity}
                        onChange={(event) => updateLine(index, { quantity: event.target.value })}
                      />

                      <div className="flex items-end justify-end">
                        <Button
                          type="button"
                          variant="ghost"
                          disabled={form.lines.length === 1}
                          onClick={() =>
                            setForm({
                              ...form,
                              lines: form.lines.filter((item) => item.key !== line.key),
                            })
                          }
                        >
                          <Trash2 className="size-4" aria-hidden="true" />
                          Sil
                        </Button>
                      </div>
                    </div>
                  );
                })}

              {receiptReady && (
                <Button
                  type="button"
                  variant="outline"
                  onClick={() => setForm({ ...form, lines: [...form.lines, emptyLine()] })}
                >
                  <Plus className="size-4" aria-hidden="true" />
                  Satır Ekle
                </Button>
              )}
            </CardBody>
            <FormActions
              cancelHref={cancelHref}
              busy={save.isPending}
              submitDisabled={!receiptReady || selectorsUnavailable}
              sticky
            />
          </Card>
        )}
      </form>
    </section>
  );

  function updateLine(index: number, patch: Partial<LineForm>): void {
    setForm({
      ...form,
      lines: form.lines.map((line, lineIndex) =>
        lineIndex === index ? { ...line, ...patch } : line,
      ),
    });
  }
}
