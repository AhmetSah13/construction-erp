import type { StockMovementKind, StockMovementSourceType } from './stockApi';

/**
 * The words the Stok & Depo module uses, in one place.
 *
 * The same rule the Satın Alma copy follows: short sentences in the vocabulary
 * of a construction office. Nobody in a depot says "hareket kaydı" or "belge
 * satırı" — they say what came in, what went out to which site, and what is
 * left on the shelf.
 */

export const INVENTORY_INTRO =
  'Depolarınızdaki malzemeleri, kalan miktarları ve son stok hareketlerini buradan takip edin.';

export const STOCK_ON_HAND_HELP =
  'Her ürünün hangi depoda ne kadar kaldığı. Miktarı biten ürünler listede görünmez.';

export const STOCK_ACTIVITY_HELP = 'Depoya giren ve depodan çıkan son malzemeler.';

export const STOCK_SETUP_HELP =
  'Ürün, depo ve ölçü birimi tanımları ile ilk stok girişleri. Günlük işlerde nadiren gerekir.';

/**
 * Why a quantity moved, in Turkish.
 *
 * These are the labels the reader already sees on the screens the movement came
 * from, so a "Projeye çıkış" line here opens a page that calls itself the same
 * thing. `Reversal` is a correction of an earlier movement, not a new one.
 */
export const STOCK_MOVEMENT_KIND_LABELS_TR: Record<StockMovementKind, string> = {
  OpeningStock: 'Açılış stoku',
  CountAdjustment: 'Stok düzeltmesi',
  Purchase: 'Mal girişi',
  SupplierReturn: 'Tedarikçiye iade',
  ProjectIssue: 'Projeye çıkış',
  ProjectReturn: 'Projeden iade',
  Sale: 'Satış',
  CustomerReturn: 'Müşteri iadesi',
  Transfer: 'Depolar arası transfer',
  Reversal: 'Ters çevirme',
};

/**
 * The page that shows the record a movement came from.
 *
 * `null` where the product has no screen for that record yet: a warehouse
 * transfer and a stock count are posted by other flows, and a line that pretends
 * to be a link but leads nowhere is worse than plain text.
 */
const STOCK_MOVEMENT_SOURCE_ROUTES: Record<StockMovementSourceType, string | null> = {
  OpeningStock: '/inventory/opening-stock',
  Adjustment: '/inventory/adjustments',
  PurchaseReceipt: '/inventory/goods-receipts',
  SupplierReturn: '/inventory/supplier-returns',
  ProjectIssue: '/inventory/project-material-issues',
  ProjectReturn: '/inventory/project-material-returns',
  MaterialSale: '/inventory/material-sales',
  CustomerReturn: '/inventory/customer-returns',
  WarehouseTransfer: null,
  StockCount: null,
};

/** Where a movement's own record can be read, or `null` when it has no page. */
export function stockMovementSourceHref(
  sourceType: StockMovementSourceType,
  sourceDocumentId: string,
): string | null {
  const base = STOCK_MOVEMENT_SOURCE_ROUTES[sourceType];

  return base === null ? null : `${base}/${sourceDocumentId}`;
}
