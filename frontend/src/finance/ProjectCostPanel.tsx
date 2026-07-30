import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';

import { toMessage } from '../api/errorMessage';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Input } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { getProjectCostSummary, type ProjectCostSummaryParams } from './financeSummariesApi';
import { formatTry } from './money';

interface ProjectCostPanelProps {
  readonly projectId: string;
}

export default function ProjectCostPanel({ projectId }: ProjectCostPanelProps) {
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');

  const params: ProjectCostSummaryParams = {
    fromDate,
    toDate,
    includeMonthlyBreakdown: true,
  };

  const summary = useQuery({
    queryKey: ['project-cost-summary', projectId, params],
    queryFn: () => getProjectCostSummary(projectId, params),
    staleTime: 0,
  });

  return (
    <section className="finance-panel" aria-label="Proje Maliyeti">
      <Card>
        <CardHeader
          title="Proje Maliyeti"
          description="Özet, kesinleşmiş gider hareketlerinden türetilir; React tarafında hesaplanmaz."
        />
        <CardBody>
          <p className="mb-4 text-sm text-neutral-600">
            Tedarikçi ödemeleri proje maliyetini azaltmaz; yalnızca tedarikçi borcunu kapatır.
          </p>

          <div className="mb-4 grid gap-4 sm:grid-cols-2">
            <Input
              type="date"
              label="Başlangıç tarihi"
              value={fromDate}
              aria-label="Maliyet başlangıç tarihi"
              onChange={(event) => setFromDate(event.target.value)}
            />
            <Input
              type="date"
              label="Bitiş tarihi"
              value={toDate}
              aria-label="Maliyet bitiş tarihi"
              onChange={(event) => setToDate(event.target.value)}
            />
          </div>

          {summary.isPending && <LoadingBlock label="Proje maliyeti yükleniyor…" rows={4} />}
          {summary.isError && (
            <Alert tone="danger" title="Özet yüklenemedi">
              {toMessage(summary.error)}
            </Alert>
          )}

          {summary.isSuccess && (
            <>
              <dl className="grid gap-3 sm:grid-cols-2">
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Kesinleşmiş giderler</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(summary.data.postedExpenseAmount)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Ters çevrilen giderler</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(summary.data.reversedExpenseAmount)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Net proje maliyeti</dt>
                  <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                    {formatTry(summary.data.netProjectCost)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Tedarikçi ödemeleri</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(summary.data.supplierPaymentAmount)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5 sm:col-span-2">
                  <dt className="text-xs font-medium text-neutral-500">Kesinleşmiş gider sayısı</dt>
                  <dd className="mt-1 text-sm text-neutral-900">
                    {summary.data.postedExpenseCount}
                  </dd>
                </div>
              </dl>

              {summary.data.monthlyBreakdown.length > 0 && (
                <div className="mt-4 overflow-x-auto">
                  <table className="w-full min-w-[28rem] border-collapse text-left text-sm">
                    <thead>
                      <tr className="border-b border-border text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                        <th scope="col" className="py-2 pr-3">
                          Ay
                        </th>
                        <th scope="col" className="py-2 pr-3">
                          Kesinleşmiş
                        </th>
                        <th scope="col" className="py-2 pr-3">
                          Ters çevrilen
                        </th>
                        <th scope="col" className="py-2 pr-3">
                          Net maliyet
                        </th>
                        <th scope="col" className="py-2">
                          Ödemeler
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {summary.data.monthlyBreakdown.map((row) => (
                        <tr key={`${row.year}-${row.month}`} className="border-b border-border">
                          <td className="py-2 pr-3">
                            {row.year}-{String(row.month).padStart(2, '0')}
                          </td>
                          <td className="py-2 pr-3 font-mono tabular-nums">
                            {formatTry(row.postedExpenseAmount)}
                          </td>
                          <td className="py-2 pr-3 font-mono tabular-nums">
                            {formatTry(row.reversedExpenseAmount)}
                          </td>
                          <td className="py-2 pr-3 font-mono tabular-nums">
                            {formatTry(row.netProjectCost)}
                          </td>
                          <td className="py-2 font-mono tabular-nums">
                            {formatTry(row.supplierPaymentAmount)}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </>
          )}
        </CardBody>
      </Card>
    </section>
  );
}
