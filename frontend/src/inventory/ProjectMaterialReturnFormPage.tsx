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
  getProjectMaterialIssue,
  listProjectMaterialIssues,
  type ProjectMaterialIssueLine,
} from './projectMaterialIssuesApi';
import {
  createProjectMaterialReturn,
  getProjectMaterialReturn,
  updateProjectMaterialReturn,
  type ProjectMaterialReturnWriteRequest,
} from './projectMaterialReturnsApi';

interface LineForm {
  readonly key: string;
  projectMaterialIssueLineId: string;
  quantity: string;
}

interface FormState {
  projectMaterialIssueId: string;
  returnDate: string;
  note: string;
  lines: LineForm[];
}

function todayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

function emptyLine(): LineForm {
  return { key: crypto.randomUUID(), projectMaterialIssueLineId: '', quantity: '' };
}

function initialState(presetIssueId: string): FormState {
  return {
    projectMaterialIssueId: presetIssueId,
    returnDate: todayIsoDate(),
    note: '',
    lines: [emptyLine()],
  };
}

function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(form: FormState): ProjectMaterialReturnWriteRequest {
  return {
    projectMaterialIssueId: form.projectMaterialIssueId,
    returnDate: form.returnDate,
    note: orNull(form.note),
    lines: form.lines
      .filter((line) => line.projectMaterialIssueLineId !== '')
      .map((line) => ({
        projectMaterialIssueLineId: line.projectMaterialIssueLineId,
        quantity: Number(line.quantity),
      })),
  };
}

/** Lines a picker may offer: not yet used by another row in this form, or already this row's own selection. */
function availableLinesFor(
  sourceLines: readonly ProjectMaterialIssueLine[],
  lines: readonly LineForm[],
  currentKey: string,
): readonly ProjectMaterialIssueLine[] {
  const usedElsewhere = new Set(
    lines.filter((line) => line.key !== currentKey).map((line) => line.projectMaterialIssueLineId),
  );

  return sourceLines.filter(
    (line) => !usedElsewhere.has(line.id) && line.remainingReturnableQuantity > 0,
  );
}

export default function ProjectMaterialReturnFormPage() {
  const { id } = useParams<{ id: string }>();
  const [searchParams] = useSearchParams();
  const presetIssueId = searchParams.get('projectMaterialIssueId') ?? '';
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  // "İptal" lands where the back link above the title lands: the record the
  // reader came from, or the list this form belongs to.
  const cancelHref = useCancelHref('/inventory/project-material-returns');
  const queryClient = useQueryClient();
  const [form, setForm] = useState<FormState>(() => initialState(presetIssueId));
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['project-material-return', id],
    queryFn: () => getProjectMaterialReturn(id!),
    enabled: isEdit,
  });

  const postedIssues = useQuery({
    queryKey: ['project-material-issues', { status: 'Posted', pageSize: 200 }],
    queryFn: () => listProjectMaterialIssues({ status: 'Posted', pageSize: 200 }),
    enabled: !isEdit,
  });

  const sourceIssue = useQuery({
    queryKey: ['project-material-issue', form.projectMaterialIssueId],
    queryFn: () => getProjectMaterialIssue(form.projectMaterialIssueId),
    enabled: form.projectMaterialIssueId !== '',
  });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    const data = existing.data;
    const nextForm: FormState = {
      projectMaterialIssueId: data.projectMaterialIssueId,
      returnDate: data.returnDate,
      note: data.note ?? '',
      lines: data.lines.map((line) => ({
        key: line.id,
        projectMaterialIssueLineId: line.projectMaterialIssueLineId,
        quantity: String(line.quantity),
      })),
    };

    queueMicrotask(() => setForm(nextForm));
  }, [existing.data]);

  const save = useMutation({
    mutationFn: () =>
      isEdit
        ? updateProjectMaterialReturn(id!, toRequest(form))
        : createProjectMaterialReturn(toRequest(form)),
    onSuccess: async (projectReturn) => {
      await queryClient.invalidateQueries({ queryKey: ['project-material-returns'] });
      await queryClient.invalidateQueries({
        queryKey: ['project-material-return', projectReturn.id],
      });
      await queryClient.invalidateQueries({
        queryKey: ['project-material-issue', projectReturn.projectMaterialIssueId],
      });
      navigate(`/inventory/project-material-returns/${projectReturn.id}`);
    },
    onError: (error: unknown) => setFormError(toMessage(error)),
  });

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Proje malzeme iadesi yükleniyor..." rows={6} />;
  }

  if (isEdit && existing.isError) {
    return (
      <PageError title="Proje malzeme iadesi yüklenemedi">{toMessage(existing.error)}</PageError>
    );
  }

  if (isEdit && existing.data?.status !== 'Draft') {
    return (
      <PageError title="Düzenleme kapalı">
        Yalnızca taslak proje malzeme iadeleri düzenlenebilir.
      </PageError>
    );
  }

  const sourceLines = sourceIssue.data?.lines ?? [];
  const issueReady = form.projectMaterialIssueId !== '' && sourceIssue.isSuccess;
  const selectorsPending =
    (!isEdit && postedIssues.isPending) ||
    (form.projectMaterialIssueId !== '' && sourceIssue.isPending);
  const selectorsUnavailable =
    (!isEdit && postedIssues.isError) ||
    sourceIssue.isError ||
    (!isEdit && postedIssues.data?.items.length === 0);

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Proje Malzeme İadesini Düzenle' : 'Yeni Proje Malzeme İadesi'}
        description="Kesinleşmiş bir malzeme çıkışı seçin; ürün ve maliyet satırlardan otomatik gelir, yalnızca miktar girilir."
      />

      {selectorsPending && <LoadingBlock label="Malzeme çıkışları yükleniyor..." rows={2} />}
      {!isEdit && postedIssues.isError && (
        <Alert tone="danger" className="mb-4" title="Malzeme çıkışları yüklenemedi">
          {toMessage(postedIssues.error)}
        </Alert>
      )}
      {sourceIssue.isError && (
        <Alert tone="danger" className="mb-4" title="Malzeme çıkışı yüklenemedi">
          {toMessage(sourceIssue.error)}
        </Alert>
      )}
      {!isEdit && postedIssues.isSuccess && postedIssues.data.items.length === 0 && (
        <Alert tone="warning" className="mb-4" title="Kesinleşmiş malzeme çıkışı bulunamadı">
          Malzeme iadesi oluşturmak için önce bir malzeme çıkışını kesinleştirin.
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
                label="Malzeme Çıkışı"
                value={
                  existing.data === undefined
                    ? '…'
                    : `${existing.data.projectMaterialIssueNumber} · ${existing.data.projectCode}`
                }
                readOnly
                aria-readonly="true"
              />
            ) : (
              <Select
                label="Malzeme Çıkışı *"
                value={form.projectMaterialIssueId}
                onChange={(event) =>
                  setForm({
                    ...form,
                    projectMaterialIssueId: event.target.value,
                    lines: [emptyLine()],
                  })
                }
              >
                <option value="">Kesinleşmiş malzeme çıkışı seçin</option>
                {(postedIssues.data?.items ?? []).map((issue) => (
                  <option key={issue.id} value={issue.id}>
                    {issue.issueNumber} · {issue.projectCode} - {issue.projectName}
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

        {form.projectMaterialIssueId === '' ? (
          <Alert tone="info">Satırları düzenlemek için önce bir malzeme çıkışı seçin.</Alert>
        ) : (
          <Card>
            <CardHeader
              title="Satırlar"
              description="Ürün ve birim maliyet kaynak çıkış satırından gelir; yalnızca miktar girilir."
            />
            <CardBody className="space-y-4">
              {!issueReady && sourceIssue.isPending && (
                <LoadingBlock label="Çıkış satırları yükleniyor..." rows={2} />
              )}

              {issueReady &&
                form.lines.map((line, index) => {
                  const options = availableLinesFor(sourceLines, form.lines, line.key);
                  const selected = sourceLines.find(
                    (item) => item.id === line.projectMaterialIssueLineId,
                  );

                  return (
                    <div
                      key={line.key}
                      className="grid gap-3 rounded-md border border-border p-3 md:grid-cols-4"
                    >
                      <Select
                        label="Çıkış Satırı *"
                        className="md:col-span-2"
                        value={line.projectMaterialIssueLineId}
                        onChange={(event) =>
                          updateLine(index, { projectMaterialIssueLineId: event.target.value })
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

              {issueReady && (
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
              submitDisabled={!issueReady || selectorsUnavailable}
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
