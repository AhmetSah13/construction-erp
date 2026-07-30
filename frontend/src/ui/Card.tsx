import type { ReactNode } from 'react';

import { cn } from './cn';

interface CardProps {
  readonly className?: string | undefined;
  readonly children: ReactNode;
}

/**
 * A bordered panel on the sunken page background.
 *
 * Definition rather than elevation: a hairline border and a barely visible
 * shadow. Cards are containers for dense content, not oversized tiles, so the
 * padding is supplied by `CardBody` and can be dropped entirely for a table
 * that should meet the card's edges.
 */
export function Card({ className, children }: CardProps) {
  return (
    // A `div`, not a `section`: a card is a visual grouping, and an unnamed
    // landmark only adds noise to the list a screen-reader user navigates by.
    <div className={cn('rounded-lg border border-border bg-surface shadow-xs', className)}>
      {children}
    </div>
  );
}

interface CardHeaderProps {
  readonly title: string;
  readonly description?: string | undefined;
  /** Right-aligned controls: a filter, a link to the full list. */
  readonly action?: ReactNode | undefined;
}

export function CardHeader({ title, description, action }: CardHeaderProps) {
  return (
    <header className="flex flex-wrap items-start justify-between gap-3 border-b border-border px-4 py-3">
      <div className="min-w-0">
        <h3 className="text-base font-semibold text-neutral-900">{title}</h3>
        {description !== undefined && (
          <p className="mt-0.5 text-xs text-neutral-500">{description}</p>
        )}
      </div>

      {action !== undefined && <div className="shrink-0">{action}</div>}
    </header>
  );
}

export function CardBody({ className, children }: CardProps) {
  return <div className={cn('p-4', className)}>{children}</div>;
}

export function CardFooter({ className, children }: CardProps) {
  return (
    <footer className={cn('border-t border-border bg-neutral-25 px-4 py-3', className)}>
      {children}
    </footer>
  );
}
