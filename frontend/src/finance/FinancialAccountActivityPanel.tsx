import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import {
  FINANCIAL_MOVEMENT_KIND_LABELS,
  getFinancialAccountSummary,
  listFinancialAccountMovements,
  type FinancialAccountMovementParams,
  type FinancialAccountMovementRow,
} from './financeSummariesApi';
import { formatTry } from './money';
import { movementReferenceHref } from './movementReference';
import { DERIVED_SYSTEM_BALANCE_NOTE, NET_OPERATIONAL_MOVEMENT_NOTE } from './openingEntryCopy';

interface FinancialAccountActivityPanelProps {
  readonly accountId: string;
}

/**
 * Account cash direction, not party-position SignedAmount.
 *
 * Collection settlements store a negative SignedAmount (they reduce the receivable)
 * but they are an account inflow. The authoritative inflow/outflow fields already
 * flip that convention; use them so the table matches the summary panel.
 */
function formatAccountMovementAmount(row: FinancialAccountMovementRow): string {
  // An opening balance is neither an inflow nor an outflow: it is the position
  // the account started from, and its sign is meaningful on its own.
  if (
    row.movementType === 'FinancialAccountOpeningBalance' ||
    row.movementType === 'FinancialAccountOpeningBalanceReversal'
  ) {
    return `Açılış ${formatTry(row.signedAmount)}`;
  }

  if (row.inflow > 0) {
    return `Giriş ${formatTry(row.inflow)}`;
  }

  // A reversed payment returns cash to the account.
  if (row.reversedOutflow > 0) {
    return `Giriş ${formatTry(row.reversedOutflow)}`;
  }

  if (row.outflow > 0) {
    return `Çıkış ${formatTry(row.outflow)}`;
  }

  // A reversed collection removes cash that had entered the account.
  if (row.reversedInflow > 0) {
    return `Çıkış ${formatTry(row.reversedInflow)}`;
  }

  return formatTry(0);
}

function MovementReference({ row }: { readonly row: FinancialAccountMovementRow }) {
  const href = movementReferenceHref(row);

  if (href === null) {
    return <>{row.referenceNumber}</>;
  }

  return (
    <Link to={href} className="text-accent-700 hover:underline">
      {row.referenceNumber}
    </Link>
  );
}

export default function FinancialAccountActivityPanel({
  accountId,
}: FinancialAccountActivityPanelProps) {
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);

  const params: FinancialAccountMovementParams = {
    fromDate,
    toDate,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const summary = useQuery({
    queryKey: ['financial-account-summary', accountId],
    queryFn: () => getFinancialAccountSummary(accountId),
    staleTime: 0,
  });

  const movements = useQuery({
    queryKey: ['financial-account-movements', accountId, params],
    queryFn: () => listFinancialAccountMovements(accountId, params),
    staleTime: 0,
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  return (
    <section className="finance-panel space-y-4" aria-label="Hareket Özeti">
      <Card>
        <CardHeader
          title="Hareket Özeti"
          description="Özet, sisteme girilen hareketlerden türetilir; React tarafında hesaplanmaz."
        />
        <CardBody>
          <p className="mb-2 text-sm text-neutral-600">{DERIVED_SYSTEM_BALANCE_NOTE}</p>
          <p className="mb-4 text-sm text-neutral-600">{NET_OPERATIONAL_MOVEMENT_NOTE}</p>

          {summary.isPending && <LoadingBlock label="Hareket özeti yükleniyor…" rows={3} />}
          {summary.isError && (
            <Alert tone="danger" title="Özet yüklenemedi">
              {toMessage(summary.error)}
            </Alert>
          )}

          {summary.isSuccess && (
            <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
              <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                <dt className="text-xs font-medium text-neutral-500">Açılış Bakiyesi</dt>
                <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                  {formatTry(summary.data.openingBalanceAmount ?? 0)}
                </dd>
              </div>
              <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                <dt className="text-xs font-medium text-neutral-500">Toplam Giriş</dt>
                <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                  {formatTry(summary.data.totalInflow)}
                </dd>
              </div>
              <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                <dt className="text-xs font-medium text-neutral-500">Ters Çevrilen Giriş</dt>
                <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                  {formatTry(summary.data.totalReversedInflow)}
                </dd>
              </div>
              <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                <dt className="text-xs font-medium text-neutral-500">Toplam Çıkış</dt>
                <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                  {formatTry(summary.data.totalOutflow)}
                </dd>
              </div>
              <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                <dt className="text-xs font-medium text-neutral-500">Ters Çevrilen Çıkış</dt>
                <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                  {formatTry(summary.data.totalReversedOutflow)}
                </dd>
              </div>
              {/* Deliberately not called a balance: it excludes the opening. */}
              <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                <dt className="text-xs font-medium text-neutral-500">Net Operasyonel Hareket</dt>
                <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                  {formatTry(summary.data.netMovementAmount)}
                </dd>
              </div>
              <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5 sm:col-span-2 lg:col-span-3">
                <dt className="text-xs font-medium text-neutral-500">Sistem Bakiyesi</dt>
                <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                  {formatTry(
                    summary.data.derivedSystemBalance ??
                      (summary.data.openingBalanceAmount ?? 0) + summary.data.netMovementAmount,
                  )}
                </dd>
              </div>
            </dl>
          )}
        </CardBody>
      </Card>

      <Card>
        <CardHeader title="Hesap Hareketleri" />
        <CardBody>
          <div className="mb-4 grid gap-4 sm:grid-cols-2">
            <Input
              type="date"
              label="Başlangıç tarihi"
              value={fromDate}
              aria-label="Hesap hareketleri başlangıç tarihi"
              onChange={(event) => replaceFilter(() => setFromDate(event.target.value))}
            />
            <Input
              type="date"
              label="Bitiş tarihi"
              value={toDate}
              aria-label="Hesap hareketleri bitiş tarihi"
              onChange={(event) => replaceFilter(() => setToDate(event.target.value))}
            />
          </div>

          {movements.isPending && <LoadingBlock label="Hesap hareketleri yükleniyor…" rows={4} />}
          {movements.isError && (
            <Alert tone="danger" title="Hareketler yüklenemedi">
              {toMessage(movements.error)}
            </Alert>
          )}

          {movements.isSuccess &&
            (movements.data.rows.items.length === 0 ? (
              <EmptyState
                title="Hareket bulunamadı"
                description="Bu filtreye uyan hesap hareketi yok."
              />
            ) : (
              <>
                <div className="overflow-x-auto">
                  <table className="w-full min-w-[40rem] border-collapse text-left text-sm">
                    <thead>
                      <tr className="border-b border-border text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                        <th scope="col" className="py-2 pr-3">
                          Tarih
                        </th>
                        <th scope="col" className="py-2 pr-3">
                          Hareket Türü
                        </th>
                        <th scope="col" className="py-2 pr-3">
                          Referans
                        </th>
                        <th scope="col" className="py-2 pr-3">
                          Açıklama
                        </th>
                        <th scope="col" className="py-2">
                          Tutar
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {movements.data.rows.items.map((row) => (
                        <tr key={row.movementId} className="border-b border-border">
                          <td className="py-2 pr-3">{row.date}</td>
                          <td className="py-2 pr-3">
                            {FINANCIAL_MOVEMENT_KIND_LABELS[row.movementType]}
                          </td>
                          <td className="py-2 pr-3">
                            <MovementReference row={row} />
                          </td>
                          <td className="py-2 pr-3">
                            <div>{row.description}</div>
                            {row.partyDisplayName !== null && (
                              <div className="text-xs text-neutral-500">
                                {row.partyId === null ? (
                                  row.partyDisplayName
                                ) : (
                                  <Link
                                    to={`/parties/${row.partyId}`}
                                    className="text-accent-700 hover:underline"
                                  >
                                    {row.partyDisplayName}
                                  </Link>
                                )}
                              </div>
                            )}
                          </td>
                          <td className="py-2 font-mono tabular-nums">
                            {formatAccountMovementAmount(row)}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>

                <Pager
                  page={movements.data.rows.page}
                  pageSize={movements.data.rows.pageSize}
                  totalCount={movements.data.rows.totalCount}
                  onPageChange={setPage}
                />
              </>
            ))}
        </CardBody>
      </Card>
    </section>
  );
}
