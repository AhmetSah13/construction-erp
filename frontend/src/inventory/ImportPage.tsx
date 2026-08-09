import { useMutation, useQueryClient } from '@tanstack/react-query';
import { CheckCircle2, Upload } from 'lucide-react';
import { useRef, useState } from 'react';

import { toMessage } from '../api/errorMessage';
import { ApiError } from '../api/http';
import Button from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Alert } from '../ui/Feedback';
import { Input, Textarea } from '../ui/Field';
import PageHeader from '../ui/PageHeader';
import {
  commitOpeningStockImport,
  commitProductImport,
  previewOpeningStockImport,
  previewProductImport,
  type OpeningStockImportCommitResult,
  type OpeningStockImportPreviewResult,
  type ProductImportCommitResult,
  type ProductImportPreviewResult,
} from './importApi';

/** The row-number keys ("row3") the server's `ValidationProblem` uses. */
function rowErrorsFromCommitFailure(error: unknown): ReadonlyMap<number, readonly string[]> {
  const map = new Map<number, readonly string[]>();

  if (!(error instanceof ApiError) || error.validationErrors === null) {
    return map;
  }

  for (const [field, messages] of Object.entries(error.validationErrors)) {
    const match = /^row(\d+)$/.exec(field);
    if (match !== null) {
      map.set(Number(match[1]), messages);
    }
  }

  return map;
}

export default function ImportPage() {
  return (
    <section>
      <PageHeader
        title="Ürün ve Açılış Stoku İçe Aktarma"
        description="CSV dosyasından ürün oluşturun veya açılış stoku belgesi post edin. Önizleme veritabanına hiçbir şey yazmaz."
      />

      <div className="flex flex-col gap-5">
        <ProductImportSection />
        <OpeningStockImportSection />
      </div>
    </section>
  );
}

function ProductImportSection() {
  const queryClient = useQueryClient();
  const fileInputRef = useRef<HTMLInputElement>(null);
  const [file, setFile] = useState<File | null>(null);
  const [preview, setPreview] = useState<ProductImportPreviewResult | null>(null);
  const [result, setResult] = useState<ProductImportCommitResult | null>(null);

  const previewMutation = useMutation({
    mutationFn: (target: File) => previewProductImport(target),
    onSuccess: (data) => setPreview(data),
  });

  const commitMutation = useMutation({
    mutationFn: (target: File) => commitProductImport(target),
    onSuccess: async (data) => {
      setResult(data);
      await queryClient.invalidateQueries({ queryKey: ['products'] });
    },
  });

  function onFileChange(selected: File | null) {
    setFile(selected);
    setPreview(null);
    setResult(null);
    previewMutation.reset();
    commitMutation.reset();
  }

  const commitRowErrors = rowErrorsFromCommitFailure(commitMutation.error);
  const canCommit = preview !== null && preview.errorCount === 0 && preview.rowCount > 0;

  return (
    <Card>
      <CardHeader
        title="Ürün İçe Aktarma"
        description="Sütunlar: Code,Name,UnitCode,Barcode. Ölçü birimi kodu önceden tanımlı olmalıdır."
      />
      <CardBody className="flex flex-col gap-4">
        <div className="flex flex-wrap items-end gap-3">
          <div className="flex min-w-0 flex-col gap-1.5">
            <label className="text-xs font-medium text-neutral-700" htmlFor="product-import-file">
              CSV Dosyası
            </label>
            <input
              id="product-import-file"
              ref={fileInputRef}
              type="file"
              accept=".csv,text/csv"
              className="text-sm text-neutral-700"
              onChange={(event) => onFileChange(event.target.files?.[0] ?? null)}
            />
          </div>

          <Button
            variant="outline"
            disabled={file === null || previewMutation.isPending}
            onClick={() => file !== null && previewMutation.mutate(file)}
          >
            <Upload className="size-4" aria-hidden="true" />
            Önizle
          </Button>

          <Button
            variant="primary"
            disabled={!canCommit || commitMutation.isPending}
            onClick={() => file !== null && commitMutation.mutate(file)}
          >
            İçe Aktar
          </Button>
        </div>

        {previewMutation.isError && (
          <Alert tone="danger" title="Önizleme başarısız">
            {toMessage(previewMutation.error)}
          </Alert>
        )}

        {commitMutation.isError && (
          <Alert tone="danger" title="İçe aktarma başarısız">
            {toMessage(commitMutation.error)}
          </Alert>
        )}

        {result !== null && (
          <Alert tone="success" title={result.alreadyImported ? 'Zaten içe aktarılmış' : 'İçe aktarma tamamlandı'}>
            {result.alreadyImported
              ? 'Bu dosya daha önce içe aktarılmış; hiçbir ürün tekrar oluşturulmadı.'
              : `${result.createdCount} yeni ürün oluşturuldu${
                  result.alreadyImportedCount > 0
                    ? `, ${result.alreadyImportedCount} ürün zaten mevcuttu`
                    : ''
                }.`}
          </Alert>
        )}

        {preview !== null && (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[40rem] border-collapse text-left text-sm">
              <caption className="sr-only">Ürün içe aktarma önizlemesi</caption>
              <thead>
                <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                  <th className="px-3 py-2" scope="col">
                    Satır
                  </th>
                  <th className="px-3 py-2" scope="col">
                    Kod
                  </th>
                  <th className="px-3 py-2" scope="col">
                    Ad
                  </th>
                  <th className="px-3 py-2" scope="col">
                    Birim
                  </th>
                  <th className="px-3 py-2" scope="col">
                    Durum
                  </th>
                </tr>
              </thead>
              <tbody>
                {preview.rows.map((row) => {
                  const errors = [...row.errors, ...(commitRowErrors.get(row.rowNumber) ?? [])];

                  return (
                    <tr key={row.rowNumber} className="border-b border-border">
                      <td className="px-3 py-2">{row.rowNumber}</td>
                      <td className="px-3 py-2">{row.code}</td>
                      <td className="px-3 py-2">{row.name}</td>
                      <td className="px-3 py-2">{row.unitCode}</td>
                      <td className="px-3 py-2">
                        {errors.length > 0 ? (
                          <span className="text-danger-700">{errors.join(' ')}</span>
                        ) : row.alreadyImported ? (
                          <span className="text-neutral-500">Zaten mevcut</span>
                        ) : (
                          <span className="inline-flex items-center gap-1 text-success-700">
                            <CheckCircle2 className="size-3.5" aria-hidden="true" />
                            Yeni
                          </span>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </CardBody>
    </Card>
  );
}

function OpeningStockImportSection() {
  const queryClient = useQueryClient();
  const [file, setFile] = useState<File | null>(null);
  const [openingDate, setOpeningDate] = useState('');
  const [note, setNote] = useState('');
  const [preview, setPreview] = useState<OpeningStockImportPreviewResult | null>(null);
  const [result, setResult] = useState<OpeningStockImportCommitResult | null>(null);

  const previewMutation = useMutation({
    mutationFn: ({ target, date }: { target: File; date: string }) =>
      previewOpeningStockImport(target, date),
    onSuccess: (data) => setPreview(data),
  });

  const commitMutation = useMutation({
    mutationFn: ({ target, date, noteText }: { target: File; date: string; noteText: string }) =>
      commitOpeningStockImport(target, date, noteText),
    onSuccess: async (data) => {
      setResult(data);
      await queryClient.invalidateQueries({ queryKey: ['stock-documents'] });
      await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    },
  });

  function onFileChange(selected: File | null) {
    setFile(selected);
    setPreview(null);
    setResult(null);
    previewMutation.reset();
    commitMutation.reset();
  }

  const commitRowErrors = rowErrorsFromCommitFailure(commitMutation.error);
  const canPreview = file !== null && openingDate !== '';
  const canCommit =
    preview !== null && preview.errorCount === 0 && preview.rowCount > 0 && note.trim() !== '';

  return (
    <Card>
      <CardHeader
        title="Açılış Stoku İçe Aktarma"
        description="Sütunlar: ProductCode,WarehouseCode,Quantity,UnitCost. Depo kodu boşsa varsayılan depo kullanılır. Tüm satırlar tek bir açılış stoku belgesi olarak post edilir."
      />
      <CardBody className="flex flex-col gap-4">
        <div className="flex flex-wrap items-end gap-3">
          <div className="flex min-w-0 flex-col gap-1.5">
            <label className="text-xs font-medium text-neutral-700" htmlFor="opening-stock-import-file">
              CSV Dosyası
            </label>
            <input
              id="opening-stock-import-file"
              type="file"
              accept=".csv,text/csv"
              className="text-sm text-neutral-700"
              onChange={(event) => onFileChange(event.target.files?.[0] ?? null)}
            />
          </div>

          <Input
            label="Açılış Tarihi"
            type="date"
            value={openingDate}
            onChange={(event) => setOpeningDate(event.target.value)}
            className="w-44"
          />
        </div>

        <Textarea
          label="Not"
          hint="Belge post edilirken kaydedilecek not. İçe aktarma için zorunludur."
          value={note}
          onChange={(event) => setNote(event.target.value)}
        />

        <div className="flex flex-wrap gap-3">
          <Button
            variant="outline"
            disabled={!canPreview || previewMutation.isPending}
            onClick={() => file !== null && previewMutation.mutate({ target: file, date: openingDate })}
          >
            <Upload className="size-4" aria-hidden="true" />
            Önizle
          </Button>

          <Button
            variant="primary"
            disabled={!canCommit || commitMutation.isPending}
            onClick={() =>
              file !== null &&
              commitMutation.mutate({ target: file, date: openingDate, noteText: note })
            }
          >
            İçe Aktar ve Post Et
          </Button>
        </div>

        {previewMutation.isError && (
          <Alert tone="danger" title="Önizleme başarısız">
            {toMessage(previewMutation.error)}
          </Alert>
        )}

        {commitMutation.isError && (
          <Alert tone="danger" title="İçe aktarma başarısız">
            {toMessage(commitMutation.error)}
          </Alert>
        )}

        {result !== null && (
          <Alert
            tone="success"
            title={result.alreadyImported ? 'Zaten içe aktarılmış' : 'Açılış stoku post edildi'}
          >
            {result.alreadyImported
              ? `Bu dosya daha önce içe aktarılmış (belge ${result.documentNumber ?? '—'}); tekrar post edilmedi.`
              : `${result.lineCount} satır, '${result.documentNumber ?? ''}' numaralı belge olarak post edildi.`}
          </Alert>
        )}

        {preview !== null && (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[40rem] border-collapse text-left text-sm">
              <caption className="sr-only">Açılış stoku içe aktarma önizlemesi</caption>
              <thead>
                <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                  <th className="px-3 py-2" scope="col">
                    Satır
                  </th>
                  <th className="px-3 py-2" scope="col">
                    Ürün Kodu
                  </th>
                  <th className="px-3 py-2" scope="col">
                    Depo Kodu
                  </th>
                  <th className="px-3 py-2" scope="col">
                    Miktar
                  </th>
                  <th className="px-3 py-2" scope="col">
                    Birim Maliyet
                  </th>
                  <th className="px-3 py-2" scope="col">
                    Durum
                  </th>
                </tr>
              </thead>
              <tbody>
                {preview.rows.map((row) => {
                  const errors = [...row.errors, ...(commitRowErrors.get(row.rowNumber) ?? [])];

                  return (
                    <tr key={row.rowNumber} className="border-b border-border">
                      <td className="px-3 py-2">{row.rowNumber}</td>
                      <td className="px-3 py-2">{row.productCode}</td>
                      <td className="px-3 py-2">{row.warehouseCode || '(varsayılan)'}</td>
                      <td className="px-3 py-2">{row.quantity}</td>
                      <td className="px-3 py-2">{row.unitCost}</td>
                      <td className="px-3 py-2">
                        {errors.length > 0 ? (
                          <span className="text-danger-700">{errors.join(' ')}</span>
                        ) : (
                          <span className="inline-flex items-center gap-1 text-success-700">
                            <CheckCircle2 className="size-3.5" aria-hidden="true" />
                            Geçerli
                          </span>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </CardBody>
    </Card>
  );
}
