import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Wallet } from 'lucide-react';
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
  archiveFinancialAccount,
  FINANCIAL_ACCOUNT_TYPE_LABELS,
  FINANCIAL_ACCOUNT_TYPES,
  listFinancialAccounts,
  type FinancialAccount,
  type FinancialAccountListParams,
  type FinancialAccountType,
} from './financialAccountsApi';

type PendingConfirm = { readonly account: FinancialAccount } | null;

export default function FinancialAccountsListPage() {
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const [type, setType] = useState<FinancialAccountType | ''>('');
  const [includeArchived, setIncludeArchived] = useState(false);
  const [page, setPage] = useState(1);
  const [actionError, setActionError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<PendingConfirm>(null);

  const params: FinancialAccountListParams = {
    search,
    type,
    includeArchived,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const accounts = useQuery({
    queryKey: ['financial-accounts', params],
    queryFn: () => listFinancialAccounts(params),
  });

  const archive = useMutation({
    mutationFn: archiveFinancialAccount,
    onSuccess: async () => {
      setActionError(null);
      setPendingConfirm(null);
      await queryClient.invalidateQueries({ queryKey: ['financial-accounts'] });
    },
    onError: (error: unknown) => setActionError(toMessage(error)),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  return (
    <section>
      <PageHeader
        title="Finansal Hesaplar"
        description="Kasa ve banka hesaplarını yönetin."
        actions={
          <ButtonLink to="/financial-accounts/new" variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Hesap
          </ButtonLink>
        }
      />

      <Card className="mb-4">
        <CardHeader
          title="Filtreler"
          description="Kod, ad, tür veya arşiv durumuna göre daraltın."
        />
        <CardBody className="flex flex-col gap-4 sm:flex-row sm:flex-wrap sm:items-end">
          <Input
            type="search"
            label="Ara"
            placeholder="Hesap kodu veya adı"
            value={search}
            className="min-w-0 flex-1 sm:min-w-56"
            onChange={(event) => replaceFilter(() => setSearch(event.target.value))}
          />

          <Select
            label="Hesap Türü"
            value={type}
            className="min-w-0 sm:w-44"
            onChange={(event) =>
              replaceFilter(() => setType(event.target.value as FinancialAccountType | ''))
            }
          >
            <option value="">Tüm Türler</option>
            {FINANCIAL_ACCOUNT_TYPES.map((value) => (
              <option key={value} value={value}>
                {FINANCIAL_ACCOUNT_TYPE_LABELS[value]}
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

      {accounts.isPending && <LoadingBlock label="Finansal hesaplar yükleniyor…" rows={6} />}
      {accounts.isError && (
        <Alert tone="danger" title="Hesaplar yüklenemedi">
          {toMessage(accounts.error)}
        </Alert>
      )}

      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {accounts.isSuccess &&
        (accounts.data.items.length === 0 ? (
          <EmptyState
            icon={Wallet}
            title="Hesap bulunamadı"
            description="Bu filtreye uyan finansal hesap yok. Filtreleri temizleyebilir veya yukarıdaki Yeni Hesap düğmesiyle yeni bir hesap oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[44rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th scope="col" className="px-4 py-2.5">
                      Hesap Kodu
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Hesap Adı
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Hesap Türü
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      Para Birimi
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
                  {accounts.data.items.map((account) => (
                    <tr
                      key={account.id}
                      className={
                        account.isArchived
                          ? 'border-b border-border bg-neutral-50/80 text-neutral-600'
                          : 'border-b border-border hover:bg-neutral-25'
                      }
                    >
                      <th scope="row" className="px-4 py-2.5 font-medium">
                        <Link
                          to={`/financial-accounts/${account.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {account.code}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{account.name}</td>
                      <td className="px-4 py-2.5">
                        <Badge tone={account.type === 'Bank' ? 'info' : 'neutral'}>
                          {FINANCIAL_ACCOUNT_TYPE_LABELS[account.type]}
                        </Badge>
                      </td>
                      <td className="px-4 py-2.5">{account.currency}</td>
                      <td className="px-4 py-2.5">
                        {account.isArchived ? (
                          <Badge tone="neutral">Arşivlendi</Badge>
                        ) : (
                          <Badge tone="success">Aktif</Badge>
                        )}
                      </td>
                      <td className="px-4 py-2.5 text-right">
                        <ActionMenu label={`${account.code} işlemleri`}>
                          <ActionMenuItem to={`/financial-accounts/${account.id}`}>
                            İncele
                          </ActionMenuItem>
                          {!account.isArchived && (
                            <>
                              <ActionMenuItem to={`/financial-accounts/${account.id}/edit`}>
                                Düzenle
                              </ActionMenuItem>
                              <ActionMenuItem
                                destructive
                                onSelect={() => setPendingConfirm({ account })}
                              >
                                Arşivle
                              </ActionMenuItem>
                            </>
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

      {accounts.isSuccess && (
        <Pager
          page={accounts.data.page}
          pageSize={accounts.data.pageSize}
          totalCount={accounts.data.totalCount}
          onPageChange={setPage}
        />
      )}

      <ConfirmDialog
        open={pendingConfirm !== null}
        title={`${pendingConfirm?.account.code ?? ''} arşivlensin mi?`}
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
            setPendingConfirm(null);
          }
        }}
        onConfirm={() => {
          if (pendingConfirm !== null) {
            archive.mutate(pendingConfirm.account.id);
          }
        }}
      />
    </section>
  );
}
