import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Trash2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { listProjects } from '../projects/projectsApi';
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
  createProjectMaterialIssue,
  getProjectMaterialIssue,
  updateProjectMaterialIssue,
  type ProjectMaterialIssueWriteRequest,
} from './projectMaterialIssuesApi';
import { listWarehouses } from './warehousesApi';

interface LineForm {
  readonly key: string;
  productId: string;
  quantity: string;
}

interface FormState {
  projectId: string;
  warehouseId: string;
  issueDate: string;
  note: string;
  lines: LineForm[];
}

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

function emptyLine(): LineForm {
  return { key: crypto.randomUUID(), productId: '', quantity: '1' };
}

function initialState(): FormState {
  return {
    projectId: '',
    warehouseId: '',
    issueDate: todayIsoDate(),
    note: '',
    lines: [emptyLine()],
  };
}

function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(form: FormState): ProjectMaterialIssueWriteRequest {
  return {
    projectId: form.projectId,
    warehouseId: form.warehouseId,
    issueDate: form.issueDate,
    note: orNull(form.note),
    lines: form.lines
      .filter((line) => line.productId !== '')
      .map((line) => ({
        productId: line.productId,
        quantity: Number(line.quantity),
      })),
  };
}

export default function ProjectMaterialIssueFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  // "İptal" lands where the back link above the title lands: the record the
  // reader came from, or the list this form belongs to.
  const cancelHref = useCancelHref('/inventory/project-material-issues');
  const queryClient = useQueryClient();
  const [form, setForm] = useState<FormState>(initialState);
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['project-material-issue', id],
    queryFn: () => getProjectMaterialIssue(id!),
    enabled: isEdit,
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

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    const data = existing.data;
    const nextForm: FormState = {
      projectId: data.projectId,
      warehouseId: data.warehouseId,
      issueDate: data.issueDate,
      note: data.note ?? '',
      lines: data.lines.map((line) => ({
        key: line.id,
        productId: line.productId,
        quantity: String(line.quantity),
      })),
    };

    queueMicrotask(() => setForm(nextForm));
  }, [existing.data]);

  const save = useMutation({
    mutationFn: () =>
      isEdit
        ? updateProjectMaterialIssue(id!, toRequest(form))
        : createProjectMaterialIssue(toRequest(form)),
    onSuccess: async (issue) => {
      await queryClient.invalidateQueries({ queryKey: ['project-material-issues'] });
      await queryClient.invalidateQueries({ queryKey: ['project-material-issue', issue.id] });
      navigate(`/inventory/project-material-issues/${issue.id}`);
    },
    onError: (error: unknown) => setFormError(toMessage(error)),
  });

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Proje malzeme çıkışı yükleniyor..." rows={6} />;
  }

  if (isEdit && existing.isError) {
    return (
      <PageError title="Proje malzeme çıkışı yüklenemedi">{toMessage(existing.error)}</PageError>
    );
  }

  if (isEdit && existing.data?.status !== 'Draft') {
    return (
      <PageError title="Düzenleme kapalı">
        Yalnızca taslak proje malzeme çıkışları düzenlenebilir.
      </PageError>
    );
  }

  const selectorsPending = projects.isPending || warehouses.isPending || products.isPending;
  const selectorsUnavailable =
    projects.isError ||
    warehouses.isError ||
    products.isError ||
    warehouses.data?.items.length === 0 ||
    products.data?.items.length === 0;

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Proje Malzeme Çıkışını Düzenle' : 'Yeni Proje Malzeme Çıkışı'}
        description="Proje, depo ve satırları girin. Maliyet, belge kesinleştirilirken depo ortalamasından otomatik hesaplanır."
      />

      {selectorsPending && <LoadingBlock label="Proje, depo ve ürünler yükleniyor..." rows={2} />}
      {projects.isError && (
        <Alert tone="danger" className="mb-4" title="Projeler yüklenemedi">
          {toMessage(projects.error)}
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
          Malzeme çıkışı oluşturmak için önce aktif bir depo ekleyin.
        </Alert>
      )}
      {products.isSuccess && products.data.items.length === 0 && (
        <Alert tone="warning" className="mb-4" title="Aktif ürün bulunamadı">
          Malzeme çıkışı oluşturmak için önce aktif bir ürün ekleyin.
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
              label="Proje *"
              value={form.projectId}
              onChange={(event) => setForm({ ...form, projectId: event.target.value })}
            >
              <option value="">Proje seçin</option>
              {(projects.data?.items ?? []).map((project) => (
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
              label="Çıkış Tarihi *"
              value={form.issueDate}
              onChange={(event) => setForm({ ...form, issueDate: event.target.value })}
            />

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
            description="Her satır ürün ve miktar taşır; birim maliyet girilmez, çıkış kesinleştirilirken belirlenir."
          />
          <CardBody className="space-y-4">
            {form.lines.map((line, index) => (
              <div
                key={line.key}
                className="grid gap-3 rounded-md border border-border p-3 md:grid-cols-4"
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
