import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import PartyStatementPanel from '../finance/PartyStatementPanel';
import ReceivableStatementPanel from '../finance/ReceivableStatementPanel';
import { Badge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { cn } from '../ui/cn';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { archiveParty, getParty, restoreParty } from './partiesApi';
import {
  hasCustomerStatementRole,
  hasSupplierStatementRole,
  PARTY_KIND_LABELS,
  PARTY_ROLE_LABELS,
} from './partyLabels';

type StatementTab = 'supplier' | 'customer';

export default function PartyDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [actionError, setActionError] = useState<string | null>(null);
  const [confirmKind, setConfirmKind] = useState<'archive' | 'restore' | null>(null);
  const [statementTab, setStatementTab] = useState<StatementTab | null>(null);

  const party = useQuery({
    queryKey: ['party', id],
    queryFn: () => getParty(id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setActionError(null);
    setConfirmKind(null);
    await queryClient.invalidateQueries({ queryKey: ['party', id] });
    await queryClient.invalidateQueries({ queryKey: ['parties'] });
  };

  const archive = useMutation({
    mutationFn: () => archiveParty(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  const restore = useMutation({
    mutationFn: () => restoreParty(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  if (party.isPending) {
    return <LoadingBlock label="Cari yükleniyor…" rows={5} />;
  }

  if (party.isError) {
    return (
      <Alert tone="danger" title="Cari yüklenemedi">
        {toMessage(party.error)}
      </Alert>
    );
  }

  const data = party.data;
  const confirmPending = archive.isPending || restore.isPending;
  const showSupplierStatement = hasSupplierStatementRole(data.roles);
  const showCustomerStatement = hasCustomerStatementRole(data.roles);
  // A Cari can hold both positions at once. They are never merged into a single
  // balance: one number covering a payable and a receivable would describe neither.
  const showBothStatements = showSupplierStatement && showCustomerStatement;
  const activeTab: StatementTab = statementTab ?? (showSupplierStatement ? 'supplier' : 'customer');

  return (
    <section>
      <PageHeader
        title={data.displayName}
        description="Cari Detayı"
        actions={
          <>
            {!data.isArchived ? (
              <>
                <ButtonLink to={`/parties/${data.id}/edit`} variant="primary">
                  Düzenle
                </ButtonLink>
                <Button variant="outline" onClick={() => setConfirmKind('archive')}>
                  Arşivle
                </Button>
              </>
            ) : (
              <Button variant="primary" onClick={() => setConfirmKind('restore')}>
                Geri Yükle
              </Button>
            )}
          </>
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <Badge tone="info">{PARTY_KIND_LABELS[data.kind]}</Badge>
        {data.roles.map((role) => (
          <Badge key={role} tone="neutral">
            {PARTY_ROLE_LABELS[role]}
          </Badge>
        ))}
        {data.isArchived ? (
          <Badge tone="neutral">Arşivlendi</Badge>
        ) : (
          <Badge tone="success">Aktif</Badge>
        )}
      </div>

      {actionError !== null && (
        <Alert tone="danger" className="mb-4" title="İşlem başarısız">
          {actionError}
        </Alert>
      )}

      <Card className="mb-4">
        <CardHeader title="Cari Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Cari Türü</dt>
              <dd className="mt-1 text-sm text-neutral-900">{PARTY_KIND_LABELS[data.kind]}</dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Cari Rolleri</dt>
              <dd className="mt-1 flex flex-wrap gap-1">
                {data.roles.map((role) => (
                  <Badge key={role} tone="info">
                    {PARTY_ROLE_LABELS[role]}
                  </Badge>
                ))}
              </dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Vergi / T.C. Kimlik Numarası</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.taxNumber ?? '—'}</dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Vergi Dairesi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.taxOffice ?? '—'}</dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">E-posta</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.email ?? '—'}</dd>
            </div>

            <div>
              <dt className="text-xs font-medium text-neutral-500">Telefon</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.phone ?? '—'}</dd>
            </div>

            <div className="sm:col-span-2">
              <dt className="text-xs font-medium text-neutral-500">Adres</dt>
              <dd className="mt-1 text-sm whitespace-pre-wrap text-neutral-900">
                {data.address ?? '—'}
              </dd>
            </div>
          </dl>
        </CardBody>
      </Card>

      {showBothStatements && (
        <div
          className="mb-4 flex flex-wrap gap-1 border-b border-border"
          role="tablist"
          aria-label="Cari ekstreleri"
        >
          {(
            [
              ['supplier', 'Tedarikçi Ekstresi'],
              ['customer', 'Müşteri Alacak Ekstresi'],
            ] as const
          ).map(([tab, label]) => (
            <button
              key={tab}
              type="button"
              role="tab"
              id={`statement-tab-${tab}`}
              aria-selected={activeTab === tab}
              aria-controls={`statement-panel-${tab}`}
              className={cn(
                'focus-ring -mb-px rounded-t-md border-b-2 px-3 py-2 text-sm font-medium',
                activeTab === tab
                  ? 'border-accent-600 text-accent-700'
                  : 'border-transparent text-neutral-600 hover:text-neutral-900',
              )}
              onClick={() => setStatementTab(tab)}
            >
              {label}
            </button>
          ))}
        </div>
      )}

      {showSupplierStatement && (!showBothStatements || activeTab === 'supplier') && (
        <div
          id="statement-panel-supplier"
          role={showBothStatements ? 'tabpanel' : undefined}
          aria-labelledby={showBothStatements ? 'statement-tab-supplier' : undefined}
        >
          <PartyStatementPanel partyId={data.id} />
        </div>
      )}

      {showCustomerStatement && (!showBothStatements || activeTab === 'customer') && (
        <div
          id="statement-panel-customer"
          role={showBothStatements ? 'tabpanel' : undefined}
          aria-labelledby={showBothStatements ? 'statement-tab-customer' : undefined}
        >
          <ReceivableStatementPanel partyId={data.id} />
        </div>
      )}

      {!showSupplierStatement && !showCustomerStatement && (
        <Alert tone="info" className="mb-4" title="Cari ekstresi">
          Cari ekstresi yalnızca müşteri, tedarikçi veya taşeron rollerine sahip cariler için
          gösterilir.
        </Alert>
      )}

      <p className="mt-4">
        <Link to="/parties" className="text-sm text-accent-700 hover:underline">
          Carilere dön
        </Link>
      </p>

      <ConfirmDialog
        open={confirmKind === 'archive'}
        title={`${data.displayName} arşivlensin mi?`}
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
            setConfirmKind(null);
          }
        }}
        onConfirm={() => archive.mutate()}
      />

      <ConfirmDialog
        open={confirmKind === 'restore'}
        title={`${data.displayName} geri yüklensin mi?`}
        description={<p>Bu cari yeniden aktif kullanıma açılacak.</p>}
        confirmLabel="Geri Yükle"
        pendingLabel="Geri yükleniyor…"
        pending={confirmPending}
        onCancel={() => {
          if (!confirmPending) {
            setConfirmKind(null);
          }
        }}
        onConfirm={() => restore.mutate()}
      />
    </section>
  );
}
