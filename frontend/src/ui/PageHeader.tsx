import type { ReactNode } from 'react';

import { cn } from './cn';

interface PageHeaderProps {
  readonly title: string;
  readonly description?: string | undefined;
  /** The page's actions. The primary one goes last, where the eye ends up. */
  readonly actions?: ReactNode | undefined;
  readonly className?: string | undefined;
}

/** The title block at the top of a page, above its content. */
export default function PageHeader({ title, description, actions, className }: PageHeaderProps) {
  return (
    <header className={cn('mb-5 flex flex-wrap items-start justify-between gap-3', className)}>
      <div className="min-w-0">
        <h2 className="text-xl font-semibold text-neutral-900">{title}</h2>
        {description !== undefined && (
          <p className="mt-1 max-w-content-narrow text-sm text-neutral-600">{description}</p>
        )}
      </div>

      {actions !== undefined && (
        <div className="flex shrink-0 flex-wrap items-center gap-2">{actions}</div>
      )}
    </header>
  );
}
