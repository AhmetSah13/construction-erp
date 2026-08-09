import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { BookOpen, Plus } from 'lucide-react';
import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';

import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { listParties } from '../parties/partiesApi';
import { listProjects } from '../projects/projectsApi';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { StatusBadge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { listFinancialAccounts } from './financialAccountsApi';
import { formatTry } from './money';
import {
  isActivePostedOpening,
  isSettleable,
  listOpeningEntries,
  openingTargetHref,
  openingTargetLabel,
  OPENING_ENTRY_STATUS_LABELS,
  OPENING_ENTRY_STATUSES,
  OPENING_ENTRY_TYPE_LABELS,
  OPENING_ENTRY_TYPES,
  postOpeningEntry,
  reverseOpeningEntry,
  type OpeningEntry,
  type OpeningEntryListParams,
  type OpeningEntryStatus,
  type OpeningEntryType,
} from './openingEntriesApi';
import {
  OPENING_ACCOUNT_REVERSE_CONFIRMATION,
  OPENING_NATURE_NOTE,
  OPENING_PARTY_REVERSE_CONFIRMATION,
  OPENING_POST_CONFIRMATION,
} from './openingEntryCopy';

type PendingConfirm =
  | { readonly kind: 'post'; readonly entry: OpeningEntry }
  | { readonly kind: 'reverse'; readonly entry: OpeningEntry }
  | null;

/** Where "Ödeme Kaydet" / "Tahsilat Kaydet" sends the user, carrying the authoritative id. */
function settlementHref(entry: OpeningEntry): string {
  return entry.type === 'SupplierPayable'
    ? `/payments/new?openingEntryId=${entry.id}`
    : `/customer-collections/new?openingEntryId=${entry.id}`;
}

export default function OpeningEntriesListPage() {
  const queryClient = useQueryClient();
  const [search, setSearch] = useState('');
  const [type, setType] = useState<OpeningEntryType | ''>('');
  const [partyId, setPartyId] = useState('');
  const [financialAccountId, setFinancialAccountId] = useState('');
  const [projectId, setProjectId] = useState('');
  const [status, setStatus] = useState<OpeningEntryStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const params: OpeningEntryListParams = {
    search,
    type,
    partyId,
    financialAccountId,
    projectId,
    status,
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const entries = useQuery({
    queryKey: ['opening-entries', params],
    queryFn: () => listOpeningEntries(params),
  });
  const parties = useQuery({
    queryKey: ['parties', { pageSize: 200 }],
    queryFn: () => listParties({ pageSize: 200 }),
  });
  const accounts = useQuery({
    queryKey: ['financial-accounts', { pageSize: 200, includeArchived: true }],
    queryFn: () => listFinancialAccounts({ pageSize: 200, includeArchived: true }),
  });
  const projects = useQuery({
    queryKey: ['projects', { pageSize: 200, includeArchived: true }],
    queryFn: () => listProjects({ pageSize: 200, includeArchived: true }),
  });

  const partyOptions = useMemo(
    () => (parties.data?.items ?? []).filter((party) => !party.isArchived),
    [parties.data?.items],
  );

  const refresh = async () => {
    setDialogError(null);
    setPendingConfirm(null);
    await queryClient.invalidateQueries({ queryKey: ['opening-entries'] });
    await queryClient.invalidateQueries({ queryKey: ['opening-entry-settlement'] });
  };

  const post = useMutation({
    mutationFn: postOpeningEntry,
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });
  const reverse = useMutation({
    mutationFn: reverseOpeningEntry,
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toFinanceErrorMessage(error)),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  function openConfirm(next: PendingConfirm): void {
    setDialogError(null);
    setPendingConfirm(next);
  }

  const pending = post.isPending || reverse.isPending;

  function closeConfirm(): void {
    if (!pending) {
      setDialogError(null);
      setPendingConfirm(null);
    }
  }

  const confirmEntry = pendingConfirm?.entry;
  const reverseIsAccountOpening = confirmEntry?.type === 'FinancialAccountBalance';

  return (
    <section>
      <PageHeader
        title="Açılış Kayıtları"
        description="Sistem kullanılmaya başlanmadan önceki tedarikçi borçlarını, müşteri alacaklarını ve kasa / banka tutarlarını kaydedin."
        actions={
          <ButtonLink to="/opening-entries/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Açılış Kaydı
          </ButtonLink>
        }
      />

      <Alert tone="info" className="mb-4">
        {OPENING_NATURE_NOTE}
      </Alert>

      <Card className="mb-4">
        <CardHeader
          title="Filtreler"
          description="Numara, tür, cari, hesap, proje, durum veya açılış tarihine göre daraltın."
        />
        <CardBody className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <Input
            type="search"
            label="Ara"
            placeholder="Açılış numarası veya açıklama"
            value={search}
            className="sm:col-span-2"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />
          <Select
            label="Açılış Türü"
            value={type}
            onChange={(event) =>
              replaceFilter(() => setType(event.target.value as OpeningEntryType | ''))
            }
          >
            <option value="">Tüm Türler</option>
            {OPENING_ENTRY_TYPES.map((value) => (
              <option key={value} value={value}>
                {OPENING_ENTRY_TYPE_LABELS[value]}
              </option>
            ))}
          </Select>
          <Select
            label="Cari"
            value={partyId}
            onChange={(event) => replaceFilter(() => setPartyId(event.target.value))}
          >
            <option value="">Tüm Cariler</option>
            {partyOptions.map((party) => (
              <option key={party.id} value={party.id}>
                {party.displayName}
              </option>
            ))}
          </Select>
          <Select
            label="Finansal Hesap"
            value={financialAccountId}
            onChange={(event) => replaceFilter(() => setFinancialAccountId(event.target.value))}
          >
            <option value="">Tüm Hesaplar</option>
            {accounts.data?.items.map((account) => (
              <option key={account.id} value={account.id}>
                {account.code} · {account.name}
              </option>
            ))}
          </Select>
          <Select
            label="Proje"
            value={projectId}
            onChange={(event) => replaceFilter(() => setProjectId(event.target.value))}
          >
            <option value="">Tüm Projeler</option>
            {projects.data?.items.map((project) => (
              <option key={project.id} value={project.id}>
                {project.code} · {project.name}
              </option>
            ))}
          </Select>
          <Select
            label="Durum"
            value={status}
            onChange={(event) =>
              replaceFilter(() => setStatus(event.target.value as OpeningEntryStatus | ''))
            }
          >
            <option value="">Tüm Durumlar</option>
            {OPENING_ENTRY_STATUSES.map((value) => (
              <option key={value} value={value}>
                {OPENING_ENTRY_STATUS_LABELS[value]}
              </option>
            ))}
          </Select>
          <Input
            type="date"
            label="Açılış tarihi (başlangıç)"
            value={fromDate}
            onChange={(event) => replaceFilter(() => setFromDate(event.target.value))}
          />
          <Input
            type="date"
            label="Açılış tarihi (bitiş)"
            value={toDate}
            onChange={(event) => replaceFilter(() => setToDate(event.target.value))}
          />
        </CardBody>
      </Card>

      {entries.isPending && <LoadingBlock label="Açılış kayıtları yükleniyor…" rows={6} />}
      {entries.isError && (
        <Alert tone="danger" title="Açılış kayıtları yüklenemedi">
          {toFinanceErrorMessage(entries.error)}
        </Alert>
      )}
      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {entries.isSuccess &&
        (entries.data.items.length === 0 ? (
          <EmptyState
            icon={BookOpen}
            title="Açılış kaydı bulunamadı"
            description="Bu filtreye uyan açılış kaydı yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Açılış Kaydı düğmesiyle yeni bir kayıt oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[64rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Açılış Numarası
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Açılış Tarihi
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tür
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      İlgili Cari / Hesap
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Proje
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-right">
                      Tutar
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Durum
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-right">
                      İşlemler
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {entries.data.items.map((entry) => {
                    const targetHref = openingTargetHref(entry);

                    return (
                      <tr key={entry.id} className="border-b border-border hover:bg-neutral-25">
                        <th scope="row" className="px-4 py-2.5 font-medium">
                          <Link
                            className="text-accent-700 hover:underline"
                            to={`/opening-entries/${entry.id}`}
                          >
                            {entry.openingNumber}
                          </Link>
                        </th>
                        <td className="px-4 py-2.5">{entry.openingDate}</td>
                        <td className="px-4 py-2.5">{OPENING_ENTRY_TYPE_LABELS[entry.type]}</td>
                        <td className="px-4 py-2.5">
                          {targetHref === null ? (
                            openingTargetLabel(entry)
                          ) : (
                            <Link className="text-accent-700 hover:underline" to={targetHref}>
                              {openingTargetLabel(entry)}
                            </Link>
                          )}
                        </td>
                        <td className="px-4 py-2.5">
                          {entry.projectId === null ? (
                            '—'
                          ) : (
                            <Link
                              className="text-accent-700 hover:underline"
                              to={`/projects/${entry.projectId}`}
                            >
                              {entry.projectCode ?? entry.projectId}
                            </Link>
                          )}
                        </td>
                        <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                          {formatTry(entry.amount)}
                        </td>
                        <td className="px-4 py-2.5">
                          <StatusBadge status={entry.status} />
                        </td>
                        <td className="px-4 py-2.5 text-right">
                          <ActionMenu label={`${entry.openingNumber} işlemleri`}>
                            <ActionMenuItem to={`/opening-entries/${entry.id}`}>
                              İncele
                            </ActionMenuItem>
                            {entry.status === 'Draft' && (
                              <>
                                <ActionMenuItem to={`/opening-entries/${entry.id}/edit`}>
                                  Düzenle
                                </ActionMenuItem>
                                <ActionMenuItem
                                  onSelect={() => openConfirm({ kind: 'post', entry })}
                                >
                                  Kesinleştir
                                </ActionMenuItem>
                              </>
                            )}
                            {isSettleable(entry) && (
                              <ActionMenuItem to={settlementHref(entry)}>
                                {entry.type === 'SupplierPayable'
                                  ? 'Ödeme Kaydet'
                                  : 'Tahsilat Kaydet'}
                              </ActionMenuItem>
                            )}
                            {isActivePostedOpening(entry) && (
                              <ActionMenuItem
                                destructive
                                onSelect={() => openConfirm({ kind: 'reverse', entry })}
                              >
                                Ters Çevir
                              </ActionMenuItem>
                            )}
                            {entry.status === 'Reversed' && (
                              <ActionMenuItem to={`/opening-entries/new?replaceId=${entry.id}`}>
                                Yenisiyle Değiştir
                              </ActionMenuItem>
                            )}
                          </ActionMenu>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </Card>
        ))}
      {entries.isSuccess && (
        <Pager
          page={entries.data.page}
          pageSize={entries.data.pageSize}
          totalCount={entries.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={pendingConfirm?.kind === 'post'}
        title={`${confirmEntry?.openingNumber ?? ''} kesinleştirilsin mi?`}
        description={<p>{OPENING_POST_CONFIRMATION}</p>}
        confirmLabel="Açılış Kaydını Kesinleştir"
        pendingLabel="Kesinleştiriliyor…"
        pending={post.isPending}
        error={pendingConfirm?.kind === 'post' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'post' && !post.isPending) {
            setDialogError(null);
            post.mutate(pendingConfirm.entry.id);
          }
        }}
      />
      <ConfirmDialog
        open={pendingConfirm?.kind === 'reverse'}
        title={`${confirmEntry?.openingNumber ?? ''} ters çevrilsin mi?`}
        description={
          <p>
            {reverseIsAccountOpening
              ? OPENING_ACCOUNT_REVERSE_CONFIRMATION
              : OPENING_PARTY_REVERSE_CONFIRMATION}
          </p>
        }
        confirmLabel="Açılış Kaydını Ters Çevir"
        pendingLabel="Ters çevriliyor…"
        pending={reverse.isPending}
        tone="destructive"
        error={pendingConfirm?.kind === 'reverse' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'reverse' && !reverse.isPending) {
            setDialogError(null);
            reverse.mutate(pendingConfirm.entry.id);
          }
        }}
      />
    </section>
  );
}
