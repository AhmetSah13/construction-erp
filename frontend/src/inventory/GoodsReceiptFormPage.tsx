import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Trash2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { listParties } from '../parties/partiesApi';
import Button from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input, Select, Textarea } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { useCancelHref } from '../app/backTarget';
import FormActions from '../ui/FormActions';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import {
  createGoodsReceipt,
  getGoodsReceipt,
  updateGoodsReceipt,
  type GoodsReceiptWriteRequest,
} from './goodsReceiptsApi';
import { listProducts } from './productsApi';
import { listWarehouses } from './warehousesApi';

interface LineForm {
  readonly key: string;
  productId: string;
  quantity: string;
  unitPrice: string;
}

interface FormState {
  supplierPartyId: string;
  warehouseId: string;
  receiptDate: string;
  externalInvoiceNumber: string;
  externalDispatchNumber: string;
  externalOrderReference: string;
  note: string;
  lines: LineForm[];
}

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

function emptyLine(): LineForm {
  return { key: crypto.randomUUID(), productId: '', quantity: '1', unitPrice: '' };
}

function initialState(): FormState {
  return {
    supplierPartyId: '',
    warehouseId: '',
    receiptDate: todayIsoDate(),
    externalInvoiceNumber: '',
    externalDispatchNumber: '',
    externalOrderReference: '',
    note: '',
    lines: [emptyLine()],
  };
}

function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(form: FormState): GoodsReceiptWriteRequest {
  return {
    supplierPartyId: form.supplierPartyId,
    warehouseId: form.warehouseId,
    receiptDate: form.receiptDate,
    currency: 'TRY',
    externalInvoiceNumber: orNull(form.externalInvoiceNumber),
    externalDispatchNumber: orNull(form.externalDispatchNumber),
    externalOrderReference: orNull(form.externalOrderReference),
    note: orNull(form.note),
    lines: form.lines.map((line) => ({
      productId: line.productId,
      quantity: Number(line.quantity),
      unitPrice: Number(line.unitPrice),
    })),
  };
}

export default function GoodsReceiptFormPage() {
  // "İptal" lands where the back link above the title lands.
  const cancelHref = useCancelHref('/inventory/goods-receipts');

  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [form, setForm] = useState<FormState>(initialState);
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['goods-receipt', id],
    queryFn: () => getGoodsReceipt(id!),
    enabled: isEdit,
  });

  const suppliers = useQuery({
    queryKey: ['parties', { role: 'Supplier', pageSize: 200 }],
    queryFn: () => listParties({ role: 'Supplier', pageSize: 200 }),
  });

  const warehouses = useQuery({
    queryKey: ['warehouses', { includeArchived: false, pageSize: 500 }],
    queryFn: () => listWarehouses({ includeArchived: false, pageSize: 500 }),
  });

  const products = useQuery({
    queryKey: ['products', { includeArchived: false, pageSize: 500 }],
    queryFn: () => listProducts({ includeArchived: false, pageSize: 500 }),
  });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    const data = existing.data;
    const nextForm: FormState = {
      supplierPartyId: data.supplierPartyId,
      warehouseId: data.warehouseId,
      receiptDate: data.receiptDate,
      externalInvoiceNumber: data.externalInvoiceNumber ?? '',
      externalDispatchNumber: data.externalDispatchNumber ?? '',
      externalOrderReference: data.externalOrderReference ?? '',
      note: data.note ?? '',
      lines: data.lines.map((line) => ({
        key: line.id,
        productId: line.productId,
        quantity: String(line.quantity),
        unitPrice: String(line.unitPrice),
      })),
    };

    queueMicrotask(() => setForm(nextForm));
  }, [existing.data]);

  const save = useMutation({
    mutationFn: () =>
      isEdit ? updateGoodsReceipt(id!, toRequest(form)) : createGoodsReceipt(toRequest(form)),
    onSuccess: async (receipt) => {
      await queryClient.invalidateQueries({ queryKey: ['goods-receipts'] });
      await queryClient.invalidateQueries({ queryKey: ['goods-receipt', receipt.id] });
      navigate(`/inventory/goods-receipts/${receipt.id}`);
    },
    onError: (error: unknown) => setFormError(toMessage(error)),
  });

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Mal girişi yükleniyor..." rows={6} />;
  }

  if (isEdit && existing.isError) {
    return <PageError title="Mal girişi yüklenemedi">{toMessage(existing.error)}</PageError>;
  }

  if (isEdit && existing.data?.status !== 'Draft') {
    return (
      <PageError title="Düzenleme kapalı">Yalnızca taslak mal girişleri düzenlenebilir.</PageError>
    );
  }

  const selectorsPending = suppliers.isPending || warehouses.isPending || products.isPending;
  const selectorsUnavailable =
    suppliers.isError ||
    warehouses.isError ||
    products.isError ||
    warehouses.data?.items.length === 0 ||
    products.data?.items.length === 0;

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Mal Girişini Düzenle' : 'Yeni Mal Girişi'}
        description="Tedarikçiden depoya gelen malzemeleri kaydedin. Kaydettikten sonra kesinleştirmek ayrı bir adımdır; stok ve tedarikçi borcu ancak kesinleştirince oluşur."
      />

      {selectorsPending && (
        <LoadingBlock label="Tedarikçi, depo ve ürünler yükleniyor..." rows={2} />
      )}
      {suppliers.isError && (
        <Alert tone="danger" className="mb-4" title="Tedarikçiler yüklenemedi">
          {toMessage(suppliers.error)}
        </Alert>
      )}
      {warehouses.isError && (
        <Alert tone="danger" className="mb-4" title="Depolar yüklenemedi">
          {toMessage(warehouses.error)}
        </Alert>
      )}
      {products.isError && (
        <Alert tone="danger" className="mb-4" title="Ürünler yüklenemedi">
          {toMessage(products.error)}
        </Alert>
      )}
      {warehouses.isSuccess && warehouses.data.items.length === 0 && (
        <Alert tone="warning" className="mb-4" title="Aktif depo bulunamadı">
          Mal girişi oluşturmak için önce aktif bir depo ekleyin.
        </Alert>
      )}
      {products.isSuccess && products.data.items.length === 0 && (
        <Alert tone="warning" className="mb-4" title="Aktif ürün bulunamadı">
          Mal girişi oluşturmak için önce aktif bir ürün ekleyin.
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
            title="Kimden, nereye, ne zaman"
            description="Malzemeyi hangi tedarikçiden aldığınızı ve hangi depoya girdiğini seçin."
          />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Select
              label="Tedarikçi *"
              value={form.supplierPartyId}
              onChange={(event) => setForm({ ...form, supplierPartyId: event.target.value })}
            >
              <option value="">Tedarikçi seçin</option>
              {(suppliers.data?.items ?? []).map((party) => (
                <option key={party.id} value={party.id}>
                  {party.displayName}
                </option>
              ))}
            </Select>

            <Select
              label="Depo *"
              value={form.warehouseId}
              onChange={(event) => setForm({ ...form, warehouseId: event.target.value })}
            >
              <option value="">Depo seçin</option>
              {(warehouses.data?.items ?? []).map((warehouse) => (
                <option key={warehouse.id} value={warehouse.id}>
                  {warehouse.code} - {warehouse.name}
                </option>
              ))}
            </Select>

            <Input
              type="date"
              label="Belge Tarihi *"
              hint="Malzemenin depoya girdiği tarih."
              value={form.receiptDate}
              onChange={(event) => setForm({ ...form, receiptDate: event.target.value })}
            />

            <Input label="Para Birimi" value="TRY" readOnly aria-readonly="true" />

            {/* Kept together and marked optional, so nobody stops to look for an
                invoice number that has not arrived yet. */}
            <h4 className="mt-2 text-xs font-semibold text-neutral-700 md:col-span-2">
              Tedarikçi evrakı (isteğe bağlı)
            </h4>

            <Input
              label="Fatura No"
              hint="Tedarikçinin faturasındaki numara."
              value={form.externalInvoiceNumber}
              onChange={(event) => setForm({ ...form, externalInvoiceNumber: event.target.value })}
            />

            <Input
              label="İrsaliye No"
              hint="Malzemeyle gelen sevk irsaliyesinin numarası."
              value={form.externalDispatchNumber}
              onChange={(event) => setForm({ ...form, externalDispatchNumber: event.target.value })}
            />

            <Input
              label="Sipariş Referansı"
              value={form.externalOrderReference}
              onChange={(event) => setForm({ ...form, externalOrderReference: event.target.value })}
            />

            <Textarea
              label="Açıklama"
              value={form.note}
              onChange={(event) => setForm({ ...form, note: event.target.value })}
            />
          </CardBody>
        </Card>

        <Card>
          <CardHeader
            title="Gelen Malzemeler"
            description="Her satıra bir ürün, kaç adet/ton geldiği ve birim fiyatı girilir."
          />
          <CardBody className="space-y-4">
            {form.lines.map((line, index) => (
              <div
                key={line.key}
                className="grid gap-3 rounded-md border border-border p-3 md:grid-cols-4"
              >
                <Select
                  label="Ürün *"
                  value={line.productId}
                  onChange={(event) => updateLine(index, { productId: event.target.value })}
                >
                  <option value="">Ürün seçin</option>
                  {(products.data?.items ?? []).map((product) => (
                    <option key={product.id} value={product.id}>
                      {product.code} - {product.name}
                    </option>
                  ))}
                </Select>

                <Input
                  label="Miktar *"
                  type="number"
                  min="0.000001"
                  step="0.000001"
                  value={line.quantity}
                  onChange={(event) => updateLine(index, { quantity: event.target.value })}
                />

                <Input
                  label="Birim Fiyat *"
                  // Only on the first row: repeating it down a dozen lines would
                  // be noise, and by row two the reader has read it.
                  hint={index === 0 ? 'Bir birim için tedarikçiye ödenecek tutar.' : undefined}
                  type="number"
                  min="0.000001"
                  step="0.000001"
                  value={line.unitPrice}
                  onChange={(event) => updateLine(index, { unitPrice: event.target.value })}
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
            ))}

            <Button
              type="button"
              variant="outline"
              onClick={() => setForm({ ...form, lines: [...form.lines, emptyLine()] })}
            >
              <Plus className="size-4" aria-hidden="true" />
              Satır Ekle
            </Button>
          </CardBody>
          <FormActions
            cancelHref={cancelHref}
            busy={save.isPending}
            submitDisabled={selectorsPending || selectorsUnavailable}
            sticky
          />
        </Card>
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
