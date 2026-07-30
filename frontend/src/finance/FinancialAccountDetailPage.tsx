import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { Badge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  archiveFinancialAccount,
  FINANCIAL_ACCOUNT_TYPE_LABELS,
  getFinancialAccount,
} from './financialAccountsApi';
import FinancialAccountActivityPanel from './FinancialAccountActivityPanel';

export default function FinancialAccountDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [actionError, setActionError] = useState<string | null>(null);
  const [confirmArchive, setConfirmArchive] = useState(false);

  const account = useQuery({
    queryKey: ['financial-account', id],
    queryFn: () => getFinancialAccount(id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setActionError(null);
    setConfirmArchive(false);
    await queryClient.invalidateQueries({ queryKey: ['financial-account', id] });
    await queryClient.invalidateQueries({ queryKey: ['financial-accounts'] });
  };

  const archive = useMutation({
    mutationFn: () => archiveFinancialAccount(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  if (account.isPending) {
    return <LoadingBlock label="Hesap yükleniyor…" rows={5} />;
  }

  if (account.isError) {
    return (
      <Alert tone="danger" title="Hesap yüklenemedi">
        {toMessage(account.error)}
      </Alert>
    );
  }

  const data = account.data;

  return (
    <section>
      <PageHeader
        title={`${data.code} · ${data.name}`}
        description="Hesap Detayı"
        actions={
          !data.isArchived ? (
            <>
              <ButtonLink to={`/financial-accounts/${data.id}/edit`} variant="primary">
                Düzenle
              </ButtonLink>
              <Button variant="outline" onClick={() => setConfirmArchive(true)}>
                Arşivle
              </Button>
            </>
          ) : undefined
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <Badge tone={data.type === 'Bank' ? 'info' : 'neutral'}>
          {FINANCIAL_ACCOUNT_TYPE_LABELS[data.type]}
        </Badge>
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
        <CardHeader title="Hesap Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Hesap Kodu</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.code}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Hesap Adı</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.name}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Hesap Türü</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {FINANCIAL_ACCOUNT_TYPE_LABELS[data.type]}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Para Birimi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.currency}</dd>
            </div>
          </dl>
        </CardBody>
      </Card>

      <FinancialAccountActivityPanel accountId={data.id} />

      <p className="mt-4">
        <Link to="/financial-accounts" className="text-sm text-accent-700 hover:underline">
          Finansal hesaplara dön
        </Link>
      </p>

      <ConfirmDialog
        open={confirmArchive}
        title={`${data.code} arşivlensin mi?`}
        description={
          <p>
            Bu finansal hesap arşivlenecek. Yeni ödemelerde kullanılamaz ancak geçmiş hareket ve
            raporlarda görünmeye devam eder.
          </p>
        }
        confirmLabel="Arşivle"
        pendingLabel="Arşivleniyor…"
        pending={archive.isPending}
        tone="destructive"
        onCancel={() => {
          if (!archive.isPending) {
            setConfirmArchive(false);
          }
        }}
        onConfirm={() => archive.mutate()}
      />
    </section>
  );
}
