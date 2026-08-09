import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ClipboardList, Plus } from 'lucide-react';
import { Link } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { DEFAULT_PAGE_SIZE } from '../api/pagination';
import { Badge } from '../ui/Badge';
import { ButtonLink } from '../ui/Button';
import { Card } from '../ui/Card';
import { Alert, EmptyState, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  listStockDocuments,
  postStockDocument,
  stockDocumentPagePath,
  stockDocumentStatusLabel,
  stockDocumentTypeLabel,
  type StockDocumentType,
} from './stockDocumentsApi';

interface StockDocumentsListPageProps {
  readonly type: StockDocumentType;
}

export default function StockDocumentsListPage({ type }: StockDocumentsListPageProps) {
  const queryClient = useQueryClient();
  const basePath = stockDocumentPagePath(type);
  const title = type === 'OpeningStock' ? 'Açılış Stokları' : 'Stok Düzeltmeleri';

  const documents = useQuery({
    queryKey: ['stock-documents', type],
    queryFn: () => listStockDocuments(type, { page: 1, pageSize: DEFAULT_PAGE_SIZE }),
  });

  const post = useMutation({
    mutationFn: (id: string) => postStockDocument(type, id),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['stock-documents', type] });
      await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    },
  });

  return (
    <section>
      <PageHeader
        title={title}
        description={`${stockDocumentTypeLabel(type)} belgelerini yönetin.`}
        actions={
          <ButtonLink to={`${basePath}/new`} variant="primary">
            <Plus className="size-4" aria-hidden="true" />
            Yeni Belge
          </ButtonLink>
        }
      />

      {post.isError && (
        <Alert tone="danger" className="mb-4" title="Post işlemi başarısız">
          {toMessage(post.error)}
        </Alert>
      )}

      {documents.isPending && <LoadingBlock label="Stok belgeleri yükleniyor..." rows={6} />}
      {documents.isError && (
        <Alert tone="danger" title="Stok belgeleri yüklenemedi">
          {toMessage(documents.error)}
        </Alert>
      )}

      {/* No "Yeni" button in the empty state: the page header already carries
          that exact action a few centimetres above, and always. Two buttons
          with the same words pointing at the same page is one choice too
          many, and it made the pair ambiguous to anything selecting them by
          name. */}
      {documents.isSuccess &&
        (documents.data.items.length === 0 ? (
          <EmptyState
            icon={ClipboardList}
            title="Belge bulunamadı"
            description="Bu akışta henüz stok belgesi yok. Yukarıdaki Yeni Belge düğmesiyle bir belge oluşturabilirsiniz."
          />
        ) : (
          <Card>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[48rem] border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                    <th className="px-4 py-2.5" scope="col">
                      Belge No
                    </th>
                    <th className="px-4 py-2.5" scope="col">
                      Tarih
                    </th>
                    <th className="px-4 py-2.5" scope="col">
                      Durum
                    </th>
                    <th className="px-4 py-2.5" scope="col">
                      Satır
                    </th>
                    <th className="px-4 py-2.5 text-right" scope="col">
                      İşlem
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {documents.data.items.map((document) => (
                    <tr key={document.id} className="border-b border-border hover:bg-neutral-25">
                      <th className="px-4 py-2.5 font-medium" scope="row">
                        <Link
                          to={`${basePath}/${document.id}`}
                          className="text-accent-700 hover:underline"
                        >
                          {document.documentNumber}
                        </Link>
                      </th>
                      <td className="px-4 py-2.5">{document.documentDate}</td>
                      <td className="px-4 py-2.5">
                        <Badge
                          tone={
                            document.status === 'Draft'
                              ? 'warning'
                              : document.status === 'Posted'
                                ? 'success'
                                : 'neutral'
                          }
                        >
                          {stockDocumentStatusLabel(document.status)}
                        </Badge>
                      </td>
                      <td className="px-4 py-2.5">{document.lines.length}</td>
                      <td className="px-4 py-2.5 text-right">
                        {document.status === 'Draft' && (
                          <button
                            type="button"
                            className="text-sm font-medium text-accent-700 hover:underline disabled:text-neutral-400"
                            disabled={post.isPending}
                            onClick={() => post.mutate(document.id)}
                          >
                            Post Et
                          </button>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        ))}
    </section>
  );
}
