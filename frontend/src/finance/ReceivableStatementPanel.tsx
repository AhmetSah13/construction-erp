import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { listProjects } from '../projects/projectsApi';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import { CUSTOMER_STATEMENT_BALANCE_NOTE } from './customerFinanceCopy';
import { toFinanceErrorMessage } from './financeErrorMessage';
import {
  FINANCIAL_MOVEMENT_KIND_LABELS,
  getReceivableStatement,
  type ReceivableStatementParams,
  type ReceivableStatementRow,
} from './financeSummariesApi';
import { formatTry } from './money';

interface ReceivableStatementPanelProps {
  readonly partyId: string;
}

/**
 * The destination for a statement row's reference, chosen from the authoritative
 * ids the API returned. A row without the id its route needs stays plain text.
 */
function rowHref(row: ReceivableStatementRow): string | null {
  if (row.customerCollectionId != null && row.customerCollectionId !== '') {
    return `/customer-collections/${row.customerCollectionId}`;
  }

  if (row.customerReceivableId != null && row.customerReceivableId !== '') {
    return `/customer-receivables/${row.customerReceivableId}`;
  }

  // An opening row has neither: the opening entry is its only related record.
  if (row.financialOpeningEntryId != null && row.financialOpeningEntryId !== '') {
    return `/opening-entries/${row.financialOpeningEntryId}`;
  }

  return null;
}

/**
 * The customer side of a Cari's current account.
 *
 * Kept apart from the supplier statement on purpose: a Cari that both supplies
 * and buys holds two positions, and a single netted number would describe
 * neither of them.
 */
export default function ReceivableStatementPanel({ partyId }: ReceivableStatementPanelProps) {
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [projectId, setProjectId] = useState('');
  const [page, setPage] = useState(1);

  const params: ReceivableStatementParams = {
    fromDate,
    toDate,
    projectId,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const statement = useQuery({
    queryKey: ['receivable-statement', partyId, params],
    queryFn: () => getReceivableStatement(partyId, params),
    staleTime: 0,
  });

  const projects = useQuery({
    queryKey: ['projects', { pageSize: 200, includeArchived: true }],
    queryFn: () => listProjects({ pageSize: 200, includeArchived: true }),
  });

  function replaceFilter(apply: () => void): void {
    apply();
    setPage(1);
  }

  return (
    <section className="finance-panel" aria-label="Müşteri Alacak Ekstresi">
      <Card>
        <CardHeader
          title="Müşteri Alacak Ekstresi"
          description="Bakiyeler kesinleşmiş hareketlerden türetilir; React tarafında hesaplanmaz."
        />
        <CardBody>
          <p className="mb-4 text-sm text-neutral-600">{CUSTOMER_STATEMENT_BALANCE_NOTE}</p>

          <div className="mb-4 grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
            <Input
              type="date"
              label="Başlangıç tarihi"
              value={fromDate}
              aria-label="Müşteri ekstresi başlangıç tarihi"
              onChange={(event) => replaceFilter(() => setFromDate(event.target.value))}
            />
            <Input
              type="date"
              label="Bitiş tarihi"
              value={toDate}
              aria-label="Müşteri ekstresi bitiş tarihi"
              onChange={(event) => replaceFilter(() => setToDate(event.target.value))}
            />
            <Select
              label="Proje"
              value={projectId}
              aria-label="Müşteri ekstresi projesi"
              onChange={(event) => replaceFilter(() => setProjectId(event.target.value))}
            >
              <option value="">Tüm projeler</option>
              {projects.data?.items.map((project) => (
                <option key={project.id} value={project.id}>
                  {project.code} · {project.name}
                </option>
              ))}
            </Select>
          </div>

          {statement.isPending && (
            <LoadingBlock label="Müşteri alacak ekstresi yükleniyor…" rows={4} />
          )}
          {statement.isError && (
            <Alert tone="danger" title="Ekstre yüklenemedi">
              {toFinanceErrorMessage(statement.error)}
            </Alert>
          )}

          {statement.isSuccess && (
            <>
              <dl className="mb-4 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Açılış Bakiyesi</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(statement.data.openingBalance)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Alacak Artışı</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(statement.data.totalReceivableIncrease)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Tahsilatlar</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(statement.data.totalCollections)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Kapanış Bakiyesi</dt>
                  <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                    {formatTry(statement.data.closingBalance)}
                  </dd>
                </div>
              </dl>

              {statement.data.rows.items.length === 0 ? (
                <EmptyState
                  title="Hareket bulunamadı"
                  description="Bu filtreye uyan müşteri alacak hareketi yok."
                />
              ) : (
                <>
                  <div className="overflow-x-auto">
                    <table className="w-full min-w-[48rem] border-collapse text-left text-sm">
                      <thead>
                        <tr className="border-b border-border text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                          <th scope="col" className="py-2 pr-3">
                            Tarih
                          </th>
                          <th scope="col" className="py-2 pr-3">
                            Tür
                          </th>
                          <th scope="col" className="py-2 pr-3">
                            Referans
                          </th>
                          <th scope="col" className="py-2 pr-3">
                            Açıklama
                          </th>
                          <th scope="col" className="py-2 pr-3">
                            Proje
                          </th>
                          <th scope="col" className="py-2 pr-3">
                            Alacak Artışı
                          </th>
                          <th scope="col" className="py-2 pr-3">
                            Tahsilat
                          </th>
                          <th scope="col" className="py-2">
                            Bakiye
                          </th>
                        </tr>
                      </thead>
                      <tbody>
                        {statement.data.rows.items.map((row) => {
                          const href = rowHref(row);

                          return (
                            <tr key={row.movementId} className="border-b border-border">
                              <td className="py-2 pr-3">{row.date}</td>
                              <td className="py-2 pr-3">
                                {FINANCIAL_MOVEMENT_KIND_LABELS[row.movementType]}
                              </td>
                              <td className="py-2 pr-3">
                                {href === null ? (
                                  row.referenceNumber
                                ) : (
                                  <Link to={href} className="text-accent-700 hover:underline">
                                    {row.referenceNumber}
                                  </Link>
                                )}
                              </td>
                              <td className="py-2 pr-3">{row.description}</td>
                              <td className="py-2 pr-3">
                                {row.projectId === null ? (
                                  '—'
                                ) : (
                                  <Link
                                    to={`/projects/${row.projectId}`}
                                    className="text-accent-700 hover:underline"
                                  >
                                    {row.projectCode ?? row.projectId}
                                  </Link>
                                )}
                              </td>
                              <td className="py-2 pr-3 font-mono tabular-nums">
                                {row.increase === 0 ? '—' : formatTry(row.increase)}
                              </td>
                              <td className="py-2 pr-3 font-mono tabular-nums">
                                {row.decrease === 0 ? '—' : formatTry(row.decrease)}
                              </td>
                              <td className="py-2 font-mono tabular-nums">
                                {formatTry(row.runningBalance)}
                              </td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>

                  <Pager
                    page={statement.data.rows.page}
                    pageSize={statement.data.rows.pageSize}
                    totalCount={statement.data.rows.totalCount}
                    onPageChange={setPage}
                  />
                </>
              )}
            </>
          )}
        </CardBody>
      </Card>
    </section>
  );
}
