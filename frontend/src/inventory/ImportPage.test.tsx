import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import ImportPage from './ImportPage';
import {
  commitOpeningStockImport,
  commitProductImport,
  previewOpeningStockImport,
  previewProductImport,
} from './importApi';

vi.mock('./importApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./importApi')>()),
  previewProductImport: vi.fn(),
  commitProductImport: vi.fn(),
  previewOpeningStockImport: vi.fn(),
  commitOpeningStockImport: vi.fn(),
}));

const previewProductImportMock = vi.mocked(previewProductImport);
const commitProductImportMock = vi.mocked(commitProductImport);
const previewOpeningStockImportMock = vi.mocked(previewOpeningStockImport);
const commitOpeningStockImportMock = vi.mocked(commitOpeningStockImport);

function csvFile(name = 'products.csv'): File {
  return new File(['Code,Name,UnitCode,Barcode\nP-1,Product 1,U-1,\n'], name, { type: 'text/csv' });
}

describe('ImportPage — product import', () => {
  it('previews a file without offering to commit until the preview is clean', async () => {
    previewProductImportMock.mockResolvedValue({
      rowCount: 1,
      newCount: 1,
      alreadyImportedCount: 0,
      errorCount: 0,
      rows: [
        {
          rowNumber: 2,
          code: 'P-1',
          name: 'Product 1',
          unitCode: 'U-1',
          barcode: null,
          alreadyImported: false,
          errors: [],
        },
      ],
    });

    const user = userEvent.setup();
    renderWithProviders(<ImportPage />);

    const fileInput = screen.getByLabelText('CSV Dosyası', { selector: '#product-import-file' });
    const commitButton = screen.getAllByRole('button', { name: 'İçe Aktar' })[0]!;
    expect(commitButton).toBeDisabled();

    await user.upload(fileInput, csvFile());
    await user.click(screen.getAllByRole('button', { name: 'Önizle' })[0]!);

    await waitFor(() => expect(previewProductImportMock).toHaveBeenCalledOnce());
    await screen.findByText('P-1');
    expect(commitButton).toBeEnabled();
  });

  it('blocks commit while the preview still has row errors', async () => {
    previewProductImportMock.mockResolvedValue({
      rowCount: 1,
      newCount: 0,
      alreadyImportedCount: 0,
      errorCount: 1,
      rows: [
        {
          rowNumber: 2,
          code: '',
          name: 'Product 1',
          unitCode: 'U-1',
          barcode: null,
          alreadyImported: false,
          errors: ['Ürün kodu zorunludur.'],
        },
      ],
    });

    const user = userEvent.setup();
    renderWithProviders(<ImportPage />);

    await user.upload(screen.getByLabelText('CSV Dosyası', { selector: '#product-import-file' }), csvFile());
    await user.click(screen.getAllByRole('button', { name: 'Önizle' })[0]!);

    await screen.findByText('Ürün kodu zorunludur.');
    expect(screen.getAllByRole('button', { name: 'İçe Aktar' })[0]!).toBeDisabled();
  });

  it('commits and shows the created count on success', async () => {
    previewProductImportMock.mockResolvedValue({
      rowCount: 1,
      newCount: 1,
      alreadyImportedCount: 0,
      errorCount: 0,
      rows: [
        {
          rowNumber: 2,
          code: 'P-1',
          name: 'Product 1',
          unitCode: 'U-1',
          barcode: null,
          alreadyImported: false,
          errors: [],
        },
      ],
    });
    commitProductImportMock.mockResolvedValue({
      batchId: 'batch-1',
      alreadyImported: false,
      createdCount: 1,
      alreadyImportedCount: 0,
    });

    const user = userEvent.setup();
    renderWithProviders(<ImportPage />);

    await user.upload(screen.getByLabelText('CSV Dosyası', { selector: '#product-import-file' }), csvFile());
    await user.click(screen.getAllByRole('button', { name: 'Önizle' })[0]!);
    await screen.findByText('P-1');
    await user.click(screen.getAllByRole('button', { name: 'İçe Aktar' })[0]!);

    await waitFor(() => expect(commitProductImportMock).toHaveBeenCalledOnce());
    await screen.findByText('1 yeni ürün oluşturuldu.');
  });

  it('shows the already-imported message on a repeat commit', async () => {
    previewProductImportMock.mockResolvedValue({
      rowCount: 1,
      newCount: 1,
      alreadyImportedCount: 0,
      errorCount: 0,
      rows: [
        {
          rowNumber: 2,
          code: 'P-1',
          name: 'Product 1',
          unitCode: 'U-1',
          barcode: null,
          alreadyImported: false,
          errors: [],
        },
      ],
    });
    commitProductImportMock.mockResolvedValue({
      batchId: 'batch-1',
      alreadyImported: true,
      createdCount: 1,
      alreadyImportedCount: 0,
    });

    const user = userEvent.setup();
    renderWithProviders(<ImportPage />);

    await user.upload(screen.getByLabelText('CSV Dosyası', { selector: '#product-import-file' }), csvFile());
    await user.click(screen.getAllByRole('button', { name: 'Önizle' })[0]!);
    await screen.findByText('P-1');
    await user.click(screen.getAllByRole('button', { name: 'İçe Aktar' })[0]!);

    await screen.findByText('Bu dosya daha önce içe aktarılmış; hiçbir ürün tekrar oluşturulmadı.');
  });

  it('shows commit-time row errors returned by the server', async () => {
    previewProductImportMock.mockResolvedValue({
      rowCount: 1,
      newCount: 1,
      alreadyImportedCount: 0,
      errorCount: 0,
      rows: [
        {
          rowNumber: 2,
          code: 'P-1',
          name: 'Product 1',
          unitCode: 'U-1',
          barcode: null,
          alreadyImported: false,
          errors: [],
        },
      ],
    });
    commitProductImportMock.mockRejectedValue(
      new ApiError(400, 'Bazı satırlar geçersiz.', { row2: ['Bu ürün kodu kullanılıyor.'] }),
    );

    const user = userEvent.setup();
    renderWithProviders(<ImportPage />);

    await user.upload(screen.getByLabelText('CSV Dosyası', { selector: '#product-import-file' }), csvFile());
    await user.click(screen.getAllByRole('button', { name: 'Önizle' })[0]!);
    await screen.findByText('P-1');
    await user.click(screen.getAllByRole('button', { name: 'İçe Aktar' })[0]!);

    await screen.findByText('Bu ürün kodu kullanılıyor.');
  });
});

describe('ImportPage — opening-stock import', () => {
  function openingStockCsv(): File {
    return new File(
      ['ProductCode,WarehouseCode,Quantity,UnitCost\nP-1,,10,25\n'],
      'opening.csv',
      { type: 'text/csv' },
    );
  }

  it('requires an opening date and a note before allowing commit', async () => {
    previewOpeningStockImportMock.mockResolvedValue({
      openingDate: '2026-08-01',
      rowCount: 1,
      errorCount: 0,
      rows: [
        {
          rowNumber: 2,
          productCode: 'P-1',
          warehouseCode: '',
          quantity: '10',
          unitCost: '25',
          errors: [],
        },
      ],
    });

    const user = userEvent.setup();
    renderWithProviders(<ImportPage />);

    const previewButton = screen.getAllByRole('button', { name: 'Önizle' })[1]!;
    expect(previewButton).toBeDisabled();

    await user.upload(
      screen.getByLabelText('CSV Dosyası', { selector: '#opening-stock-import-file' }),
      openingStockCsv(),
    );
    await user.type(screen.getByLabelText('Açılış Tarihi'), '2026-08-01');
    expect(previewButton).toBeEnabled();

    await user.click(previewButton);
    await waitFor(() => expect(previewOpeningStockImportMock).toHaveBeenCalledOnce());
    await screen.findByText('P-1');

    const commitButton = screen.getByRole('button', { name: 'İçe Aktar ve Post Et' });
    expect(commitButton).toBeDisabled();

    await user.type(screen.getByLabelText('Not'), 'Test notu.');
    expect(commitButton).toBeEnabled();
  });

  it('posts the document and reports its number on commit', async () => {
    previewOpeningStockImportMock.mockResolvedValue({
      openingDate: '2026-08-01',
      rowCount: 1,
      errorCount: 0,
      rows: [
        {
          rowNumber: 2,
          productCode: 'P-1',
          warehouseCode: '',
          quantity: '10',
          unitCost: '25',
          errors: [],
        },
      ],
    });
    commitOpeningStockImportMock.mockResolvedValue({
      batchId: 'batch-2',
      alreadyImported: false,
      stockDocumentId: 'doc-1',
      documentNumber: 'OPN-20260801-ABC123',
      lineCount: 1,
    });

    const user = userEvent.setup();
    renderWithProviders(<ImportPage />);

    await user.upload(
      screen.getByLabelText('CSV Dosyası', { selector: '#opening-stock-import-file' }),
      openingStockCsv(),
    );
    await user.type(screen.getByLabelText('Açılış Tarihi'), '2026-08-01');
    await user.click(screen.getAllByRole('button', { name: 'Önizle' })[1]!);
    await screen.findByText('P-1');
    await user.type(screen.getByLabelText('Not'), 'Test notu.');
    await user.click(screen.getByRole('button', { name: 'İçe Aktar ve Post Et' }));

    await waitFor(() => expect(commitOpeningStockImportMock).toHaveBeenCalledOnce());
    const alert = await screen.findByText(/OPN-20260801-ABC123/);
    expect(within(alert.closest('div')!).getByText(/post edildi/)).toBeInTheDocument();
  });
});
