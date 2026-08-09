import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { formatTry } from '../finance/money';
import { Badge, StatusBadge } from '../ui/Badge';
import Button, { ButtonLink } from '../ui/Button';
import { Card, CardBody, CardHeader } from '../ui/Card';
import ConfirmDialog from '../ui/ConfirmDialog';
import { LoadingBlock } from '../ui/Feedback';
import PageError from '../ui/PageError';
import PageHeader from '../ui/PageHeader';
import {
  getProjectMaterialIssue,
  postProjectMaterialIssue,
  reverseProjectMaterialIssue,
} from './projectMaterialIssuesApi';

type ConfirmKind = 'post' | 'reverse' | null;

export default function ProjectMaterialIssueDetailPage() {
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [confirmKind, setConfirmKind] = useState<ConfirmKind>(null);
  const [dialogError, setDialogError] = useState<string | null>(null);

  const issue = useQuery({
    queryKey: ['project-material-issue', id],
    queryFn: () => getProjectMaterialIssue(id!),
    enabled: id !== undefined,
  });

  const refresh = async () => {
    setConfirmKind(null);
    setDialogError(null);
    await queryClient.invalidateQueries({ queryKey: ['project-material-issue', id] });
    await queryClient.invalidateQueries({ queryKey: ['project-material-issues'] });
    await queryClient.invalidateQueries({ queryKey: ['stock-on-hand'] });
    await queryClient.invalidateQueries({ queryKey: ['project-cost-summary'] });
  };

  const post = useMutation({
    mutationFn: () => postProjectMaterialIssue(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const reverse = useMutation({
    mutationFn: () => reverseProjectMaterialIssue(id!),
    onSuccess: refresh,
    onError: (error: unknown) => setDialogError(toMessage(error)),
  });

  const confirmPending = post.isPending || reverse.isPending;

  function openConfirm(kind: Exclude<ConfirmKind, null>): void {
    setDialogError(null);
    setConfirmKind(kind);
  }

  function closeConfirm(): void {
    if (!confirmPending) {
      setDialogError(null);
      setConfirmKind(null);
    }
  }

  if (issue.isPending) {
    return <LoadingBlock label="Proje malzeme çıkışı yükleniyor..." rows={6} />;
  }

  if (issue.isError) {
    return <PageError title="Proje malzeme çıkışı yüklenemedi">{toMessage(issue.error)}</PageError>;
  }

  const data = issue.data;

  return (
    <section>
      <PageHeader
        title={data.issueNumber}
        description="Proje Malzeme Çıkışı Detayı"
        actions={
          <>
            {data.status === 'Draft' && (
              <>
                <ButtonLink
                  to={`/inventory/project-material-issues/${data.id}/edit`}
                  variant="outline"
                >
                  Düzenle
                </ButtonLink>
                <Button variant="primary" onClick={() => openConfirm('post')}>
                  Kesinleştir
                </Button>
              </>
            )}
            {data.status === 'Posted' && (
              <>
                <ButtonLink
                  to={`/inventory/project-material-returns/new?projectMaterialIssueId=${data.id}`}
                  variant="outline"
                >
                  Malzeme İade Et
                </ButtonLink>
                <Button variant="destructive" onClick={() => openConfirm('reverse')}>
                  Ters Çevir
                </Button>
              </>
            )}
          </>
        }
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <StatusBadge status={data.status} />
        {data.status === 'Draft' && (
          <Badge tone="neutral">Taslak, henüz stok azaltmaz veya proje maliyeti oluşturmaz</Badge>
        )}
      </div>

      <Card className="mb-4">
        <CardHeader title="Belge Bilgileri" />
        <CardBody>
          <dl className="grid gap-4 sm:grid-cols-2">
            <div>
              <dt className="text-xs font-medium text-neutral-500">Proje</dt>
              <dd className="mt-1 text-sm">
                <Link
                  to={`/projects/${data.projectId}`}
                  className="text-accent-700 hover:underline"
                >
                  {data.projectCode} · {data.projectName}
                </Link>
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Depo</dt>
              <dd className="mt-1 text-sm text-neutral-900">
                {data.warehouseCode} - {data.warehouseName}
              </dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">Çıkış Tarihi</dt>
              <dd className="mt-1 text-sm text-neutral-900">{data.issueDate}</dd>
            </div>
            <div>
              <dt className="text-xs font-medium text-neutral-500">
                {data.status === 'Draft' ? 'Maliyet (henüz belirlenmedi)' : 'Toplam Maliyet'}
              </dt>
              <dd className="mt-1 font-mono text-sm tabular-nums text-neutral-900">
                {data.status === 'Draft' ? '—' : formatTry(data.totalCost)}
              </dd>
            </div>
            {data.note !== null && data.note !== '' && (
              <div className="sm:col-span-2">
                <dt className="text-xs font-medium text-neutral-500">Açıklama</dt>
                <dd className="mt-1 text-sm text-neutral-900">{data.note}</dd>
              </div>
            )}
          </dl>
        </CardBody>
      </Card>

      <Card className="mb-4">
        <div className="overflow-x-auto">
          <table className="w-full min-w-[52rem] border-collapse text-left text-sm">
            <thead>
              <tr className="border-b border-border bg-neutral-50 text-2xs font-semibold tracking-wide text-neutral-600 uppercase">
                <th className="px-4 py-2.5" scope="col">
                  Ürün
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Miktar
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Birim Maliyet
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  Satır Maliyeti
                </th>
                <th className="px-4 py-2.5 text-right" scope="col">
                  İade Edilebilir
                </th>
              </tr>
            </thead>
            <tbody>
              {data.lines.map((line) => (
                <tr key={line.id} className="border-b border-border">
                  <td className="px-4 py-2.5">
                    {line.productCode} - {line.productName}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {line.quantity} {line.unitOfMeasureCode}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {line.unitCost === null ? '—' : formatTry(line.unitCost)}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {line.lineCost === null ? '—' : formatTry(line.lineCost)}
                  </td>
                  <td className="px-4 py-2.5 text-right font-mono tabular-nums">
                    {line.remainingReturnableQuantity} {line.unitOfMeasureCode}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>

      <ConfirmDialog
        open={confirmKind === 'post'}
        title={`${data.issueNumber} kesinleştirilsin mi?`}
        description={
          <p>
            Bu malzeme çıkışı kesinleştirilecek; stok azalacak ve maliyet, depo ortalaması üzerinden
            dondurularak projeye işlenecek. Değerleme başlatılmadıysa işlem reddedilir.
          </p>
        }
        confirmLabel="Çıkışı Kesinleştir"
        pendingLabel="Kesinleştiriliyor…"
        pending={post.isPending}
        error={confirmKind === 'post' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (!post.isPending) {
            setDialogError(null);
            post.mutate();
          }
        }}
      />

      <ConfirmDialog
        open={confirmKind === 'reverse'}
        title={`${data.issueNumber} ters çevrilsin mi?`}
        description={
          <p>
            Bu malzeme çıkışı için eşit tutarda ters stok ve proje maliyeti kaydı oluşturulacak.
            Post edilmiş bir iade varsa ters çevirme reddedilir.
          </p>
        }
        confirmLabel="Ters Çevir"
        pendingLabel="Ters çevriliyor…"
        pending={reverse.isPending}
        tone="destructive"
        error={confirmKind === 'reverse' ? dialogError : null}
        onCancel={closeConfirm}
        onConfirm={() => {
          if (!reverse.isPending) {
            setDialogError(null);
            reverse.mutate();
          }
        }}
      />
    </section>
  );
}
