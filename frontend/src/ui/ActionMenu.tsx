import { MoreHorizontal } from 'lucide-react';
import {
  createContext,
  useContext,
  useEffect,
  useId,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import { Link } from 'react-router-dom';

import { cn } from './cn';

interface ActionMenuProps {
  /** Accessible name for the icon trigger, e.g. "SITE-1 işlemleri". */
  readonly label: string;
  readonly children: ReactNode;
  readonly className?: string | undefined;
}

interface ActionMenuItemProps {
  readonly children: ReactNode;
  readonly onSelect?: (() => void) | undefined;
  readonly disabled?: boolean | undefined;
  readonly destructive?: boolean | undefined;
  /** In-app navigation target; prefer this over a raw href. */
  readonly to?: string | undefined;
  /**
   * Router state carried to the destination — how a list tells the record it
   * opens where the reader came from. See `app/backTarget.ts`.
   */
  readonly state?: unknown;
}

const ActionMenuCloseContext = createContext<(() => void) | null>(null);

/**
 * Compact overflow menu for table row actions.
 *
 * Follows the same open/close contract as {@link UserMenu}: click outside and
 * Escape close it; the trigger carries an accessible name.
 */
export function ActionMenu({ label, children, className }: ActionMenuProps) {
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
    <div className={cn('relative inline-flex', className)} ref={containerRef}>
      <button
        type="button"
        ref={triggerRef}
        className={cn(
          'focus-ring inline-flex size-8 items-center justify-center rounded-md border border-transparent',
          'text-neutral-600 hover:border-border hover:bg-neutral-100',
          open && 'border-border bg-neutral-100',
        )}
        aria-label={label}
        aria-expanded={open}
        aria-haspopup="menu"
        aria-controls={open ? menuId : undefined}
        onClick={() => setOpen((previous) => !previous)}
      >
        <MoreHorizontal className="size-4" aria-hidden="true" />
      </button>

      {open && (
        <div
          id={menuId}
          role="menu"
          aria-label={label}
          className="absolute right-0 z-40 mt-1 min-w-40 overflow-hidden rounded-lg border border-border bg-surface py-1 shadow-md"
        >
          <ActionMenuCloseContext.Provider value={() => setOpen(false)}>
            {children}
          </ActionMenuCloseContext.Provider>
        </div>
      )}
    </div>
  );
}

export function ActionMenuItem({
  children,
  onSelect,
  disabled = false,
  destructive = false,
  to,
  state,
}: ActionMenuItemProps) {
  const close = useContext(ActionMenuCloseContext);

  const className = cn(
    'focus-ring-inset flex w-full items-center px-3 py-2 text-left text-sm no-underline',
    destructive ? 'text-danger-700 hover:bg-danger-50' : 'text-neutral-700 hover:bg-neutral-50',
    disabled && 'pointer-events-none cursor-not-allowed opacity-55',
  );

  if (to !== undefined) {
    return (
      <Link
        role="menuitem"
        to={to}
        state={state}
        className={className}
        onClick={() => {
          close?.();
        }}
      >
        {children}
      </Link>
    );
  }

  return (
    <button
      type="button"
      role="menuitem"
      className={className}
      disabled={disabled}
      onClick={() => {
        close?.();
        onSelect?.();
      }}
    >
      {children}
    </button>
  );
}
