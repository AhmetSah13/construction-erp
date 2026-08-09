import type { ReactNode } from 'react';

import { cn } from './cn';

interface DisclosureProps {
  /** Plain-language, e.g. "Nasıl hesaplanır?" — never "Details" or "Info". */
  readonly summary: string;
  readonly className?: string | undefined;
  readonly children: ReactNode;
}

/**
 * A collapsed-by-default explanation, opened on demand.
 *
 * For text that is correct and sometimes useful but not something a first-time
 * reader needs in order to find the number they came for — derivation notes,
 * accounting caveats. The headline stays uncluttered; the explanation is one
 * click away, not deleted.
 *
 * A native `<details>`: no script, no focus-trap, and its content stays in the
 * document (screen readers and in-page find both reach it) even while closed.
 */
export default function Disclosure({ summary, className, children }: DisclosureProps) {
  return (
    <details className={cn('group/disclosure', className)}>
      <summary className="focus-ring-inset flex w-fit cursor-pointer list-none items-center gap-1 rounded-sm text-xs font-medium text-accent-700 hover:underline [&::-webkit-details-marker]:hidden">
        {summary}
      </summary>

      <div className="mt-2 text-sm text-neutral-600">{children}</div>
    </details>
  );
}
