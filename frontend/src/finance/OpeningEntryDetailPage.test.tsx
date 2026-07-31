import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import { renderWithProviders } from '../test/renderWithProviders';
import OpeningEntryDetailPage from './OpeningEntryDetailPage';
import {
  getOpeningEntry,
  getOpeningEntrySettlementSummary,
  postOpeningEntry,
  reverseOpeningEntry,
  type OpeningEntry,
  type OpeningEntrySettlementSummary,
} from './openingEntriesApi';

vi.mock('./openingEntriesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./openingEntriesApi')>()),
  getOpeningEntry: vi.fn(),
  getOpeningEntrySettlementSummary: vi.fn(),
  postOpeningEntry: vi.fn(),
  reverseOpeningEntry: vi.fn(),
}));

const supplierPosted: OpeningEntry = {
  id: 'opening-1',
  openingNumber: 'OPN-SUP-1',
  type: 'SupplierPayable',
  partyId: 'party-1',
  partyDisplayName: 'Anadolu Yapı',
  financialAccountId: null,
  financialAccountCode: null,
  financialAccountName: null,
  projectId: 'project-1',
  projectCode: 'SITE-1',
  projectName: 'Kadıköy Rezidans',
  openingDate: '2026-01-01',
  description: 'Devreden tedarikçi borcu',
  amount: 100_000,
  currency: 'TRY',
  status: 'Posted',
  reversalOfOpeningEntryId: null,
  createdAtUtc: '2026-07-31T09:00:00Z',
  updatedAtUtc: '2026-07-31T10:00:00Z',
  postedAtUtc: '2026-07-31T10:00:00Z',
  reversedAtUtc: null,
};

const customerPosted: OpeningEntry = {
  ...supplierPosted,
  id: 'opening-2',
  openingNumber: 'OPN-CUS-1',
  type: 'CustomerReceivable',
};

const accountPosted: OpeningEntry = {
  ...supplierPosted,
  id: 'opening-3',
  openingNumber: 'OPN-ACC-1',
  type: 'FinancialAccountBalance',
  partyId: null,
  partyDisplayName: null,
  projectId: null,
  projectCode: null,
  projectName: null,
  financialAccountId: 'account-1',
  financialAccountCode: 'BANK-1',
  financialAccountName: 'Ziraat',
  amount: 50_000,
};

const draft: OpeningEntry = {
  ...supplierPosted,
  id: 'opening-4',
  openingNumber: 'OPN-DRAFT-1',
  status: 'Draft',
  postedAtUtc: null,
};

const reversed: OpeningEntry = {
  ...supplierPosted,
  id: 'opening-5',
  openingNumber: 'OPN-REV-1',
  status: 'Reversed',
  reversedAtUtc: '2026-07-31T12:00:00Z',
};

const supplierSettlement: OpeningEntrySettlementSummary = {
  financialOpeningEntryId: supplierPosted.id,
  type: 'SupplierPayable',
  openingAmount: 100_000,
  postedPaymentAmount: 40_000,
  postedCollectionAmount: 0,
  remainingAmount: 60_000,
  isFullySettled: false,
  currency: 'TRY',
};

function renderDetail(id: string) {
  return renderWithProviders(<OpeningEntryDetailPage />, {
    route: `/opening-entries/${id}`,
    path: '/opening-entries/:id',
  });
}

describe('OpeningEntryDetailPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    vi.mocked(getOpeningEntry).mockResolvedValue(supplierPosted);
    vi.mocked(getOpeningEntrySettlementSummary).mockResolvedValue(supplierSettlement);
  });

  it('shows the entry with Turkish labels and the onboarding explanation', async () => {
    renderDetail(supplierPosted.id);

    expect(await screen.findByRole('heading', { name: 'OPN-SUP-1' })).toBeInTheDocument();
    expect(screen.getByText('Açılış Kaydı Detayı')).toBeInTheDocument();
    expect(screen.getByText('Açılış Numarası')).toBeInTheDocument();
    expect(screen.getByText('Açılış Türü')).toBeInTheDocument();
    expect(screen.getByText('Açılış Tarihi')).toBeInTheDocument();
    expect(screen.getAllByText('Tedarikçi Açılış Borcu').length).toBeGreaterThan(0);
    expect(
      screen.getByText(
        'Açılış kayıtları, sistem kullanılmaya başlanmadan önce var olan borç, alacak ve hesap tutarlarını sisteme taşır.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'İlgili cariye git' })).toHaveAttribute(
      'href',
      '/parties/party-1',
    );
  });

  it('shows the authoritative settlement summary for a supplier opening', async () => {
    renderDetail(supplierPosted.id);

    expect(await screen.findByText('Kapatma Özeti')).toBeInTheDocument();
    expect(await screen.findByText('Kapatılan Tutar')).toBeInTheDocument();
    expect(screen.getAllByText('Açılış Tutarı').length).toBeGreaterThan(0);
    expect(screen.getByText('Kalan Tutar')).toBeInTheDocument();
    expect(screen.getByText((text) => text.includes('60.000,00'))).toBeInTheDocument();
    expect(screen.getByText('Kısmen veya henüz kapatılmadı')).toBeInTheDocument();
  });

  it('marks a fully settled opening', async () => {
    vi.mocked(getOpeningEntrySettlementSummary).mockResolvedValue({
      ...supplierSettlement,
      postedPaymentAmount: 100_000,
      remainingAmount: 0,
      isFullySettled: true,
    });

    renderDetail(supplierPosted.id);

    expect(await screen.findByText('Tamamen Kapatıldı')).toBeInTheDocument();
  });

  it('omits the settlement summary for an account opening and explains why', async () => {
    vi.mocked(getOpeningEntry).mockResolvedValue(accountPosted);

    renderDetail(accountPosted.id);

    expect(await screen.findByRole('heading', { name: 'OPN-ACC-1' })).toBeInTheDocument();
    expect(screen.queryByText('Kapatma Özeti')).not.toBeInTheDocument();
    expect(getOpeningEntrySettlementSummary).not.toHaveBeenCalled();
    expect(
      screen.getByText(
        'Kasa / Banka açılış tutarları ödeme veya tahsilat ile kapatılmaz. Bu tutar hesabın Sistem Bakiyesine doğrudan yansır.',
      ),
    ).toBeInTheDocument();
    expect(
      screen.getByText(
        'Sistem Bakiyesi, bu uygulamaya girilen açılış ve finans hareketlerinden hesaplanır. Banka tarafından doğrulanmış veya mutabakat yapılmış bakiye değildir.',
      ),
    ).toBeInTheDocument();
    // No settlement action for an account opening.
    expect(screen.queryByRole('link', { name: 'Ödeme Kaydet' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Tahsilat Kaydet' })).not.toBeInTheDocument();
  });

  it('links the settlement action to the payment form with the authoritative opening id', async () => {
    renderDetail(supplierPosted.id);

    expect(await screen.findByRole('link', { name: 'Ödeme Kaydet' })).toHaveAttribute(
      'href',
      `/payments/new?openingEntryId=${supplierPosted.id}`,
    );
  });

  it('links a customer opening to the collection form', async () => {
    vi.mocked(getOpeningEntry).mockResolvedValue(customerPosted);
    vi.mocked(getOpeningEntrySettlementSummary).mockResolvedValue({
      ...supplierSettlement,
      financialOpeningEntryId: customerPosted.id,
      type: 'CustomerReceivable',
      postedPaymentAmount: 0,
      postedCollectionAmount: 40_000,
    });

    renderDetail(customerPosted.id);

    expect(await screen.findByRole('link', { name: 'Tahsilat Kaydet' })).toHaveAttribute(
      'href',
      `/customer-collections/new?openingEntryId=${customerPosted.id}`,
    );
  });

  it('posts a draft after the confirmation is accepted', async () => {
    const user = userEvent.setup();

    vi.mocked(getOpeningEntry).mockResolvedValue(draft);
    vi.mocked(postOpeningEntry).mockResolvedValue({ ...draft, status: 'Posted' });

    renderDetail(draft.id);

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    expect(
      screen.getByText(
        'Bu açılış kaydı kesinleştirilecek ve finansal hareketlere dahil edilecektir. Kesinleşen kayıt doğrudan düzenlenemez.',
      ),
    ).toBeInTheDocument();
    expect(postOpeningEntry).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Açılış Kaydını Kesinleştir' }));

    await waitFor(() => expect(postOpeningEntry).toHaveBeenCalledWith(draft.id));
  });

  it('reverses a posted entry after the confirmation is accepted', async () => {
    const user = userEvent.setup();

    vi.mocked(reverseOpeningEntry).mockResolvedValue({ ...supplierPosted, status: 'Reversed' });

    renderDetail(supplierPosted.id);

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    expect(
      screen.getByText(
        'Bu açılış kaydı için eşit tutarda ters kayıt oluşturulacak. Aktif ödeme veya tahsilat varsa önce bu işlemlerin ters çevrilmesi gerekir.',
      ),
    ).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Açılış Kaydını Ters Çevir' }));

    await waitFor(() => expect(reverseOpeningEntry).toHaveBeenCalledWith(supplierPosted.id));
  });

  it('keeps the dialog open and explains an active-settlement conflict', async () => {
    const user = userEvent.setup();

    vi.mocked(reverseOpeningEntry).mockRejectedValue(
      new ApiError(
        409,
        'This opening entry has active posted payments. Reverse those payments first; drafts do not block reversal.',
      ),
    );

    renderDetail(supplierPosted.id);

    await user.click(await screen.findByRole('button', { name: 'Ters Çevir' }));
    await user.click(screen.getByRole('button', { name: 'Açılış Kaydını Ters Çevir' }));

    expect(
      await screen.findByText(
        'Bu açılış kaydı için kesinleşmiş ödeme bulunduğundan kayıt ters çevrilemez. Önce ilgili ödemeleri ters çevirin.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();
  });

  it('explains an active-account-opening conflict when posting an account opening', async () => {
    const user = userEvent.setup();

    vi.mocked(getOpeningEntry).mockResolvedValue({ ...accountPosted, status: 'Draft' });
    vi.mocked(postOpeningEntry).mockRejectedValue(
      new ApiError(
        409,
        'This financial account already has an active posted opening balance in this currency. Reverse the existing opening before posting a new one.',
      ),
    );

    renderDetail(accountPosted.id);

    await user.click(await screen.findByRole('button', { name: 'Kesinleştir' }));
    await user.click(screen.getByRole('button', { name: 'Açılış Kaydını Kesinleştir' }));

    expect(
      await screen.findByText(
        'Bu finansal hesap için aktif bir açılış kaydı zaten bulunuyor. Önce mevcut kaydı ters çevirin, ardından yeni açılış kaydını oluşturun.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();
  });

  it('offers the replacement flow only for a reversed entry', async () => {
    vi.mocked(getOpeningEntry).mockResolvedValue(reversed);

    renderDetail(reversed.id);

    expect(await screen.findByRole('link', { name: 'Yenisiyle Değiştir' })).toHaveAttribute(
      'href',
      `/opening-entries/new?replaceId=${reversed.id}`,
    );
    expect(screen.queryByRole('button', { name: 'Ters Çevir' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kesinleştir' })).not.toBeInTheDocument();
  });

  it('renders loading and error states', async () => {
    vi.mocked(getOpeningEntry).mockImplementation(() => new Promise(() => undefined));
    const loading = renderDetail(supplierPosted.id);
    expect(screen.getByText('Açılış kaydı yükleniyor…')).toBeInTheDocument();
    loading.unmount();

    vi.mocked(getOpeningEntry).mockRejectedValue(new ApiError(404, 'Record not found.'));
    renderDetail(supplierPosted.id);
    expect(await screen.findByText('Açılış kaydı yüklenemedi')).toBeInTheDocument();
  });
});
