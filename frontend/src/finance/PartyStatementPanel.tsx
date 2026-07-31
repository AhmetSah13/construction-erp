import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import Pager from '../components/Pager';
import { listProjects } from '../projects/projectsApi';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input, Select } from '../ui/Field';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import {
  FINANCIAL_MOVEMENT_KIND_LABELS,
  getPartyStatement,
  type PartyStatementParams,
} from './financeSummariesApi';
import { formatTry } from './money';

interface PartyStatementPanelProps {
  readonly partyId: string;
}

export default function PartyStatementPanel({ partyId }: PartyStatementPanelProps) {
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [projectId, setProjectId] = useState('');
  const [page, setPage] = useState(1);

  const params: PartyStatementParams = {
    fromDate,
    toDate,
    projectId,
    page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  const statement = useQuery({
    queryKey: ['party-statement', partyId, params],
    queryFn: () => getPartyStatement(partyId, params),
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
    <section className="finance-panel" aria-label="Cari Ekstresi">
      <Card>
        <CardHeader
          title="Cari Ekstresi"
          description="Bakiyeler kesinleşmiş hareketlerden türetilir; React tarafında hesaplanmaz."
        />
        <CardBody>
          <p className="mb-4 text-sm text-neutral-600">
            Pozitif bakiye, işletmenin bu cariye olan borcunu gösterir.
          </p>

          <div className="mb-4 grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
            <Input
              type="date"
              label="Başlangıç tarihi"
              value={fromDate}
              aria-label="Ekstre başlangıç tarihi"
              onChange={(event) => replaceFilter(() => setFromDate(event.target.value))}
            />
            <Input
              type="date"
              label="Bitiş tarihi"
              value={toDate}
              aria-label="Ekstre bitiş tarihi"
              onChange={(event) => replaceFilter(() => setToDate(event.target.value))}
            />
            <Select
              label="Proje"
              value={projectId}
              aria-label="Ekstre projesi"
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

          {statement.isPending && <LoadingBlock label="Cari ekstresi yükleniyor…" rows={4} />}
          {statement.isError && (
            <Alert tone="danger" title="Ekstre yüklenemedi">
              {toMessage(statement.error)}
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
                  <dt className="text-xs font-medium text-neutral-500">Borç</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(statement.data.totalDebit)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Alacak</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(statement.data.totalCredit)}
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
                  description="Bu filtreye uyan ekstre hareketi yok."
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
                            Borç
                          </th>
                          <th scope="col" className="py-2 pr-3">
                            Alacak
                          </th>
                          <th scope="col" className="py-2">
                            Bakiye
                          </th>
                        </tr>
                      </thead>
                      <tbody>
                        {statement.data.rows.items.map((row) => (
                          <tr key={row.movementId} className="border-b border-border">
                            <td className="py-2 pr-3">{row.date}</td>
                            <td className="py-2 pr-3">
                              {FINANCIAL_MOVEMENT_KIND_LABELS[row.movementType]}
                            </td>
                            {/* Opening rows link to the opening entry through the
                                authoritative id; every other row stays plain text. */}
                            <td className="py-2 pr-3">
                              {row.financialOpeningEntryId != null &&
                              row.financialOpeningEntryId !== '' ? (
                                <Link
                                  to={`/opening-entries/${row.financialOpeningEntryId}`}
                                  className="text-accent-700 hover:underline"
                                >
                                  {row.referenceNumber}
                                </Link>
                              ) : (
                                row.referenceNumber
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
                              {row.debit === 0 ? '—' : formatTry(row.debit)}
                            </td>
                            <td className="py-2 pr-3 font-mono tabular-nums">
                              {row.credit === 0 ? '—' : formatTry(row.credit)}
                            </td>
                            <td className="py-2 font-mono tabular-nums">
                              {formatTry(row.runningBalance)}
                            </td>
                          </tr>
                        ))}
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
