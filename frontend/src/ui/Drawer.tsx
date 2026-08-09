import { X } from 'lucide-react';
import { useEffect, useRef, type ReactNode } from 'react';

interface DrawerProps {
  readonly open: boolean;
  readonly title: string;
  readonly onClose: () => void;
  readonly children: ReactNode;
}

/** Everything inside `container` that a keyboard can land on, in document order. */
function focusableWithin(container: HTMLElement): readonly HTMLElement[] {
  return Array.from(
    container.querySelectorAll<HTMLElement>(
      'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])',
    ),
  );
}

/**
 * The mobile navigation panel: a modal drawer sliding in from the left, where a
 * thumb can reach it one-handed.
 *
 * It behaves the way a modal is expected to: Escape closes it, the backdrop
 * closes it, focus moves into it when it opens, Tab cycles inside it, and focus
 * returns to whatever opened it when it closes. That is written out here rather
 * than pulled in from a dialog library, because this is the only modal surface
 * in the product so far and a dependency for one component is not worth it.
 */
export default function Drawer({ open, title, onClose, children }: DrawerProps) {
  const panelRef = useRef<HTMLDivElement>(null);
  const openerRef = useRef<HTMLElement | null>(null);

  useEffect(() => {
    if (!open) {
      return;
    }

    const panel = panelRef.current;

    if (panel === null) {
      return;
    }

    openerRef.current =
      document.activeElement instanceof HTMLElement ? document.activeElement : null;

    // The close button, so the first Tab moves forward through the navigation
    // rather than out of the drawer.
    focusableWithin(panel)[0]?.focus();

    // The page behind a modal must not scroll under the reader's finger.
    const previousOverflow = document.body.style.overflow;

    document.body.style.overflow = 'hidden';

    function handleKeyDown(event: KeyboardEvent): void {
      if (event.key === 'Escape') {
        event.preventDefault();
        onClose();

        return;
      }

      if (event.key !== 'Tab' || panel === null) {
        return;
      }

      const focusable = focusableWithin(panel);
      const first = focusable[0];
      const last = focusable[focusable.length - 1];

      if (first === undefined || last === undefined) {
        return;
      }

      // Wrap at both ends so Tab can never reach the inert page behind.
      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    }

    document.addEventListener('keydown', handleKeyDown);

    return () => {
      document.removeEventListener('keydown', handleKeyDown);
      document.body.style.overflow = previousOverflow;
      openerRef.current?.focus();
    };
  }, [open, onClose]);

  if (!open) {
    return null;
  }

  return (
    <div className="fixed inset-0 z-50 lg:hidden">
      {/* Dimmed, not blurred: the point is to push the page back, not decorate it. */}
      <div className="absolute inset-0 bg-neutral-900/45" onClick={onClose} aria-hidden="true" />

      <div
        ref={panelRef}
        className="absolute inset-y-0 left-0 flex w-drawer max-w-full flex-col bg-surface-inverse shadow-lg"
        role="dialog"
        aria-modal="true"
        aria-label={title}
      >
        <div className="flex h-header shrink-0 items-center justify-between border-b border-border-inverse pr-2 pl-4">
          <span className="text-sm font-semibold text-neutral-0">{title}</span>

          {/* `border-0` and an explicit background: the bare `button` rule in
              `App.css` would otherwise paint this white on the dark panel. */}
          <button
            type="button"
            onClick={onClose}
            className="focus-ring inline-flex size-9 items-center justify-center rounded-md border-0 bg-transparent text-neutral-300 transition-colors hover:bg-white/10 hover:text-neutral-0"
          >
            <X className="size-5" aria-hidden="true" />
            <span className="sr-only">Menüyü kapat</span>
          </button>
        </div>

        <div className="min-h-0 flex-1 overflow-y-auto">{children}</div>
      </div>
    </div>
  );
}
