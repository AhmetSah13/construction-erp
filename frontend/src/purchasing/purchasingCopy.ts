/**
 * The words the Satın Alma module uses, in one place.
 *
 * Purchasing is spread across two technical modules — a goods receipt is an
 * inventory document, a supplier payment a finance one — but the person doing
 * the work is in a single job: malzeme geldi, borç doğdu, ödendi, gerekirse
 * iade edildi. Keeping the sentences here is what stops the workspace, the
 * menu, the lists and the forms from each explaining that job differently.
 *
 * Every line is one short sentence, in the vocabulary of a construction office:
 * no belge/aggregate/settlement, no English, no lifecycle jargon the reader has
 * to be taught before the screen makes sense.
 */

export const PURCHASING_INTRO =
  'Tedarikçilerden gelen malzemeleri, oluşan borcu ve yapılan ödemeleri buradan yönetin.';

export const GOODS_RECEIPT_HELP = 'Tedarikçiden depoya gelen malzemeleri kaydedin.';

export const SUPPLIER_PAYMENT_HELP = 'Tedarikçilere yapılan ödemeleri takip edin.';

export const SUPPLIER_RETURN_HELP = 'Depodan tedarikçiye geri gönderilen malzemeleri kaydedin.';

/**
 * The four steps of the job, in order. Rendered as a single quiet line on the
 * workspace so the reader can see that a payment belongs to a goods receipt
 * without being told anything about how the records are stored.
 */
export const PURCHASING_FLOW: readonly string[] = [
  'Mal girişi',
  'Tedarikçiye borç',
  'Ödeme',
  'Gerekirse iade',
];

/** Shown wherever a Draft record is listed as work that is not finished yet. */
export const DRAFT_WORK_HELP =
  'Taslak kayıtlar henüz stok, borç veya kasa hareketi oluşturmaz. Kesinleştirilene kadar iş bitmemiş sayılır.';
