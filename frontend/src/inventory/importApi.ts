import { apiPostForm } from '../api/http';

/* ---------------------------------------------------------------------------
   Product import: Code,Name,UnitCode,Barcode
   --------------------------------------------------------------------------- */

export interface ProductImportRowResult {
  readonly rowNumber: number;
  readonly code: string;
  readonly name: string;
  readonly unitCode: string;
  readonly barcode: string | null;
  readonly alreadyImported: boolean;
  readonly errors: readonly string[];
}

export interface ProductImportPreviewResult {
  readonly rowCount: number;
  readonly newCount: number;
  readonly alreadyImportedCount: number;
  readonly errorCount: number;
  readonly rows: readonly ProductImportRowResult[];
}

export interface ProductImportCommitResult {
  readonly batchId: string;
  readonly alreadyImported: boolean;
  readonly createdCount: number;
  readonly alreadyImportedCount: number;
}

export function previewProductImport(file: File): Promise<ProductImportPreviewResult> {
  const formData = new FormData();
  formData.set('file', file, file.name);

  return apiPostForm<ProductImportPreviewResult>('/api/inventory/import/products/preview', formData);
}

export function commitProductImport(file: File): Promise<ProductImportCommitResult> {
  const formData = new FormData();
  formData.set('file', file, file.name);

  return apiPostForm<ProductImportCommitResult>('/api/inventory/import/products/commit', formData);
}

/* ---------------------------------------------------------------------------
   Opening-stock import: ProductCode,WarehouseCode,Quantity,UnitCost
   --------------------------------------------------------------------------- */

export interface OpeningStockImportRowResult {
  readonly rowNumber: number;
  readonly productCode: string;
  readonly warehouseCode: string;
  readonly quantity: string;
  readonly unitCost: string;
  readonly errors: readonly string[];
}

export interface OpeningStockImportPreviewResult {
  readonly openingDate: string;
  readonly rowCount: number;
  readonly errorCount: number;
  readonly rows: readonly OpeningStockImportRowResult[];
}

export interface OpeningStockImportCommitResult {
  readonly batchId: string;
  readonly alreadyImported: boolean;
  readonly stockDocumentId: string | null;
  readonly documentNumber: string | null;
  readonly lineCount: number;
}

export function previewOpeningStockImport(
  file: File,
  openingDate: string,
): Promise<OpeningStockImportPreviewResult> {
  const formData = new FormData();
  formData.set('file', file, file.name);
  formData.set('openingDate', openingDate);

  return apiPostForm<OpeningStockImportPreviewResult>(
    '/api/inventory/import/opening-stock/preview',
    formData,
  );
}

export function commitOpeningStockImport(
  file: File,
  openingDate: string,
  note: string,
): Promise<OpeningStockImportCommitResult> {
  const formData = new FormData();
  formData.set('file', file, file.name);
  formData.set('openingDate', openingDate);
  formData.set('note', note);

  return apiPostForm<OpeningStockImportCommitResult>(
    '/api/inventory/import/opening-stock/commit',
    formData,
  );
}
