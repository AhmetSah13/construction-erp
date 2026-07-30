import { ChevronDown, LogOut } from 'lucide-react';
import { useEffect, useId, useRef, useState } from 'react';

import { cn } from './cn';

interface UserMenuProps {
  readonly displayName: string;
  readonly email: string;
  readonly signingOut: boolean;
  readonly onSignOut: () => void;
}

/** "Bootstrap Administrator" -> "BA". Falls back to the first letter for a single word. */
function initials(displayName: string): string {
  const words = displayName.trim().split(/\s+/).filter(Boolean);
  const first = words[0]?.[0] ?? '?';
  const last = words.length > 1 ? (words[words.length - 1]?.[0] ?? '') : '';

  return (first + last).toLocaleUpperCase('tr-TR');
}

/**
 * Identity in the header, with sign-out inside it.
 *
 * Signing out is deliberately one level down: it is the least frequent action in
 * the product and the most disruptive to hit by mistake, so it does not get a
 * permanent button competing with the work on the page.
 */
export default function UserMenu({ displayName, email, signingOut, onSignOut }: UserMenuProps) {
  const menuId = useId();
  const [open, setOpen] = useState(false);
  const containerRef = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    if (!open) {
      return;
    }

    function handlePointerDown(event: MouseEvent): void {
      if (
        containerRef.current !== null &&
        event.target instanceof Node &&
        !containerRef.current.contains(event.target)
      ) {
        setOpen(false);
      }
    }

    function handleKeyDown(event: KeyboardEvent): void {
      if (event.key === 'Escape') {
        setOpen(false);
        // Escape should leave the keyboard where it started, not adrift in the page.
        triggerRef.current?.focus();
      }
    }

    document.addEventListener('mousedown', handlePointerDown);
    document.addEventListener('keydown', handleKeyDown);

    return () => {
      document.removeEventListener('mousedown', handlePointerDown);
      document.removeEventListener('keydown', handleKeyDown);
    };
  }, [open]);

  return (
    <div className="relative" ref={containerRef}>
      <button
        type="button"
        ref={triggerRef}
        className={cn(
          'focus-ring flex h-9 items-center gap-2 rounded-md border border-transparent pr-1.5 pl-1.5',
          'text-sm font-medium text-neutral-700 transition-colors hover:bg-neutral-100',
          open && 'border-border bg-neutral-100',
        )}
        aria-expanded={open}
        aria-haspopup="menu"
        aria-controls={open ? menuId : undefined}
        // Narrow screens show only the initials, so the name is stated here and
        // does not depend on which parts happen to be visible.
        aria-label={displayName}
        onClick={() => setOpen((previous) => !previous)}
      >
        <span
          className="inline-flex size-7 items-center justify-center rounded-full bg-accent-100 text-2xs font-semibold text-accent-700"
          aria-hidden="true"
        >
          {initials(displayName)}
        </span>

        <span className="hidden max-w-40 truncate sm:inline">{displayName}</span>

        <ChevronDown className="size-4 text-neutral-500" aria-hidden="true" />
      </button>

      {open && (
        <div
          id={menuId}
          role="menu"
          aria-label="Hesap"
          className="absolute right-0 z-40 mt-1 w-64 overflow-hidden rounded-lg border border-border bg-surface shadow-md"
        >
          <div className="border-b border-border px-3 py-2.5">
            <p className="truncate text-sm font-semibold text-neutral-900">{displayName}</p>
            <p className="truncate text-xs text-neutral-500">{email}</p>
          </div>

          <button
            type="button"
            role="menuitem"
            className="focus-ring-inset flex w-full items-center gap-2 px-3 py-2.5 text-left text-sm text-neutral-700 hover:bg-neutral-50 disabled:cursor-not-allowed disabled:opacity-55"
            disabled={signingOut}
            // The menu stays open on purpose: on success the whole shell is
            // replaced by the sign-in form, and on failure the reader is still
            // looking at the control that failed.
            onClick={onSignOut}
          >
            <LogOut className="size-4 text-neutral-500" aria-hidden="true" />
            {signingOut ? 'Çıkış yapılıyor…' : 'Çıkış yap'}
          </button>
        </div>
      )}
    </div>
  );
}
