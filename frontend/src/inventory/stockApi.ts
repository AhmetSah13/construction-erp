import { apiGet, toQueryString } from '../api/http';
import type { PagedResult } from '../api/pagination';

/**
 * The read side of the stock ledger.
 *
 * Every figure here is derived by the server from posted movement rows — the UI
 * never adds quantities up itself. `on-hand` and `value` are deliberately not
 * paginated: they return every product/warehouse pair that holds stock, which is
 * what makes a total computed over them a company figure rather than "the first
 * page of one".
 */

/** One product in one warehouse, and how much of it is there right now. */
export interface StockOnHand {
  readonly productId: string;
  readonly productCode: string;
  readonly productName: string;
  readonly unitOfMeasureId: string;
  readonly unitOfMeasureCode: string;
  /** Decimal places the unit is counted in: 0 for ADET, 3 for KG. */
  readonly quantityScale: number;
  readonly warehouseId: string;
  readonly warehouseCode: string;
  readonly warehouseName: string;
  readonly onHandQuantity: number;
}

/** The same pair with the money behind it. Only meaningful once valuation is active. */
export interface StockValue extends StockOnHand {
  readonly onHandValue: number;
  readonly currency: string;
  /** Value divided by quantity, for display only. `null` at zero quantity. */
  readonly averageUnitCost: number | null;
}

/** Whether the company has started valuing its stock, and from when. */
export interface StockValuationStatus {
  readonly isActivated: boolean;
  readonly activeOpeningId: string | null;
  readonly activeOpeningNumber: string | null;
  readonly cutoverAtUtc: string | null;
}

/** Why a quantity moved. The wire value stays the English enum name. */
export type StockMovementKind =
  | 'OpeningStock'
  | 'CountAdjustment'
  | 'Purchase'
  | 'SupplierReturn'
  | 'ProjectIssue'
  | 'ProjectReturn'
  | 'Sale'
  | 'CustomerReturn'
  | 'Transfer'
  | 'Reversal';

/** The record the movement came from, which is also the page that shows it. */
export type StockMovementSourceType =
  | 'OpeningStock'
  | 'Adjustment'
  | 'PurchaseReceipt'
  | 'SupplierReturn'
  | 'ProjectIssue'
  | 'ProjectReturn'
  | 'MaterialSale'
  | 'CustomerReturn'
  | 'WarehouseTransfer'
  | 'StockCount';

export interface StockMovement {
  readonly id: string;
  readonly productId: string;
  readonly productCode: string;
  readonly productName: string;
  readonly unitOfMeasureId: string;
  readonly unitOfMeasureCode: string;
  readonly warehouseId: string;
  readonly warehouseCode: string;
  readonly warehouseName: string;
  /** Positive into the warehouse, negative out of it. */
  readonly signedQuantity: number;
  readonly kind: StockMovementKind;
  readonly sourceType: StockMovementSourceType;
  readonly sourceDocumentId: string;
  readonly sourceLineId: string;
  readonly sourceLeg: 'Primary' | 'TransferOut' | 'TransferIn';
  readonly documentDate: string;
  readonly postedAtUtc: string;
  readonly reversalOfStockMovementId: string | null;
}

export interface StockSummaryParams {
  readonly productId?: string;
  readonly warehouseId?: string;
  readonly includeZero?: boolean;
}

export interface StockMovementListParams {
  readonly productId?: string;
  readonly warehouseId?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export function listStockOnHand(params: StockSummaryParams = {}): Promise<readonly StockOnHand[]> {
  return apiGet<readonly StockOnHand[]>(
    `/api/inventory/stock/on-hand${toQueryString({ ...params })}`,
  );
}

export function listStockValue(params: StockSummaryParams = {}): Promise<readonly StockValue[]> {
  return apiGet<readonly StockValue[]>(`/api/inventory/stock/value${toQueryString({ ...params })}`);
}

export function getStockValuationStatus(): Promise<StockValuationStatus> {
  return apiGet<StockValuationStatus>('/api/inventory/stock-valuation-openings/status');
}

export function listStockMovements(
  params: StockMovementListParams,
): Promise<PagedResult<StockMovement>> {
  return apiGet<PagedResult<StockMovement>>(
    `/api/inventory/stock/movements${toQueryString({ ...params })}`,
  );
}

/**
 * A quantity as the warehouse counts it: grouped thousands, and no more decimals
 * than its unit actually has. 3000 ADET reads "3.000", not "3000,000".
 */
export function formatQuantity(quantity: number, scale: number): string {
  return quantity.toLocaleString('tr-TR', {
    minimumFractionDigits: 0,
    maximumFractionDigits: Math.min(Math.max(scale, 0), 6),
  });
}
