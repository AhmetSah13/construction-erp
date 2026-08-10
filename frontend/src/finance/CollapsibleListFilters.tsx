import { ChevronDown, ChevronUp } from 'lucide-react';
import { useState, type ReactNode } from 'react';

import { Card, CardBody } from '../ui/Card';
import { cn } from '../ui/cn';

interface CollapsibleListFiltersProps {
  readonly children: ReactNode;
  /** Non-empty filter values currently applied (excluding pagination). */
  readonly activeFilterCount: number;
  /** Short reminder of which filters are on while the panel is collapsed. */
  readonly activeSummary?: string | undefined;
  readonly fieldsClassName?: string | undefined;
  readonly className?: string | undefined;
}

/**
 * Demo-readability wrapper: heavy Finance list filters stay collapsed by default
 * so the rows remain the first thing seen. Filter behaviour is unchanged.
 */
export default function CollapsibleListFilters({
  children,
  activeFilterCount,
  activeSummary,
  fieldsClassName,
  className,
}: CollapsibleListFiltersProps) {
  const [open, setOpen] = useState(false);
  const label = activeFilterCount > 0 ? `Filtreler (${activeFilterCount} aktif)` : 'Filtreler';

  return (
    <Card className={cn('mb-4', className)}>
      <div className="border-b border-border px-4 py-3">
        <button
          type="button"
          className="inline-flex items-center gap-1.5 text-base font-semibold text-neutral-900"
          aria-expanded={open}
          onClick={() => setOpen((value) => !value)}
        >
          {label}
          {open ? (
            <ChevronUp className="size-4 text-neutral-500" aria-hidden="true" />
          ) : (
            <ChevronDown className="size-4 text-neutral-500" aria-hidden="true" />
          )}
        </button>
        {!open && activeFilterCount > 0 && activeSummary !== undefined && (
          <p className="mt-0.5 text-xs text-neutral-500">{activeSummary}</p>
        )}
        {!open && activeFilterCount === 0 && (
          <p className="mt-0.5 text-xs text-neutral-500">Daraltmak için açın</p>
        )}
      </div>

      {open && <CardBody className={fieldsClassName}>{children}</CardBody>}
    </Card>
  );
}
