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
    <nav className="pager" aria-label="Pagination">
      <button type="button" onClick={() => onPageChange(page - 1)} disabled={page <= 1}>
        Previous
      </button>

      <span className="pager__status">
        {totalCount === 0
          ? 'No records'
          : `${first}–${last} of ${totalCount} · page ${page} of ${totalPages}`}
      </span>

      <button type="button" onClick={() => onPageChange(page + 1)} disabled={page >= totalPages}>
        Next
      </button>
    </nav>
  );
}
