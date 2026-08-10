import { matchPath } from 'react-router-dom';

import type { BackTarget } from './backTarget';

/**
 * What a route is, from the reader's point of view.
 *
 * `workspace` routes are the places the menu can reach in one click: they are
 * the top of a path, so they have nowhere to go "back" to. Everything else is
 * somewhere the reader went *into*, and must offer the way out (UX-01).
 */
export type RouteKind = 'workspace' | 'list' | 'create' | 'detail' | 'edit' | 'action';

/**
 * One route family: a list and the create/detail/edit routes that hang off it.
 *
 * Every module in this application is shaped the same way — `/things`,
 * `/things/new`, `/things/:id`, `/things/:id/edit` — so the family is declared
 * once and the four routes are derived from it. That is what keeps a new screen
 * from silently arriving without a way back: the family, not the page, owns the
 * navigation contract.
 *
 * The labels are whole Turkish phrases rather than nouns a component glues a
 * suffix onto, because the case ending depends on the word it attaches to.
 */
export interface RouteFamily {
  /** The sidebar module the family lives in; `null` for standalone destinations. */
  readonly module: string | null;
  /** The list route, e.g. `/inventory/warehouses`. */
  readonly base: string;
  /** What the list is called, e.g. "Depolar". */
  readonly title: string;
  /** The way back to the list, e.g. "Depolara dön". */
  readonly toList: string;
  /** The way back to one record, e.g. "Depo detayına dön". */
  readonly toDetail: string;
}

export const ROUTE_FAMILIES: readonly RouteFamily[] = [
  {
    module: null,
    base: '/projects',
    title: 'Projeler',
    toList: 'Projelere dön',
    toDetail: 'Proje detayına dön',
  },
  {
    module: null,
    base: '/parties',
    title: 'Cariler',
    toList: 'Carilere dön',
    toDetail: 'Cari detayına dön',
  },
  {
    module: 'Satın Alma',
    base: '/inventory/goods-receipts',
    title: 'Mal Girişleri',
    toList: 'Mal Girişlerine dön',
    toDetail: 'Mal girişi detayına dön',
  },
  {
    module: 'Satın Alma',
    base: '/inventory/supplier-returns',
    title: 'Tedarikçi İadeleri',
    toList: 'Tedarikçi İadelerine dön',
    toDetail: 'Tedarikçi iadesi detayına dön',
  },
  {
    module: 'Satın Alma',
    base: '/payments',
    title: 'Tedarikçi Ödemeleri',
    toList: 'Tedarikçi Ödemelerine dön',
    toDetail: 'Ödeme detayına dön',
  },
  {
    module: 'Stok & Depo',
    base: '/inventory/products',
    title: 'Ürünler',
    toList: 'Ürünlere dön',
    toDetail: 'Ürün detayına dön',
  },
  {
    module: 'Stok & Depo',
    base: '/inventory/warehouses',
    title: 'Depolar',
    toList: 'Depolara dön',
    toDetail: 'Depo detayına dön',
  },
  {
    module: 'Stok & Depo',
    base: '/inventory/units-of-measure',
    title: 'Ölçü Birimleri',
    toList: 'Ölçü Birimlerine dön',
    toDetail: 'Ölçü birimi detayına dön',
  },
  {
    module: 'Stok & Depo',
    base: '/inventory/adjustments',
    title: 'Stok Düzeltmeleri',
    toList: 'Stok Düzeltmelerine dön',
    toDetail: 'Stok düzeltmesi detayına dön',
  },
  {
    module: 'Stok & Depo',
    base: '/inventory/project-material-issues',
    title: 'Projeye Malzeme Çıkışı',
    toList: 'Projeye Malzeme Çıkışlarına dön',
    toDetail: 'Malzeme çıkışı detayına dön',
  },
  {
    module: 'Stok & Depo',
    base: '/inventory/project-material-returns',
    title: 'Projeden Malzeme İadesi',
    toList: 'Projeden Malzeme İadelerine dön',
    toDetail: 'Malzeme iadesi detayına dön',
  },
  {
    module: 'Stok & Depo',
    base: '/inventory/opening-stock',
    title: 'Açılış Stoku',
    toList: 'Açılış Stoklarına dön',
    toDetail: 'Açılış stoku detayına dön',
  },
  {
    module: 'Finans',
    base: '/financial-accounts',
    title: 'Finansal Hesaplar',
    toList: 'Finansal Hesaplara dön',
    toDetail: 'Hesap detayına dön',
  },
  {
    module: 'Finans',
    base: '/expenses',
    title: 'Giderler',
    toList: 'Giderlere dön',
    toDetail: 'Gider detayına dön',
  },
  {
    module: 'Finans',
    base: '/opening-entries',
    title: 'Açılış Kayıtları',
    toList: 'Açılış Kayıtlarına dön',
    toDetail: 'Açılış kaydı detayına dön',
  },
  {
    module: 'Satış',
    base: '/inventory/material-sales',
    title: 'Malzeme Satışları',
    toList: 'Malzeme Satışlarına dön',
    toDetail: 'Malzeme satışı detayına dön',
  },
  {
    module: 'Satış',
    base: '/inventory/customer-returns',
    title: 'Müşteri İadeleri',
    toList: 'Müşteri İadelerine dön',
    toDetail: 'Müşteri iadesi detayına dön',
  },
  {
    module: 'Satış',
    base: '/customer-receivables',
    title: 'Müşteri Alacakları',
    toList: 'Müşteri Alacaklarına dön',
    toDetail: 'Alacak detayına dön',
  },
  {
    module: 'Satış',
    base: '/customer-collections',
    title: 'Müşteri Tahsilatları',
    toList: 'Müşteri Tahsilatlarına dön',
    toDetail: 'Tahsilat detayına dön',
  },
];

/** One route in the application, with the policy for how a reader leaves it. */
export interface RouteEntry {
  /** The path pattern exactly as `App.tsx` declares it, with a leading slash. */
  readonly path: string;
  readonly kind: RouteKind;
  readonly module: string | null;
  /**
   * Where this route's back link goes when the reader arrived without an origin
   * — a bookmark, a pasted address, a refresh. `null` only for routes at the top
   * of a path, which the menu itself reaches.
   */
  readonly back: ((params: Readonly<Record<string, string | undefined>>) => BackTarget) | null;
}

function familyRoutes(family: RouteFamily): readonly RouteEntry[] {
  const toList: BackTarget = { to: family.base, label: family.toList };

  return [
    { path: family.base, kind: 'list', module: family.module, back: null },
    { path: `${family.base}/new`, kind: 'create', module: family.module, back: () => toList },
    { path: `${family.base}/:id`, kind: 'detail', module: family.module, back: () => toList },
    {
      path: `${family.base}/:id/edit`,
      kind: 'edit',
      module: family.module,
      // Editing belongs to one record, so the record's own page is the parent —
      // not the list the reader may never have been on.
      back: (params) =>
        params.id === undefined
          ? toList
          : { to: `${family.base}/${params.id}`, label: family.toDetail },
    },
  ];
}

/**
 * Every user-facing route, in the order `App.tsx` declares them.
 *
 * `App.tsx` and this table are checked against each other by
 * `routeMeta.test.ts`: a route added to one and not the other fails the build,
 * which is what stops a new deep page from shipping without a way back.
 */
export const ROUTE_TABLE: readonly RouteEntry[] = [
  { path: '/', kind: 'workspace', module: null, back: null },
  // The Satın Alma landing screen. Reached in one click from the menu, so like
  // the dashboard it is the top of a path and has nowhere to go back to.
  { path: '/purchasing', kind: 'workspace', module: 'Satın Alma', back: null },
  // The Stok & Depo landing screen. Its address is the prefix of the module's
  // own screens, but it is still a destination of its own: reached in one click
  // from the menu, and the top of a path.
  { path: '/inventory', kind: 'workspace', module: 'Stok & Depo', back: null },
  ...ROUTE_FAMILIES.flatMap(familyRoutes),
  // Reached straight from the menu's "Kurulum" group, so it is the top of its
  // own path rather than somewhere the reader went into.
  { path: '/inventory/import', kind: 'workspace', module: 'Stok & Depo', back: null },
];

/** The declared route for a concrete address, or `null` for an unknown one. */
export function routeEntryFor(pathname: string): RouteEntry | null {
  for (const entry of ROUTE_TABLE) {
    if (matchPath({ path: entry.path, end: true }, pathname) !== null) {
      return entry;
    }
  }

  return null;
}

/**
 * The canonical parent of an address: where its back link goes when the
 * application did not record where the reader came from.
 */
export function canonicalBackFor(pathname: string): BackTarget | null {
  for (const entry of ROUTE_TABLE) {
    const match = matchPath({ path: entry.path, end: true }, pathname);

    if (match !== null) {
      return entry.back === null ? null : entry.back(match.params);
    }
  }

  return null;
}
