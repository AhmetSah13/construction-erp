import type { ComponentType, ReactNode } from 'react';

import { cn } from './cn';
import { Skeleton } from './Feedback';

interface StatTileProps {
  readonly icon: ComponentType<{ className?: string }>;
  readonly label: string;
  /** Pre-formatted — this component never formats currency itself. */
  readonly value: ReactNode;
  /** `true` while the figure is still loading; shows a skeleton instead of `value`. */
  readonly loading?: boolean | undefined;
  /** Reserved for a genuine failure to load — never for "not implemented yet". */
  readonly failed?: boolean | undefined;
  readonly failedMessage?: string | undefined;
  /** The one headline figure on the page gets `emphasis`; the rest stay quiet. */
  readonly emphasis?: boolean | undefined;
  readonly className?: string | undefined;
}

/**
 * A single business figure, sized to be read from across the room.
 *
 * Deliberately not a `Card`: a stat is a number first, not a document with a
 * border around it. `emphasis` is reserved for the one figure a reader should
 * see before anything else on the page — usually only one tile per page uses it.
 */
export default function StatTile({
  icon: Icon,
  label,
  value,
  loading = false,
  failed = false,
  failedMessage = 'Şu anda görüntülenemiyor',
  emphasis = false,
  className,
}: StatTileProps) {
  return (
    <div
      className={cn(
        'flex items-center gap-3 rounded-lg border p-4',
        emphasis ? 'border-accent-200 bg-accent-50' : 'border-border bg-surface',
        className,
      )}
    >
      <span
        className={cn(
          'inline-flex size-9 shrink-0 items-center justify-center rounded-md',
          emphasis ? 'bg-accent-100 text-accent-700' : 'bg-neutral-100 text-neutral-600',
        )}
        aria-hidden="true"
      >
        <Icon className="size-5" />
      </span>

      <span className="min-w-0">
        <span className="block text-xs font-medium text-neutral-600">{label}</span>

        {failed ? (
          <span className="block text-sm text-neutral-500">{failedMessage}</span>
        ) : loading ? (
          <Skeleton className="mt-1 h-7 w-24" />
        ) : (
          <span
            className={cn(
              'block font-mono tabular-nums text-neutral-900',
              emphasis ? 'text-2xl font-semibold' : 'text-lg font-semibold',
            )}
          >
            {value}
          </span>
        )}
      </span>
    </div>
  );
}
