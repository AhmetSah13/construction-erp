import { ArrowLeft } from 'lucide-react';
import { Link } from 'react-router-dom';

import { cn } from './cn';

interface BackLinkProps {
  readonly to: string;
  /**
   * The whole phrase, e.g. "Mal Girişlerine dön". Turkish case endings depend on
   * the word they attach to, so the caller writes the sentence rather than the
   * component gluing a suffix onto a noun and getting it wrong.
   */
  readonly children: string;
  readonly className?: string | undefined;
}

/**
 * The way back from a page the reader has gone into.
 *
 * Visual contract: a compact navigation control, never a banner. Transparent at
 * rest; hover only wraps the text and arrow. It is a real `Link` to a real
 * address, never `history.back()`.
 */
export default function BackLink({ to, children, className }: BackLinkProps) {
  return (
    <Link
      to={to}
      className={cn(
        'focus-ring -ml-1 inline-flex h-9 max-w-full items-center gap-1.5 truncate rounded-md px-2',
        'bg-transparent text-sm font-medium text-accent-700',
        'hover:bg-neutral-100 hover:underline',
        className,
      )}
    >
      <ArrowLeft className="size-4 shrink-0" aria-hidden="true" />
      <span className="truncate">{children}</span>
    </Link>
  );
}
