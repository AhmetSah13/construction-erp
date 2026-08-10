import {
  Banknote,
  BookOpen,
  Boxes,
  Building2,
  ClipboardList,
  HandCoins,
  HardHat,
  Landmark,
  LayoutDashboard,
  Package,
  PackageX,
  PiggyBank,
  ReceiptText,
  Ruler,
  ShoppingBag,
  ShoppingCart,
  Store,
  Truck,
  UploadCloud,
  Users,
  Wallet,
  Warehouse,
  type LucideIcon,
} from 'lucide-react';

export interface NavigationItem {
  readonly to: string;
  /** What the user reads. Turkish, and free of technical vocabulary. */
  readonly label: string;
  readonly icon: LucideIcon;
  /** `true` only for the dashboard, whose path is a prefix of every other route. */
  readonly end: boolean;
}

export interface NavigationSetupGroup {
  readonly title: string;
  readonly items: readonly NavigationItem[];
}

export interface NavigationGroup {
  /**
   * A named group is a *module*: one collapsible row in the menu. `null` marks a
   * cluster of standalone destinations that are always visible, with no header
   * of their own — Genel Bakış, Projeler and Cariler are reached in one click,
   * not two.
   */
  readonly title: string | null;
  /** The module's own icon, so a collapsed module row aligns with a direct link. */
  readonly icon?: LucideIcon;
  /**
   * The module's own workspace, if it has one.
   *
   * A module with a landing is a *place*, not just a folder: its name is a link
   * that goes there, and the chevron beside it becomes a separate control for
   * the screens underneath. Without one the whole row stays a plain disclosure,
   * which is what the modules that have no workspace yet still do.
   *
   * Finans and Satış are expected to gain one later; adding the route here and
   * to `ROUTE_TABLE` is all the menu needs.
   */
  readonly landing?: string;
  /**
   * Set when the workspace's address is also the prefix of the module's own
   * screens — `/inventory` and `/inventory/products`.
   *
   * Without it the landing would claim every screen underneath it, and the
   * module's name would read as the current page while the reader is two levels
   * down. `/purchasing` needs nothing here: no screen lives under it.
   */
  readonly landingEnd?: boolean;
  readonly items: readonly NavigationItem[];
  /**
   * One-time or occasional setup tools (opening records, import) that belong to
   * this group but must not compete with its daily entries for attention.
   * Rendered collapsed by default; omitted entirely from the collapsed icon rail.
   */
  readonly setup?: NavigationSetupGroup;
}

/**
 * The single description of the main menu, shared by the desktop sidebar and the
 * mobile drawer so the two can never disagree.
 *
 * The labels are the product's vocabulary, not the codebase's: the domain model
 * calls a counterparty a "Party", but nobody in a construction office does. It
 * is a "Cari" here, and the URL keeps the technical name.
 *
 * Groups follow the business workflow the person doing the work is in, not the
 * document/entity type behind the screen: receiving goods and paying for them
 * are both "Satın Alma", even though one is an inventory document and the other
 * a Finance one (UX-01).
 *
 * Read top to bottom, the named groups plus the standalone links are the seven
 * parts of the business. That is the number the reader should have to hold —
 * every individual screen lives inside one of them, one level down.
 */
export const NAVIGATION: readonly NavigationGroup[] = [
  {
    title: null,
    items: [
      { to: '/', label: 'Genel Bakış', icon: LayoutDashboard, end: true },
      { to: '/projects', label: 'Projeler', icon: Building2, end: false },
    ],
  },
  {
    title: 'Satın Alma',
    icon: ShoppingBag,
    // Clicking the module's name opens the work, not the first document table
    // that happens to belong to it (UX-02).
    landing: '/purchasing',
    items: [
      { to: '/inventory/goods-receipts', label: 'Mal Girişleri', icon: Truck, end: false },
      {
        to: '/inventory/supplier-returns',
        label: 'Tedarikçi İadeleri',
        icon: PackageX,
        end: false,
      },
      { to: '/payments', label: 'Tedarikçi Ödemeleri', icon: Banknote, end: false },
    ],
  },
  {
    title: 'Stok & Depo',
    icon: Boxes,
    // The module's name opens what is in the warehouse, not the Ürünler table
    // it happens to start with (UX-03A). Its screens sit under the same address,
    // so the landing has to match exactly.
    landing: '/inventory',
    landingEnd: true,
    items: [
      { to: '/inventory/products', label: 'Ürünler', icon: Package, end: false },
      { to: '/inventory/warehouses', label: 'Depolar', icon: Warehouse, end: false },
      { to: '/inventory/units-of-measure', label: 'Ölçü Birimleri', icon: Ruler, end: false },
      { to: '/inventory/adjustments', label: 'Stok Düzeltmeleri', icon: ClipboardList, end: false },
      {
        to: '/inventory/project-material-issues',
        label: 'Projeye Malzeme Çıkışı',
        icon: HardHat,
        end: false,
      },
      {
        to: '/inventory/project-material-returns',
        label: 'Projeden Malzeme İadesi',
        icon: PackageX,
        end: false,
      },
    ],
    setup: {
      title: 'Kurulum',
      items: [
        { to: '/inventory/opening-stock', label: 'Açılış Stoku', icon: BookOpen, end: false },
        { to: '/inventory/import', label: 'İçe Aktarma', icon: UploadCloud, end: false },
      ],
    },
  },
  {
    title: null,
    items: [{ to: '/parties', label: 'Cariler', icon: Users, end: false }],
  },
  {
    title: 'Finans',
    icon: Landmark,
    items: [
      { to: '/financial-accounts', label: 'Finansal Hesaplar', icon: Wallet, end: false },
      { to: '/expenses', label: 'Giderler', icon: ReceiptText, end: false },
    ],
    setup: {
      title: 'Kurulum',
      items: [{ to: '/opening-entries', label: 'Açılış Kayıtları', icon: BookOpen, end: false }],
    },
  },
  {
    title: 'Satış',
    icon: Store,
    items: [
      {
        to: '/inventory/material-sales',
        label: 'Malzeme Satışları',
        icon: ShoppingCart,
        end: false,
      },
      { to: '/inventory/customer-returns', label: 'Müşteri İadeleri', icon: PackageX, end: false },
      { to: '/customer-receivables', label: 'Müşteri Alacakları', icon: HandCoins, end: false },
      { to: '/customer-collections', label: 'Müşteri Tahsilatları', icon: PiggyBank, end: false },
    ],
  },
];

/** The page title shown in the header, keyed by the route the reader is on. */
const PAGE_TITLES: readonly (readonly [string, string])[] = [
  ['/purchasing', 'Satın Alma'],
  ['/projects', 'Projeler'],
  ['/parties', 'Cariler'],
  ['/financial-accounts', 'Finansal Hesaplar'],
  ['/expenses', 'Giderler'],
  ['/payments', 'Tedarikçi Ödemeleri'],
  ['/customer-receivables', 'Müşteri Alacakları'],
  ['/customer-collections', 'Müşteri Tahsilatları'],
  ['/opening-entries', 'Açılış Kayıtları'],
  ['/inventory/products', 'Ürünler'],
  ['/inventory/units-of-measure', 'Ölçü Birimleri'],
  ['/inventory/warehouses', 'Depolar'],
  ['/inventory/opening-stock', 'Açılış Stoku'],
  ['/inventory/adjustments', 'Stok Düzeltmeleri'],
  ['/inventory/goods-receipts', 'Mal Girişleri'],
  ['/inventory/supplier-returns', 'Tedarikçi İadeleri'],
  ['/inventory/project-material-issues', 'Projeye Malzeme Çıkışı'],
  ['/inventory/project-material-returns', 'Projeden Malzeme İadesi'],
  ['/inventory/material-sales', 'Malzeme Satışları'],
  ['/inventory/customer-returns', 'Müşteri İadeleri'],
  ['/inventory/import', 'İçe Aktarma'],
  // Last, so it is the fallback for the module's own workspace rather than a
  // prefix that would claim every `/inventory/...` screen above it.
  ['/inventory', 'Stok & Depo'],
];

/**
 * Whether a path is "inside" a destination, matching how `NavLink` decides it is
 * active: `/projects/new` belongs to `/projects`, but `/projects` must not claim
 * a route that merely starts with the same letters.
 */
function itemHoldsPath(item: NavigationItem, pathname: string): boolean {
  if (item.end) {
    return pathname === item.to;
  }

  return pathname === item.to || pathname.startsWith(`${item.to}/`);
}

/** Whether the reader is on this module's own workspace. */
export function landingHoldsPath(group: NavigationGroup, pathname: string): boolean {
  if (group.landing === undefined) {
    return false;
  }

  if (pathname === group.landing) {
    return true;
  }

  return group.landingEnd !== true && pathname.startsWith(`${group.landing}/`);
}

/**
 * Whether the reader's current page lives in this module — its workspace, its
 * screens or its setup entries. This is what opens the module the reader
 * deep-links into, so the landing has to count too.
 */
export function groupHoldsPath(group: NavigationGroup, pathname: string): boolean {
  return (
    landingHoldsPath(group, pathname) ||
    group.items.some((item) => itemHoldsPath(item, pathname)) ||
    (group.setup?.items.some((item) => itemHoldsPath(item, pathname)) ?? false)
  );
}

/** Whether the current page is one of this module's collapsed setup entries. */
export function setupHoldsPath(group: NavigationGroup, pathname: string): boolean {
  return group.setup?.items.some((item) => itemHoldsPath(item, pathname)) ?? false;
}

/**
 * The module the reader is currently inside, or `null` on a standalone
 * destination (Genel Bakış, Projeler, Cariler) that belongs to no module.
 */
export function activeGroupTitleFor(pathname: string): string | null {
  const match = NAVIGATION.find((group) => group.title !== null && groupHoldsPath(group, pathname));

  return match?.title ?? null;
}

/**
 * The title for a path, including its detail and form routes: `/projects/new`
 * is still "Projeler".
 */
export function pageTitleFor(pathname: string): string {
  const match = PAGE_TITLES.find(
    ([prefix]) => pathname === prefix || pathname.startsWith(`${prefix}/`),
  );

  return match?.[1] ?? 'Genel Bakış';
}
