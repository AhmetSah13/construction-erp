/**
 * Sentences that must read identically wherever customer finance is shown.
 *
 * The nature note is the important one: a CustomerReceivable is an operational
 * record of what a customer owes, not an invoice and not a legal accounting
 * document. Repeating that in one place keeps a screen from quietly implying
 * otherwise.
 */

export const RECEIVABLE_NATURE_NOTE =
  'Bu kayıt operasyonel müşteri alacağını temsil eder; fatura veya yasal muhasebe belgesi değildir.';

export const RECEIVABLE_POST_CONFIRMATION =
  'Bu alacak kesinleştirilecek ve müşteri alacağı hareketi oluşturulacak. ' +
  'Kesinleşen kayıt doğrudan düzenlenemez.';

export const RECEIVABLE_REVERSE_CONFIRMATION =
  'Bu alacak için eşit tutarda ters kayıt oluşturulacak. Orijinal kayıt silinmeyecek ve ' +
  'finansal geçmiş korunacaktır.';

export const RECEIVABLE_REVERSE_BLOCKED_NOTE =
  'Bu alacak için kesinleşmiş tahsilat bulunduğundan kayıt ters çevrilemez. ' +
  'Önce ilgili tahsilatları ters çevirin.';

export const COLLECTION_POST_CONFIRMATION =
  'Bu tahsilat kesinleştirilecek. Müşteri alacağı azalacak ve seçilen finansal hesap üzerinde ' +
  'giriş hareketi oluşacaktır. Kesinleşen tahsilat doğrudan düzenlenemez.';

export const COLLECTION_REVERSE_CONFIRMATION =
  'Bu tahsilat için eşit tutarda ters kayıt oluşturulacak. Müşteri alacağı yeniden artacak ve ' +
  'finansal geçmiş korunacaktır.';

export const CUSTOMER_STATEMENT_BALANCE_NOTE =
  'Pozitif bakiye, müşterinin işletmeye olan borcunu gösterir.';

export const PROJECT_RECEIVABLE_SUMMARY_NOTE =
  'Tahsilatlar net alacak kaydını değiştirmez; müşteriden kalan tahsil edilecek tutarı azaltır.';
