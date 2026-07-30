import Button from '../ui/Button';

interface PagerProps {
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
  readonly onPageChange: (page: number) => void;
}

/**
 * Previous/next paging. The API returns the total, so the control can say where the reader
 * is rather than only whether another page exists.
 */
export default function Pager({ page, pageSize, totalCount, onPageChange }: PagerProps) {
  const totalPages = Math.max(Math.ceil(totalCount / pageSize), 1);
  const first = totalCount === 0 ? 0 : (page - 1) * pageSize + 1;
  const last = Math.min(page * pageSize, totalCount);

  return (
    <nav className="mt-4 flex flex-wrap items-center justify-between gap-3" aria-label="Sayfalama">
      <Button
        type="button"
        variant="outline"
        size="sm"
        onClick={() => onPageChange(page - 1)}
        disabled={page <= 1}
      >
        Önceki
      </Button>

      <span className="text-sm text-neutral-600">
        {totalCount === 0
          ? 'Kayıt yok'
          : `${first}–${last} / ${totalCount} · sayfa ${page} / ${totalPages}`}
      </span>

      <Button
        type="button"
        variant="outline"
        size="sm"
        onClick={() => onPageChange(page + 1)}
        disabled={page >= totalPages}
      >
        Sonraki
      </Button>
    </nav>
  );
}
