import {
  Banknote,
  BookOpen,
  Building2,
  ClipboardList,
  HandCoins,
  HardHat,
  LayoutDashboard,
  Package,
  PackageX,
  PiggyBank,
  ReceiptText,
  Ruler,
  ShoppingCart,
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

export interface NavigationGroup {
  /** `null` for the top group, which needs no heading above it. */
  readonly title: string | null;
  readonly items: readonly NavigationItem[];
}

/**
 * The single description of the main menu, shared by the desktop sidebar and the
 * mobile drawer so the two can never disagree.
 *
 * The labels are the product's vocabulary, not the codebase's: the domain model
 * calls a counterparty a "Party", but nobody in a construction office does. It
 * is a "Cari" here, and the URL keeps the technical name.
 */
export const NAVIGATION: readonly NavigationGroup[] = [
  {
    title: null,
    items: [
      { to: '/', label: 'Genel Bakış', icon: LayoutDashboard, end: true },
      { to: '/projects', label: 'Projeler', icon: Building2, end: false },
      { to: '/parties', label: 'Cariler', icon: Users, end: false },
    ],
  },
  {
    title: 'Finans',
    items: [
      { to: '/financial-accounts', label: 'Finansal Hesaplar', icon: Wallet, end: false },
      { to: '/expenses', label: 'Giderler', icon: ReceiptText, end: false },
      { to: '/payments', label: 'Tedarikçi Ödemeleri', icon: Banknote, end: false },
      { to: '/customer-receivables', label: 'Müşteri Alacakları', icon: HandCoins, end: false },
      { to: '/customer-collections', label: 'Müşteri Tahsilatları', icon: PiggyBank, end: false },
      // Onboarding sits last in the Finance group: it is used once at the start
      // and rarely afterwards, so it must not crowd the daily entries above it.
      // One entry covers all three opening types; the type is a field, not a page.
      { to: '/opening-entries', label: 'Açılış Kayıtları', icon: BookOpen, end: false },
    ],
  },
  {
    title: 'Envanter',
    items: [
      { to: '/inventory/products', label: 'Ürünler', icon: Package, end: false },
      { to: '/inventory/units-of-measure', label: 'Ölçü Birimleri', icon: Ruler, end: false },
      { to: '/inventory/warehouses', label: 'Depolar', icon: Warehouse, end: false },
      { to: '/inventory/opening-stock', label: 'Açılış Stoku', icon: BookOpen, end: false },
      { to: '/inventory/adjustments', label: 'Stok Düzeltmeleri', icon: ClipboardList, end: false },
      { to: '/inventory/goods-receipts', label: 'Mal Girişleri', icon: Truck, end: false },
      { to: '/inventory/supplier-returns', label: 'Tedarikçi İadeleri', icon: PackageX, end: false },
      {
        to: '/inventory/project-material-issues',
        label: 'Proje Malzeme Çıkışları',
        icon: HardHat,
        end: false,
      },
      {
        to: '/inventory/project-material-returns',
        label: 'Proje Malzeme İadeleri',
        icon: PackageX,
        end: false,
      },
      {
        to: '/inventory/material-sales',
        label: 'Malzeme Satışları',
        icon: ShoppingCart,
        end: false,
      },
      {
        to: '/inventory/customer-returns',
        label: 'Müşteri İadeleri',
        icon: PackageX,
        end: false,
      },
      // Import sits last: a one-time or occasional migration tool, not a daily entry.
      { to: '/inventory/import', label: 'İçe Aktarma', icon: UploadCloud, end: false },
    ],
  },
];

/** The page title shown in the header, keyed by the route the reader is on. */
const PAGE_TITLES: readonly (readonly [string, string])[] = [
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
  ['/inventory/project-material-issues', 'Proje Malzeme Çıkışları'],
  ['/inventory/project-material-returns', 'Proje Malzeme İadeleri'],
  ['/inventory/material-sales', 'Malzeme Satışları'],
  ['/inventory/customer-returns', 'Müşteri İadeleri'],
  ['/inventory/import', 'İçe Aktarma'],
];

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
