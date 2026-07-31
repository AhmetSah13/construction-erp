/**
 * Sentences that must read identically wherever financial onboarding is shown.
 *
 * Two of them carry the product's most important claims and are repeated on
 * every relevant screen rather than paraphrased: what an opening entry is for,
 * and that a derived account balance is not a bank-confirmed one.
 */

export const OPENING_NATURE_NOTE =
  'Açılış kayıtları, sistem kullanılmaya başlanmadan önce var olan borç, alacak ve hesap ' +
  'tutarlarını sisteme taşır.';

export const DERIVED_SYSTEM_BALANCE_NOTE =
  'Sistem Bakiyesi, bu uygulamaya girilen açılış ve finans hareketlerinden hesaplanır. ' +
  'Banka tarafından doğrulanmış veya mutabakat yapılmış bakiye değildir.';

export const NEGATIVE_ACCOUNT_OPENING_HINT =
  'Negatif tutar, hesabın sistem başlangıcındaki eksi operasyonel konumunu gösterir.';

export const OPENING_POST_CONFIRMATION =
  'Bu açılış kaydı kesinleştirilecek ve finansal hareketlere dahil edilecektir. ' +
  'Kesinleşen kayıt doğrudan düzenlenemez.';

export const OPENING_PARTY_REVERSE_CONFIRMATION =
  'Bu açılış kaydı için eşit tutarda ters kayıt oluşturulacak. Aktif ödeme veya tahsilat varsa ' +
  'önce bu işlemlerin ters çevrilmesi gerekir.';

export const OPENING_ACCOUNT_REVERSE_CONFIRMATION =
  'Bu hesap açılış tutarı ters çevrilecek. Sistem Bakiyesi buna göre yeniden hesaplanacaktır.';

export const OPENING_REPLACEMENT_NOTE =
  'Ters çevrilmiş bir açılış kaydının yerine yeni bir kayıt oluşturuyorsunuz. Alanlar kolaylık ' +
  'olsun diye eski kayıttan dolduruldu; eski kayıt değiştirilmez ve yeni kayıt taslak olarak ' +
  'oluşturulur.';

export const ACCOUNT_OPENING_NOT_SETTLEABLE_NOTE =
  'Kasa / Banka açılış tutarları ödeme veya tahsilat ile kapatılmaz. Bu tutar hesabın Sistem ' +
  'Bakiyesine doğrudan yansır.';

/** Shown on the supplier statement and payment screens. */
export const SUPPLIER_OPENING_SETTLEMENT_NOTE =
  'Açılış borcuna yapılan ödemeler proje maliyetini değiştirmez; yalnızca açılış borcunun kalan ' +
  'tutarını azaltır.';

export const CUSTOMER_OPENING_SETTLEMENT_NOTE =
  'Açılış alacağından yapılan tahsilatlar net müşteri alacağını değiştirmez; yalnızca açılış ' +
  'alacağının kalan tutarını azaltır.';

/** The account summary's two headline figures, explained where they are shown. */
export const NET_OPERATIONAL_MOVEMENT_NOTE =
  'Net Operasyonel Hareket, açılış bakiyesini içermez; yalnızca tahsilat, ödeme ve ters kayıt ' +
  'hareketlerinin net toplamıdır.';

export const PROJECT_SUPPLIER_POSITION_NOTE =
  'Açılış borcu yeni bir proje gideri değildir; Net Proje Maliyetine eklenmez ve ayrı gösterilir.';

export const PROJECT_CUSTOMER_POSITION_NOTE =
  'Açılış alacağı yeni bir gelir kaydı değildir; Net Müşteri Alacağına eklenmez ve ayrı ' +
  'gösterilir.';
