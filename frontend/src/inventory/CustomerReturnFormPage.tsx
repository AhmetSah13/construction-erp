import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Trash2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import Button from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input, Select, Textarea } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { useCancelHref } from '../app/backTarget';
import FormActions from '../ui/FormActions';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import {
  createCustomerReturn,
  getCustomerReturn,
  updateCustomerReturn,
  type CustomerReturnWriteRequest,
} from './customerReturnsApi';
import { getMaterialSale, listMaterialSales, type MaterialSaleLine } from './materialSalesApi';

interface LineForm {
  readonly key: string;
  materialSaleLineId: string;
  quantity: string;
}

interface FormState {
  materialSaleId: string;
  returnDate: string;
  note: string;
  lines: LineForm[];
}

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

function emptyLine(): LineForm {
  return { key: crypto.randomUUID(), materialSaleLineId: '', quantity: '' };
}

function initialState(presetSaleId: string): FormState {
  return {
    materialSaleId: presetSaleId,
    returnDate: todayIsoDate(),
    note: '',
    lines: [emptyLine()],
  };
}

function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(form: FormState): CustomerReturnWriteRequest {
  return {
    materialSaleId: form.materialSaleId,
    returnDate: form.returnDate,
    note: orNull(form.note),
    lines: form.lines
      .filter((line) => line.materialSaleLineId !== '')
      .map((line) => ({
        materialSaleLineId: line.materialSaleLineId,
        quantity: Number(line.quantity),
      })),
  };
}

/** Lines a picker may offer: not yet used by another row in this form, or already this row's own selection. */
function availableLinesFor(
  sourceLines: readonly MaterialSaleLine[],
  lines: readonly LineForm[],
  currentKey: string,
): readonly MaterialSaleLine[] {
  const usedElsewhere = new Set(
    lines.filter((line) => line.key !== currentKey).map((line) => line.materialSaleLineId),
  );

  return sourceLines.filter(
    (line) => !usedElsewhere.has(line.id) && line.remainingReturnableQuantity > 0,
  );
}

export default function CustomerReturnFormPage() {
  const { id } = useParams<{ id: string }>();
  const [searchParams] = useSearchParams();
  const presetSaleId = searchParams.get('materialSaleId') ?? '';
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  // "İptal" lands where the back link above the title lands: the record the
  // reader came from, or the list this form belongs to.
  const cancelHref = useCancelHref('/inventory/customer-returns');
  const queryClient = useQueryClient();
  const [form, setForm] = useState<FormState>(() => initialState(presetSaleId));
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['customer-return', id],
    queryFn: () => getCustomerReturn(id!),
    enabled: isEdit,
  });

  const postedSales = useQuery({
    queryKey: ['material-sales', { status: 'Posted', pageSize: 200 }],
    queryFn: () => listMaterialSales({ status: 'Posted', pageSize: 200 }),
    enabled: !isEdit,
  });

  const sourceSale = useQuery({
    queryKey: ['material-sale', form.materialSaleId],
    queryFn: () => getMaterialSale(form.materialSaleId),
    enabled: form.materialSaleId !== '',
  });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    const data = existing.data;
    const nextForm: FormState = {
      materialSaleId: data.materialSaleId,
      returnDate: data.returnDate,
      note: data.note ?? '',
      lines: data.lines.map((line) => ({
        key: line.id,
        materialSaleLineId: line.materialSaleLineId,
        quantity: String(line.quantity),
      })),
    };

    queueMicrotask(() => setForm(nextForm));
  }, [existing.data]);

  const save = useMutation({
    mutationFn: () =>
      isEdit ? updateCustomerReturn(id!, toRequest(form)) : createCustomerReturn(toRequest(form)),
    onSuccess: async (customerReturn) => {
      await queryClient.invalidateQueries({ queryKey: ['customer-returns'] });
      await queryClient.invalidateQueries({ queryKey: ['customer-return', customerReturn.id] });
      await queryClient.invalidateQueries({
        queryKey: ['material-sale', customerReturn.materialSaleId],
      });
      navigate(`/inventory/customer-returns/${customerReturn.id}`);
    },
    onError: (error: unknown) => setFormError(toMessage(error)),
  });

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Müşteri iadesi yükleniyor..." rows={6} />;
  }

  if (isEdit && existing.isError) {
    return <PageError title="Müşteri iadesi yüklenemedi">{toMessage(existing.error)}</PageError>;
  }

  if (isEdit && existing.data?.status !== 'Draft') {
    return (
      <PageError title="Düzenleme kapalı">
        Yalnızca taslak müşteri iadeleri düzenlenebilir.
      </PageError>
    );
  }

  const sourceLines = sourceSale.data?.lines ?? [];
  const saleReady = form.materialSaleId !== '' && sourceSale.isSuccess;
  const selectorsPending =
    (!isEdit && postedSales.isPending) || (form.materialSaleId !== '' && sourceSale.isPending);
  const selectorsUnavailable =
    (!isEdit && postedSales.isError) ||
    sourceSale.isError ||
    (!isEdit && postedSales.data?.items.length === 0);

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Müşteri İadesini Düzenle' : 'Yeni Müşteri İadesi'}
        description="Kesinleşmiş bir malzeme satışı seçin; ürün, fiyat ve maliyet satırlardan otomatik gelir, yalnızca miktar girilir."
      />

      {selectorsPending && <LoadingBlock label="Malzeme satışları yükleniyor..." rows={2} />}
      {!isEdit && postedSales.isError && (
        <Alert tone="danger" className="mb-4" title="Malzeme satışları yüklenemedi">
          {toMessage(postedSales.error)}
        </Alert>
      )}
      {sourceSale.isError && (
        <Alert tone="danger" className="mb-4" title="Malzeme satışı yüklenemedi">
          {toMessage(sourceSale.error)}
        </Alert>
      )}
      {!isEdit && postedSales.isSuccess && postedSales.data.items.length === 0 && (
        <Alert tone="warning" className="mb-4" title="Kesinleşmiş malzeme satışı bulunamadı">
          Müşteri iadesi oluşturmak için önce bir malzeme satışını kesinleştirin.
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
          <CardHeader title="Belge Bilgileri" />
          <CardBody className="grid gap-4 md:grid-cols-2">
            {isEdit ? (
              <Input
                label="Malzeme Satışı"
                value={
                  existing.data === undefined
                    ? '…'
                    : `${existing.data.saleNumber} · ${existing.data.customerName}`
                }
                readOnly
                aria-readonly="true"
              />
            ) : (
              <Select
                label="Malzeme Satışı *"
                value={form.materialSaleId}
                onChange={(event) =>
                  setForm({ ...form, materialSaleId: event.target.value, lines: [emptyLine()] })
                }
              >
                <option value="">Kesinleşmiş malzeme satışı seçin</option>
                {(postedSales.data?.items ?? []).map((sale) => (
                  <option key={sale.id} value={sale.id}>
                    {sale.saleNumber} · {sale.customerName}
                  </option>
                ))}
              </Select>
            )}

            <Input
              type="date"
              label="İade Tarihi *"
              value={form.returnDate}
              onChange={(event) => setForm({ ...form, returnDate: event.target.value })}
            />

            <Textarea
              label="Açıklama"
              className="md:col-span-2"
              value={form.note}
              onChange={(event) => setForm({ ...form, note: event.target.value })}
            />
          </CardBody>
        </Card>

        {form.materialSaleId === '' ? (
          <Alert tone="info">Satırları düzenlemek için önce bir malzeme satışı seçin.</Alert>
        ) : (
          <Card>
            <CardHeader
              title="Satırlar"
              description="Ürün, fiyat ve birim maliyet kaynak satış satırından gelir; yalnızca miktar girilir."
            />
            <CardBody className="space-y-4">
              {!saleReady && sourceSale.isPending && (
                <LoadingBlock label="Satış satırları yükleniyor..." rows={2} />
              )}

              {saleReady &&
                form.lines.map((line, index) => {
                  const options = availableLinesFor(sourceLines, form.lines, line.key);
                  const selected = sourceLines.find((item) => item.id === line.materialSaleLineId);

                  return (
                    <div
                      key={line.key}
                      className="grid gap-3 rounded-md border border-border p-3 md:grid-cols-4"
                    >
                      <Select
                        label="Satış Satırı *"
                        className="md:col-span-2"
                        value={line.materialSaleLineId}
                        onChange={(event) =>
                          updateLine(index, { materialSaleLineId: event.target.value })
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

              {saleReady && (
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
              submitDisabled={!saleReady || selectorsUnavailable}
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
