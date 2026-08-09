import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';

import { toMessage } from '../api/errorMessage';
import { Card, CardBody, CardHeader } from '../ui/Card';
import Disclosure from '../ui/Disclosure';
import { Input } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { getProjectCostSummary, type ProjectCostSummaryParams } from './financeSummariesApi';
import { formatTry } from './money';
import { PROJECT_SUPPLIER_POSITION_NOTE } from './openingEntryCopy';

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
        <CardHeader title="Proje Maliyeti" />
        <CardBody>
          <p className="mb-1 text-sm text-neutral-600">
            Tedarikçi ödemeleri proje maliyetini azaltmaz; yalnızca tedarikçi borcunu kapatır.
          </p>

          <Disclosure summary="Nasıl hesaplanır?" className="mb-4">
            <p>
              Bu özet, kesinleşmiş (Posted) gider ve malzeme hareketlerinden otomatik olarak
              hesaplanır; manuel bir hesaplama veya tahmin içermez.
            </p>
          </Disclosure>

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

              {/* Material issue/return cost (INV-06B) is additive to the expense figures
                  above, not folded into Net Proje Maliyeti, so that field keeps its
                  existing meaning; Toplam Proje Maliyeti is the combined headline figure. */}
              <section className="mt-4" aria-label="Malzeme Maliyeti">
                <h4 className="text-sm font-semibold text-neutral-800">Malzeme Maliyeti</h4>
                <dl className="mt-2 grid gap-3 sm:grid-cols-2">
                  <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                    <dt className="text-xs font-medium text-neutral-500">Malzeme Çıkış Maliyeti</dt>
                    <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                      {formatTry(summary.data.materialIssueCostAmount ?? 0)}
                    </dd>
                  </div>
                  <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                    <dt className="text-xs font-medium text-neutral-500">Malzeme İade Kredisi</dt>
                    <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                      {formatTry(summary.data.materialReturnCreditAmount ?? 0)}
                    </dd>
                  </div>
                  <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                    <dt className="text-xs font-medium text-neutral-500">Net Malzeme Maliyeti</dt>
                    <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                      {formatTry(summary.data.netMaterialCost ?? 0)}
                    </dd>
                  </div>
                  <div className="rounded-md border border-border bg-accent-50 px-3 py-2.5">
                    <dt className="text-xs font-medium text-neutral-500">Toplam Proje Maliyeti</dt>
                    <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                      {formatTry(summary.data.totalProjectCost ?? summary.data.netProjectCost)}
                    </dd>
                  </div>
                </dl>
              </section>

              {/* The opening position is reported under its own names, outside the
                  cost figures above, so Net Proje Maliyeti keeps its meaning. */}
              <section
                className="opening-position-panel mt-4"
                aria-label="Açılış Tedarikçi Pozisyonu"
              >
                <h4 className="text-sm font-semibold text-neutral-800">
                  Açılış Tedarikçi Pozisyonu
                </h4>
                <Disclosure summary="Nasıl hesaplanır?" className="mt-1 mb-3">
                  <p>{PROJECT_SUPPLIER_POSITION_NOTE}</p>
                </Disclosure>
                <dl className="grid gap-3 sm:grid-cols-3">
                  <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                    <dt className="text-xs font-medium text-neutral-500">Açılış Tedarikçi Borcu</dt>
                    <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                      {formatTry(summary.data.openingSupplierPayableAmount ?? 0)}
                    </dd>
                  </div>
                  <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                    <dt className="text-xs font-medium text-neutral-500">
                      Açılış Borcundan Kapatılan
                    </dt>
                    <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                      {formatTry(summary.data.openingSupplierPayableSettledAmount ?? 0)}
                    </dd>
                  </div>
                  <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                    <dt className="text-xs font-medium text-neutral-500">
                      Toplam Açık Tedarikçi Pozisyonu
                    </dt>
                    <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                      {formatTry(summary.data.outstandingSupplierPosition ?? 0)}
                    </dd>
                  </div>
                </dl>
              </section>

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
