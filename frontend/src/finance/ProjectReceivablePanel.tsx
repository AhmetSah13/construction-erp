import { useQuery } from '@tanstack/react-query';

import { Card, CardBody, CardHeader } from '../ui/Card';
import Disclosure from '../ui/Disclosure';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { PROJECT_RECEIVABLE_SUMMARY_NOTE } from './customerFinanceCopy';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { getProjectRevenueSummary } from './financeSummariesApi';
import { formatTry } from './money';
import { PROJECT_CUSTOMER_POSITION_NOTE } from './openingEntryCopy';

interface ProjectReceivablePanelProps {
  readonly projectId: string;
}

/**
 * The project's operational customer-receivable position.
 *
 * Deliberately not called revenue, profit or invoiced income: these figures come
 * from operational receivable movements, not from accounting documents.
 */
export default function ProjectReceivablePanel({ projectId }: ProjectReceivablePanelProps) {
  const summary = useQuery({
    queryKey: ['project-revenue-summary', projectId],
    queryFn: () => getProjectRevenueSummary(projectId),
    staleTime: 0,
  });

  return (
    <section className="finance-panel mt-4" aria-label="Müşteri Alacak Özeti">
      <Card>
        <CardHeader title="Müşteri Alacak Özeti" />
        <CardBody>
          <p className="mb-1 text-sm text-neutral-600">{PROJECT_RECEIVABLE_SUMMARY_NOTE}</p>

          <Disclosure summary="Nasıl hesaplanır?" className="mb-4">
            <p>
              Bu özet, kesinleşmiş (Posted) alacak hareketlerinden otomatik olarak hesaplanır;
              manuel bir hesaplama veya tahmin içermez.
            </p>
          </Disclosure>

          {summary.isPending && <LoadingBlock label="Müşteri alacak özeti yükleniyor…" rows={4} />}
          {summary.isError && (
            <Alert tone="danger" title="Özet yüklenemedi">
              {toFinanceErrorMessage(summary.error)}
            </Alert>
          )}

          {summary.isSuccess && (
            <>
              <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Kesinleşmiş Alacaklar</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(summary.data.postedReceivableAmount)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Ters Çevrilen Alacaklar</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(summary.data.reversedReceivableAmount)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Net Müşteri Alacağı</dt>
                  <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                    {formatTry(summary.data.netReceivableAmount)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Tahsil Edilen</dt>
                  <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                    {formatTry(summary.data.collectedAmount)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Kalan Alacak</dt>
                  <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                    {formatTry(summary.data.outstandingAmount)}
                  </dd>
                </div>
                <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                  <dt className="text-xs font-medium text-neutral-500">Alacak Kaydı Sayısı</dt>
                  <dd className="mt-1 text-sm text-neutral-900">{summary.data.receivableCount}</dd>
                </div>
              </dl>

              {/* The opening position is reported under its own names, outside the
                receivable figures above, so Net Müşteri Alacağı keeps its meaning. */}
              <section
                className="opening-position-panel mt-4"
                aria-label="Açılış Müşteri Pozisyonu"
              >
                <h4 className="text-sm font-semibold text-neutral-800">Açılış Müşteri Pozisyonu</h4>
                <Disclosure summary="Nasıl hesaplanır?" className="mt-1 mb-3">
                  <p>{PROJECT_CUSTOMER_POSITION_NOTE}</p>
                </Disclosure>
                <dl className="grid gap-3 sm:grid-cols-3">
                  <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                    <dt className="text-xs font-medium text-neutral-500">Açılış Müşteri Alacağı</dt>
                    <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                      {formatTry(summary.data.openingCustomerReceivableAmount ?? 0)}
                    </dd>
                  </div>
                  <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                    <dt className="text-xs font-medium text-neutral-500">
                      Açılış Alacağından Tahsil Edilen
                    </dt>
                    <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                      {formatTry(summary.data.openingCustomerReceivableCollectedAmount ?? 0)}
                    </dd>
                  </div>
                  <div className="rounded-md border border-border bg-neutral-25 px-3 py-2.5">
                    <dt className="text-xs font-medium text-neutral-500">
                      Toplam Açık Müşteri Pozisyonu
                    </dt>
                    <dd className="mt-1 font-mono text-base font-semibold tabular-nums text-neutral-900">
                      {formatTry(summary.data.outstandingCustomerPosition ?? 0)}
                    </dd>
                  </div>
                </dl>
              </section>
            </>
          )}
        </CardBody>
      </Card>
    </section>
  );
}
