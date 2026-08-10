import type { ButtonHTMLAttributes, ReactNode, Ref } from 'react';
import { Link } from 'react-router-dom';

import { cn } from './cn';

export type ButtonVariant =
  | 'primary'
  | 'secondary'
  | 'outline'
  | 'ghost'
  | 'destructive'
  | 'destructive-outline';
export type ButtonSize = 'sm' | 'md';

interface ButtonProps extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'className'> {
  readonly variant?: ButtonVariant | undefined;
  readonly size?: ButtonSize | undefined;
  /** Renders the button at full width — used inside forms and the mobile drawer. */
  readonly block?: boolean | undefined;
  /** Layout-only classes from the parent (margins, grid placement). */
  readonly className?: string | undefined;
  readonly children: ReactNode;
  readonly ref?: Ref<HTMLButtonElement> | undefined;
}

const BASE =
  'focus-ring inline-flex items-center justify-center gap-2 rounded-md border font-medium ' +
  'whitespace-nowrap transition-colors disabled:cursor-not-allowed disabled:opacity-55';

const VARIANTS: Record<ButtonVariant, string> = {
  // Exactly one visually dominant action per view. The accent is reserved for it.
  primary:
    'border-accent-600 bg-accent-600 text-neutral-0 shadow-xs hover:bg-accent-700 ' +
    'hover:border-accent-700 active:bg-accent-800',
  secondary:
    'border-neutral-200 bg-neutral-100 text-neutral-800 hover:bg-neutral-200 ' +
    'active:bg-neutral-300',
  outline:
    'border-border-strong bg-surface text-neutral-800 shadow-xs hover:bg-neutral-50 ' +
    'active:bg-neutral-100',
  ghost: 'border-transparent bg-transparent text-neutral-700 hover:bg-neutral-100',
  destructive:
    'border-danger-600 bg-danger-600 text-neutral-0 shadow-xs hover:bg-danger-700 ' +
    'hover:border-danger-700',
  // A risky action that is not the point of the page.
  //
  // Reversing a posted document is a correction, not the work: on a screen whose
  // job is "pay for this delivery", a filled red block outshouts the accented
  // primary and reads as the thing to do next. This keeps the whole danger
  // signal — red border, red label, red on hover — at the weight of a secondary
  // control, so it stays plainly findable without competing for the eye.
  'destructive-outline':
    'border-danger-200 bg-surface text-danger-700 shadow-xs hover:border-danger-500 ' +
    'hover:bg-danger-50 active:bg-danger-100',
};

const SIZES: Record<ButtonSize, string> = {
  sm: 'h-8 px-2.5 text-xs',
  md: 'h-9 px-3.5 text-sm',
};

/**
 * The single button in the design system.
 *
 * `type` defaults to `button`: a button inside a form that submits by accident is a
 * recurring source of unintended writes, and opting in is the safer default.
 */
export default function Button({
  variant = 'secondary',
  size = 'md',
  block = false,
  className,
  type = 'button',
  children,
  ref,
  ...rest
}: ButtonProps) {
  return (
    <button
      type={type}
      ref={ref}
      className={cn(BASE, VARIANTS[variant], SIZES[size], block && 'w-full', className)}
      {...rest}
    >
      {children}
    </button>
  );
}

interface ButtonLinkProps {
  readonly to: string;
  readonly variant?: ButtonVariant | undefined;
  readonly size?: ButtonSize | undefined;
  readonly block?: boolean | undefined;
  readonly className?: string | undefined;
  /**
   * Router state carried to the destination — how a page tells the one it opens
   * where the reader came from, so its back action can return there. See
   * `app/backTarget.ts`.
   */
  readonly state?: unknown;
  readonly children: ReactNode;
}

/**
 * A navigation link wearing a button's clothes.
 *
 * "Yeni proje" goes somewhere; it does not perform an action. Keeping it an
 * anchor means it can be opened in a new tab and is announced as a link, which
 * a `button` with an `onClick` navigation would break.
 */
export function ButtonLink({
  to,
  variant = 'secondary',
  size = 'md',
  block = false,
  className,
  state,
  children,
}: ButtonLinkProps) {
  return (
    <Link
      to={to}
      state={state}
      className={cn(
        BASE,
        VARIANTS[variant],
        SIZES[size],
        'no-underline',
        block && 'w-full',
        className,
      )}
    >
      {children}
    </Link>
  );
}
