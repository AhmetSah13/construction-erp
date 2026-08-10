import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Trash2 } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { listFinancialAccounts } from '../finance/financialAccountsApi';
import { listParties } from '../parties/partiesApi';
import { listProjects } from '../projects/projectsApi';
import Button from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input, Select, Textarea } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { useCancelHref } from '../app/backTarget';
import FormActions from '../ui/FormActions';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import {
  createMaterialSale,
  getMaterialSale,
  updateMaterialSale,
  type MaterialSaleWriteRequest,
} from './materialSalesApi';
import { listProducts } from './productsApi';
import { listWarehouses } from './warehousesApi';

interface LineForm {
  readonly key: string;
  productId: string;
  quantity: string;
  unitPrice: string;
}

interface FormState {
  customerPartyId: string;
  projectId: string;
  warehouseId: string;
  saleDate: string;
  externalReference: string;
  note: string;
  cashAmount: string;
  financialAccountId: string;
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
    customerPartyId: '',
    projectId: '',
    warehouseId: '',
    saleDate: todayIsoDate(),
    externalReference: '',
    note: '',
    cashAmount: '0',
    financialAccountId: '',
    lines: [emptyLine()],
  };
}

function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(form: FormState): MaterialSaleWriteRequest {
  const cashAmount = Number(form.cashAmount === '' ? '0' : form.cashAmount);

  return {
    customerPartyId: form.customerPartyId,
    projectId: orNull(form.projectId),
    warehouseId: form.warehouseId,
    saleDate: form.saleDate,
    externalReference: orNull(form.externalReference),
    note: orNull(form.note),
    cashAmount,
    financialAccountId: cashAmount > 0 ? orNull(form.financialAccountId) : null,
    lines: form.lines
      .filter((line) => line.productId !== '')
      .map((line) => ({
        productId: line.productId,
        quantity: Number(line.quantity),
        unitPrice: Number(line.unitPrice),
      })),
  };
}

export default function MaterialSaleFormPage() {
  // "İptal" lands where the back link above the title lands.
  const cancelHref = useCancelHref('/inventory/material-sales');

  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [form, setForm] = useState<FormState>(initialState);
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['material-sale', id],
    queryFn: () => getMaterialSale(id!),
    enabled: isEdit,
  });

  const customers = useQuery({
    queryKey: ['parties', { role: 'Customer', pageSize: 500 }],
    queryFn: () => listParties({ role: 'Customer', pageSize: 500 }),
  });

  const projects = useQuery({
    queryKey: ['projects', { pageSize: 500 }],
    queryFn: () => listProjects({ pageSize: 500 }),
  });

  const warehouses = useQuery({
    queryKey: ['warehouses', { includeArchived: false, pageSize: 500 }],
    queryFn: () => listWarehouses({ includeArchived: false, pageSize: 500 }),
  });

  const products = useQuery({
    queryKey: ['products', { includeArchived: false, pageSize: 500 }],
    queryFn: () => listProducts({ includeArchived: false, pageSize: 500 }),
  });

  const accounts = useQuery({
    queryKey: ['financial-accounts', { includeArchived: false, pageSize: 500 }],
    queryFn: () => listFinancialAccounts({ includeArchived: false, pageSize: 500 }),
  });

  const customerOptions = useMemo(
    () =>
      (customers.data?.items ?? [])
        .filter((party) => !party.isArchived && party.roles.includes('Customer'))
        .sort((left, right) => left.displayName.localeCompare(right.displayName, 'tr')),
    [customers.data?.items],
  );

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    const data = existing.data;
    const nextForm: FormState = {
      customerPartyId: data.customerPartyId,
      projectId: data.projectId ?? '',
      warehouseId: data.warehouseId,
      saleDate: data.saleDate,
      externalReference: data.externalReference ?? '',
      note: data.note ?? '',
      cashAmount: String(data.cashAmount),
      financialAccountId: data.financialAccountId ?? '',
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
      isEdit ? updateMaterialSale(id!, toRequest(form)) : createMaterialSale(toRequest(form)),
    onSuccess: async (sale) => {
      await queryClient.invalidateQueries({ queryKey: ['material-sales'] });
      await queryClient.invalidateQueries({ queryKey: ['material-sale', sale.id] });
      navigate(`/inventory/material-sales/${sale.id}`);
    },
    onError: (error: unknown) => setFormError(toMessage(error)),
  });

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Malzeme satışı yükleniyor..." rows={6} />;
  }

  if (isEdit && existing.isError) {
    return <PageError title="Malzeme satışı yüklenemedi">{toMessage(existing.error)}</PageError>;
  }

  if (isEdit && existing.data?.status !== 'Draft') {
    return (
      <PageError title="Düzenleme kapalı">
        Yalnızca taslak malzeme satışları düzenlenebilir.
      </PageError>
    );
  }

  const cashAmountNumber = Number(form.cashAmount === '' ? '0' : form.cashAmount);
  const requiresAccount = cashAmountNumber > 0;

  const selectorsPending =
    customers.isPending ||
    projects.isPending ||
    warehouses.isPending ||
    products.isPending ||
    accounts.isPending;
  const selectorsUnavailable =
    customers.isError ||
    projects.isError ||
    warehouses.isError ||
    products.isError ||
    accounts.isError ||
    warehouses.data?.items.length === 0 ||
    products.data?.items.length === 0;

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Malzeme Satışını Düzenle' : 'Yeni Malzeme Satışı'}
        description="Müşteri, depo ve satırları girin. Satır fiyatı liste fiyatının yerine geçen açık bir girdidir; maliyet, belge kesinleştirilirken depo ortalamasından otomatik hesaplanır."
      />

      {selectorsPending && <LoadingBlock label="Müşteri, depo ve ürünler yükleniyor..." rows={2} />}
      {customers.isError && (
        <Alert tone="danger" className="mb-4" title="Müşteriler yüklenemedi">
          {toMessage(customers.error)}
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
      {accounts.isError && (
        <Alert tone="danger" className="mb-4" title="Kasa/banka hesapları yüklenemedi">
          {toMessage(accounts.error)}
        </Alert>
      )}
      {warehouses.isSuccess && warehouses.data.items.length === 0 && (
        <Alert tone="warning" className="mb-4" title="Aktif depo bulunamadı">
          Malzeme satışı oluşturmak için önce aktif bir depo ekleyin.
        </Alert>
      )}
      {products.isSuccess && products.data.items.length === 0 && (
        <Alert tone="warning" className="mb-4" title="Aktif ürün bulunamadı">
          Malzeme satışı oluşturmak için önce aktif bir ürün ekleyin.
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
            <Select
              label="Müşteri *"
              value={form.customerPartyId}
              onChange={(event) => setForm({ ...form, customerPartyId: event.target.value })}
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
              value={form.projectId}
              onChange={(event) => setForm({ ...form, projectId: event.target.value })}
            >
              <option value="">İlişkili proje yok</option>
              {(projects.data?.items ?? [])
                .filter((project) => !project.isArchived)
                .map((project) => (
                  <option key={project.id} value={project.id}>
                    {project.code} - {project.name}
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
              label="Satış Tarihi *"
              value={form.saleDate}
              onChange={(event) => setForm({ ...form, saleDate: event.target.value })}
            />

            <Input
              label="Dış Referans (Fatura/İrsaliye)"
              value={form.externalReference}
              onChange={(event) => setForm({ ...form, externalReference: event.target.value })}
            />

            <Input
              label="Nakit Tutar *"
              type="number"
              min="0"
              step="0.01"
              hint="Sıfır bırakılırsa satış tamamen veresiye olur; toplamdan azsa karma satıştır."
              value={form.cashAmount}
              onChange={(event) => setForm({ ...form, cashAmount: event.target.value })}
            />

            {requiresAccount && (
              <Select
                label="Tahsilat Hesabı *"
                hint="Nakit tutar bu hesaba kesinleştirme anında tahsil edilir."
                value={form.financialAccountId}
                onChange={(event) => setForm({ ...form, financialAccountId: event.target.value })}
              >
                <option value="">Hesap seçin</option>
                {(accounts.data?.items ?? []).map((account) => (
                  <option key={account.id} value={account.id}>
                    {account.code} - {account.name}
                  </option>
                ))}
              </Select>
            )}

            <Textarea
              label="Açıklama"
              className="md:col-span-2"
              value={form.note}
              onChange={(event) => setForm({ ...form, note: event.target.value })}
            />
          </CardBody>
        </Card>

        <Card>
          <CardHeader
            title="Satırlar"
            description="Satış fiyatını her ürün satırında girin. Maliyet, satış kesinleştirildiğinde mevcut stok maliyetine göre otomatik hesaplanır."
          />
          <CardBody className="space-y-4">
            {form.lines.map((line, index) => (
              <div
                key={line.key}
                className="grid gap-3 rounded-md border border-border p-3 md:grid-cols-5"
              >
                <Select
                  label="Ürün *"
                  className="md:col-span-2"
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
