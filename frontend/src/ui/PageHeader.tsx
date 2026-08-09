import type { ReactNode } from 'react';

import { cn } from './cn';

interface PageHeaderProps {
  readonly title: string;
  readonly description?: string | undefined;
  /** The page's actions. The primary one goes last, where the eye ends up. */
  readonly actions?: ReactNode | undefined;
  readonly className?: string | undefined;
}

/**
 * The title block at the top of a page, above its content.
 *
 * The way back is not here: `AppLayout` / `ShellBackNav` owns it, so the escape
 * sits in the sticky chrome above this title and stays available even when a
 * page never mounts a header (UX-01). This block is only the page's own name
 * and its actions.
 */
export default function PageHeader({ title, description, actions, className }: PageHeaderProps) {
  return (
    <div className={cn('mb-5', className)}>
      <header className="flex flex-wrap items-start justify-between gap-3">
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
    </div>
  );
}
