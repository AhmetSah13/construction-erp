import { useQuery } from '@tanstack/react-query';

import { Card, CardBody, CardHeader } from '../ui/Card';
import { Alert, LoadingBlock } from '../ui/Feedback';
import { PROJECT_RECEIVABLE_SUMMARY_NOTE } from './customerFinanceCopy';
import { toFinanceErrorMessage } from './financeErrorMessage';
import { getProjectRevenueSummary } from './financeSummariesApi';
import { formatTry } from './money';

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
        <CardHeader
          title="Müşteri Alacak Özeti"
          description="Özet, kesinleşmiş alacak hareketlerinden türetilir; React tarafında hesaplanmaz."
        />
        <CardBody>
          <p className="mb-4 text-sm text-neutral-600">{PROJECT_RECEIVABLE_SUMMARY_NOTE}</p>

          {summary.isPending && <LoadingBlock label="Müşteri alacak özeti yükleniyor…" rows={4} />}
          {summary.isError && (
            <Alert tone="danger" title="Özet yüklenemedi">
              {toFinanceErrorMessage(summary.error)}
            </Alert>
          )}

          {summary.isSuccess && (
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
          )}
        </CardBody>
      </Card>
    </section>
  );
}
