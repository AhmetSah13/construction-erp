import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Trash2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import Button from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input, Select, Textarea } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { useCancelHref } from '../app/backTarget';
import FormActions from '../ui/FormActions';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import { listProducts } from './productsApi';
import {
  createStockDocument,
  getStockDocument,
  reasonLabel,
  stockDocumentPagePath,
  stockDocumentTypeLabel,
  updateStockDocument,
  type StockAdjustmentReasonCode,
  type StockDocumentType,
  type StockDocumentWriteRequest,
  type StockMovementDirection,
} from './stockDocumentsApi';
import { listWarehouses } from './warehousesApi';

interface StockDocumentFormPageProps {
  readonly type: StockDocumentType;
}

interface LineForm {
  readonly key: string;
  productId: string;
  warehouseId: string;
  quantity: string;
  direction: StockMovementDirection;
  unitCost: string;
}

interface FormState {
  documentDate: string;
  reasonCode: StockAdjustmentReasonCode;
  note: string;
  lines: LineForm[];
}

function emptyLine(): LineForm {
  return {
    key: crypto.randomUUID(),
    productId: '',
    warehouseId: '',
    quantity: '1',
    direction: 'In',
    unitCost: '',
  };
}

function initialState(type: StockDocumentType): FormState {
  return {
    documentDate: new Date().toISOString().slice(0, 10),
    reasonCode: type === 'OpeningStock' ? 'OpeningBalance' : 'Correction',
    note: '',
    lines: [emptyLine()],
  };
}

const ADJUSTMENT_REASONS: StockAdjustmentReasonCode[] = [
  'Damage',
  'Loss',
  'FoundStock',
  'Correction',
  'PhysicalCountCorrection',
  'Other',
];

export default function StockDocumentFormPage({ type }: StockDocumentFormPageProps) {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const basePath = stockDocumentPagePath(type);

  // "İptal" lands where the back link above the title lands: the record the
  // reader came from, or the list this form belongs to.
  const cancelHref = useCancelHref(basePath);
  const [form, setForm] = useState<FormState>(() => initialState(type));
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['stock-document', type, id],
    queryFn: () => getStockDocument(type, id!),
    enabled: isEdit,
  });

  const products = useQuery({
    queryKey: ['products', { includeArchived: false, pageSize: 500 }],
    queryFn: () => listProducts({ includeArchived: false, pageSize: 500 }),
  });

  const warehouses = useQuery({
    queryKey: ['warehouses', { includeArchived: false, pageSize: 500 }],
    queryFn: () => listWarehouses({ includeArchived: false, pageSize: 500 }),
  });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    const nextForm: FormState = {
      documentDate: existing.data.documentDate,
      reasonCode: existing.data.reasonCode,
      note: existing.data.note,
      lines: existing.data.lines.map((line) => ({
        key: line.id,
        productId: line.productId,
        warehouseId: line.warehouseId,
        quantity: String(line.quantity),
        direction: line.direction,
        unitCost: line.unitCost === null ? '' : String(line.unitCost),
      })),
    };

    queueMicrotask(() => setForm(nextForm));
  }, [existing.data]);

  const save = useMutation({
    mutationFn: () =>
      isEdit
        ? updateStockDocument(type, id!, toRequest(form))
        : createStockDocument(type, toRequest(form)),
    onSuccess: async (document) => {
      await queryClient.invalidateQueries({ queryKey: ['stock-documents', type] });
      await queryClient.invalidateQueries({ queryKey: ['stock-document', type, document.id] });
      navigate(`${basePath}/${document.id}`);
    },
    onError: (error: unknown) => setFormError(toMessage(error)),
  });

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Stok belgesi yükleniyor..." rows={6} />;
  }

  if (isEdit && existing.isError) {
    return <PageError title="Stok belgesi yüklenemedi">{toMessage(existing.error)}</PageError>;
  }

  if (isEdit && existing.data?.status !== 'Draft') {
    return (
      <PageError title="Düzenleme kapalı">Yalnızca taslak stok belgeleri düzenlenebilir.</PageError>
    );
  }

  const selectorsPending = products.isPending || warehouses.isPending;
  const selectorsUnavailable =
    products.isError ||
    warehouses.isError ||
    products.data?.items.length === 0 ||
    warehouses.data?.items.length === 0;

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Stok Belgesini Düzenle' : `Yeni ${stockDocumentTypeLabel(type)}`}
        description="Zorunlu alanları doldurun ve satırları kontrol edin."
      />

      {selectorsPending && <LoadingBlock label="Ürün ve depolar yükleniyor..." rows={2} />}
      {products.isError && (
        <Alert tone="danger" className="mb-4" title="Ürünler yüklenemedi">
          {toMessage(products.error)}
        </Alert>
      )}
      {warehouses.isError && (
        <Alert tone="danger" className="mb-4" title="Depolar yüklenemedi">
          {toMessage(warehouses.error)}
        </Alert>
      )}
      {products.isSuccess && products.data.items.length === 0 && (
        <Alert tone="warning" className="mb-4" title="Aktif ürün bulunamadı">
          Stok belgesi oluşturmak için önce aktif bir ürün ekleyin.
        </Alert>
      )}
      {warehouses.isSuccess && warehouses.data.items.length === 0 && (
        <Alert tone="warning" className="mb-4" title="Aktif depo bulunamadı">
          Stok belgesi oluşturmak için önce aktif bir depo ekleyin.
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
            <Input
              type="date"
              label="Belge Tarihi *"
              value={form.documentDate}
              onChange={(event) => setForm({ ...form, documentDate: event.target.value })}
            />

            <Select
              label="Neden *"
              value={form.reasonCode}
              disabled={type === 'OpeningStock'}
              onChange={(event) =>
                setForm({ ...form, reasonCode: event.target.value as StockAdjustmentReasonCode })
              }
            >
              {type === 'OpeningStock' ? (
                <option value="OpeningBalance">{reasonLabel('OpeningBalance')}</option>
              ) : (
                ADJUSTMENT_REASONS.map((reason) => (
                  <option key={reason} value={reason}>
                    {reasonLabel(reason)}
                  </option>
                ))
              )}
            </Select>

            <Textarea
              label="Açıklama *"
              className="md:col-span-2"
              value={form.note}
              onChange={(event) => setForm({ ...form, note: event.target.value })}
            />
          </CardBody>
        </Card>

        <Card>
          <CardHeader
            title="Satırlar"
            description="Her satır ürün, depo, yön, miktar ve stok girişlerinde birim maliyet bilgisini taşır."
          />
          <CardBody className="space-y-4">
            {form.lines.map((line, index) => (
              <div
                key={line.key}
                className="grid gap-3 rounded-md border border-border p-3 md:grid-cols-6"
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

                <Select
                  label="Depo *"
                  value={line.warehouseId}
                  onChange={(event) => updateLine(index, { warehouseId: event.target.value })}
                >
                  <option value="">Depo seçin</option>
                  {(warehouses.data?.items ?? []).map((warehouse) => (
                    <option key={warehouse.id} value={warehouse.id}>
                      {warehouse.code} - {warehouse.name}
                    </option>
                  ))}
                </Select>

                <Select
                  label="Yön *"
                  value={line.direction}
                  disabled={type === 'OpeningStock'}
                  onChange={(event) =>
                    updateLine(index, { direction: event.target.value as StockMovementDirection })
                  }
                >
                  <option value="In">Giriş</option>
                  {type === 'Adjustment' && <option value="Out">Çıkış</option>}
                </Select>

                <Input
                  label="Miktar *"
                  type="number"
                  min="0.000001"
                  step="0.000001"
                  value={line.quantity}
                  onChange={(event) => updateLine(index, { quantity: event.target.value })}
                />

                {line.direction === 'In' && (
                  <Input
                    label={type === 'OpeningStock' ? 'Birim Maliyet *' : 'Birim Maliyet'}
                    type="number"
                    min="0.000001"
                    step="0.000001"
                    value={line.unitCost}
                    onChange={(event) => updateLine(index, { unitCost: event.target.value })}
                  />
                )}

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

function toRequest(form: FormState): StockDocumentWriteRequest {
  return {
    documentDate: form.documentDate,
    reasonCode: form.reasonCode,
    note: form.note.trim(),
    lines: form.lines.map((line) => ({
      productId: line.productId,
      warehouseId: line.warehouseId,
      quantity: Number(line.quantity),
      direction: line.direction,
      // Only an inbound line can carry a cost, and a blank one is sent as absent rather than as
      // zero: a zero cost would be a fabricated value, not a missing one.
      unitCost:
        line.direction === 'In' && line.unitCost.trim() !== '' ? Number(line.unitCost) : null,
    })),
  };
}
