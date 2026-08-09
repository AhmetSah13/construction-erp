import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { Badge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import {
  getStockDocument,
  postStockDocument,
  reasonLabel,
  reverseStockDocument,
  stockDocumentPagePath,
  stockDocumentStatusLabel,
  stockDocumentTypeLabel,
  type StockDocumentType,
} from './stockDocumentsApi';

interface StockDocumentDetailPageProps {
  readonly type: StockDocumentType;
}

export default function StockDocumentDetailPage({ type }: StockDocumentDetailPageProps) {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const basePath = stockDocumentPagePath(type);

  const document = useQuery({
    queryKey: ['stock-document', type, id],
    queryFn: () => getStockDocument(type, id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    await queryClient.invalidateQueries({ queryKey: ['stock-document', type, id] });
    await queryClient.invalidateQueries({ queryKey: ['stock-documents', type] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
  };

  const post = useMutation({ mutationFn: () => postStockDocument(type, id!), onSuccess: refresh });
  const reverse = useMutation({
    mutationFn: () => reverseStockDocument(type, id!),
    onSuccess: refresh,
  });

  if (document.isPending) {
    return <LoadingBlock label="Stok belgesi yükleniyor..." rows={6} />;
  }

  if (document.isError) {
    return <PageError title="Stok belgesi yüklenemedi">{toMessage(document.error)}</PageError>;
  }

  const data = document.data;

  return (
    <section>
      <PageHeader
        title={data.documentNumber}
        description={stockDocumentTypeLabel(type)}
        actions={
          <>
            {data.status === 'Draft' && (
              <>
                <ButtonLink to={`${basePath}/${data.id}/edit`} variant="outline">
                  Düzenle
                </ButtonLink>
                <Button variant="primary" disabled={post.isPending} onClick={() => post.mutate()}>
                  {post.isPending ? 'Post ediliyor...' : 'Post Et'}
                </Button>
              </>
            )}
            {data.status === 'Posted' && (
              <Button
                variant="outline"
                disabled={reverse.isPending}
                onClick={() => reverse.mutate()}
              >
                {reverse.isPending ? 'Ters çevriliyor...' : 'Ters Çevir'}
              </Button>
            )}
          </>
        }
      />

      {(post.isError || reverse.isError) && (
        <Alert tone="danger" className="mb-4" title="İşlem başarısız">
          {toMessage(post.error ?? reverse.error)}
        </Alert>
      )}

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <Badge
          tone={
            data.status === 'Draft' ? 'warning' : data.status === 'Posted' ? 'success' : 'neutral'
          }
        >
          {stockDocumentStatusLabel(data.status)}
        </Badge>
      </div>

      <Card className="mb-4">
        <CardHeader title="Belge Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Belge Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.documentDate}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Neden</dt>
              <dd className="mt-1 text-sm text-neutral-900">{reasonLabel(data.reasonCode)}</dd>
            </div>
            <div className="sm:col-span-2">
              <dt className="text-xs font-medium text-neutral-500">Açıklama</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.note}</dd>
            </div>
          </dl>
        </CardBody>
      </Card>

      <Card>
        <div className="overflow-x-auto">
          <table className="w-full min-w-[48rem] border-collapse text-left text-sm">
            <thead>
              <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                <th className="px-4 py-2.5" scope="col">
                  Ürün
                </th>
                <th className="px-4 py-2.5" scope="col">
                  Depo
                </th>
                <th className="px-4 py-2.5" scope="col">
                  Yön
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Miktar
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Birim Maliyet
                </th>
              </tr>
            </thead>
            <tbody>
              {data.lines.map((line) => (
                <tr key={line.id} className="border-b border-border">
                  <td className="px-4 py-2.5">
                    {line.productCode} - {line.productName}
                  </td>
                  <td className="px-4 py-2.5">
                    {line.warehouseCode} - {line.warehouseName}
                  </td>
                  <td className="px-4 py-2.5">{line.direction === 'In' ? 'Giriş' : 'Çıkış'}</td>
                  <td className="px-4 py-2.5 text-right">
                    {line.quantity} {line.unitOfMeasureCode}
                  </td>
                  <td className="px-4 py-2.5 text-right">
                    {line.unitCost === null ? '—' : line.unitCost}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>
    </section>
  );
}
