import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Building2, Plus } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { ActionMenu, ActionMenuItem } from '../ui/ActionMenu';
import { Badge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Checkbox, Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  archiveParty,
  listParties,
  PARTY_KINDS,
  PARTY_ROLES,
  restoreParty,
  type Party,
  type PartyKind,
  type PartyListParams,
  type PartyRole,
} from './partiesApi';
import { PARTY_KIND_LABELS, PARTY_ROLE_LABELS } from './partyLabels';

type PendingConfirm =
  | { readonly kind: 'archive'; readonly party: Party }
  | { readonly kind: 'restore'; readonly party: Party }
  | null;

export default function PartiesListPage() {
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const [role, setRole] = useState<PartyRole | ''>('');
  const [kind, setKind] = useState<PartyKind | ''>('');
  const [includeArchived, setIncludeArchived] = useState(false);
  const [page, setPage] = useState(1);
  const [actionError, setActionError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: PartyListParams = {
    search,
    role,
    kind,
    includeArchived,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const parties = useQuery({
    queryKey: ['parties', params],
    queryFn: () => listParties(params),
  });

  const archive = useMutation({
    mutationFn: archiveParty,
    onSuccess: async () => {
      setActionError(null);
      setPendingConfirm(null);
      await queryClient.invalidateQueries({ queryKey: ['parties'] });
    },
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const restore = useMutation({
    mutationFn: restoreParty,
    onSuccess: async () => {
      setActionError(null);
      setPendingConfirm(null);
      await queryClient.invalidateQueries({ queryKey: ['parties'] });
    },
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  const confirming = pendingConfirm !== null;
  const confirmPending =
    pendingConfirm?.kind === 'archive'
      ? archive.isPending
      : pendingConfirm?.kind === 'restore'
        ? restore.isPending
        : false;

  return (
    <section>
      <PageHeader
        title="Cariler"
        description="Müşteri, tedarikçi ve taşeron kayıtlarını yönetin."
        actions={
          <ButtonLink to="/parties/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Cari
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader
          title="Filtreler"
          description="Ad, tür, rol veya arşiv durumuna göre daraltın."
        />
        <CardBody className="flex flex-col gap-4 sm:flex-row sm:flex-wrap sm:items-end">
          <Input
            type="search"
            label="Ara"
            placeholder="Cari adı, vergi no veya e-posta"
            value={search}
            className="min-w-0 flex-1 sm:min-w-56"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />

          <Select
            label="Cari Türü"
            value={kind}
            className="min-w-0 sm:w-44"
            onChange={(event) => replaceFilter(() => setKind(event.target.value as PartyKind | ''))}
          >
            <option value="">Tüm Türler</option>
            {PARTY_KINDS.map((value) => (
              <option key={value} value={value}>
                {PARTY_KIND_LABELS[value]}
              </option>
            ))}
          </Select>

          <Select
            label="Cari Rolü"
            value={role}
            className="min-w-0 sm:w-44"
            onChange={(event) => replaceFilter(() => setRole(event.target.value as PartyRole | ''))}
          >
            <option value="">Tüm Roller</option>
            {PARTY_ROLES.map((value) => (
              <option key={value} value={value}>
                {PARTY_ROLE_LABELS[value]}
              </option>
            ))}
          </Select>

          <Checkbox
            label="Arşivlenenleri Göster"
            checked={includeArchived}
            className="pb-2"
            onChange={(event) => replaceFilter(() => setIncludeArchived(event.target.checked))}
          />
        </CardBody>
      </Card>

      {actionError !== null && (
        <Alert tone="danger" className="mb-4" title="İşlem başarısız">
          {actionError}
        </Alert>
      )}

      {parties.isPending && <LoadingBlock label="Cariler yükleniyor…" rows={6} />}
      {parties.isError && (
        <Alert tone="danger" title="Cariler yüklenemedi">
          {toMessage(parties.error)}
        </Alert>
      )}

      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {parties.isSuccess &&
        (parties.data.items.length === 0 ? (
          <EmptyState
            icon={Building2}
            title="Cari bulunamadı"
            description="Bu filtreye uyan cari yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Cari düğmesiyle yeni bir cari oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[44rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Cari Adı / Unvanı
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Tür
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Roller
                    </th>
                    <th scope="col" className="hidden px-4 py-2.5 lg:table-cell">
                      İletişim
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
                  {parties.data.items.map((party) => (
                    <tr
                      key={party.id}
                      className={
                        party.isArchived
                          ? 'border-b border-border bg-neutral-50/80 text-neutral-600'
                          : 'border-b border-border hover:bg-neutral-25'
                      }
                    >
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/parties/${party.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {party.displayName}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{PARTY_KIND_LABELS[party.kind]}</td>
                      <td className="px-4 py-2.5">
                        <div className="flex flex-wrap gap-1">
                          {party.roles.map((value) => (
                            <Badge key={value} tone="info">
                              {PARTY_ROLE_LABELS[value]}
                            </Badge>
                          ))}
                        </div>
                      </td>
                      <td className="hidden px-4 py-2.5 lg:table-cell">
                        {party.email ?? party.phone ?? '—'}
                      </td>
                      <td className="px-4 py-2.5">
                        {party.isArchived ? (
                          <Badge tone="neutral">Arşivlendi</Badge>
                        ) : (
                          <Badge tone="success">Aktif</Badge>
                        )}
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${party.displayName} işlemleri`}>
                          <ActionMenuItem to={`/parties/${party.id}`}>İncele</ActionMenuItem>
                          {!party.isArchived && (
                            <ActionMenuItem to={`/parties/${party.id}/edit`}>
                              Düzenle
                            </ActionMenuItem>
                          )}
                          {!party.isArchived ? (
                            <ActionMenuItem
                              destructive
                              onSelect={() => setPendingConfirm({ kind: 'archive', party })}
                            >
                              Arşivle
                            </ActionMenuItem>
                          ) : (
                            <ActionMenuItem
                              onSelect={() => setPendingConfirm({ kind: 'restore', party })}
                            >
                              Geri Yükle
                            </ActionMenuItem>
                          )}
                        </ActionMenu>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        ))}

      {parties.isSuccess && (
        <Pager
          page={parties.data.page}
          pageSize={parties.data.pageSize}
          totalCount={parties.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={confirming && pendingConfirm?.kind === 'archive'}
        title={`${pendingConfirm?.party.displayName ?? ''} arşivlensin mi?`}
        description={
          <p>
            Bu cari arşivlenecek. Yeni proje ve finans işlemlerinde kullanılamaz ancak geçmiş kayıt
            ve raporlarda görünmeye devam eder.
          </p>
        }
        confirmLabel="Arşivle"
        pendingLabel="Arşivleniyor…"
        pending={confirmPending}
        tone="destructive"
        onCancel={() => {
          if (!confirmPending) {
            setPendingConfirm(null);
          }
        }}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'archive') {
            archive.mutate(pendingConfirm.party.id);
          }
        }}
      />

      <ConfirmDialog
        open={confirming && pendingConfirm?.kind === 'restore'}
        title={`${pendingConfirm?.party.displayName ?? ''} geri yüklensin mi?`}
        description={<p>Bu cari yeniden aktif kullanıma açılacak.</p>}
        confirmLabel="Geri Yükle"
        pendingLabel="Geri yükleniyor…"
        pending={confirmPending}
        onCancel={() => {
          if (!confirmPending) {
            setPendingConfirm(null);
          }
        }}
        onConfirm={() => {
          if (pendingConfirm?.kind === 'restore') {
            restore.mutate(pendingConfirm.party.id);
          }
        }}
      />
    </section>
  );
}
