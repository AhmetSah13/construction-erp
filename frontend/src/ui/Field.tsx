import { ChevronDown } from 'lucide-react';
import type {
  InputHTMLAttributes,
  ReactNode,
  Ref,
  SelectHTMLAttributes,
  TextareaHTMLAttributes,
} from 'react';
import { useId } from 'react';

import { cn } from './cn';

/* ---------------------------------------------------------------------------
   Form controls.

   Every control is labelled, and every control that can be invalid says so with
   `aria-invalid` *and* a message — never with a red border alone.
   --------------------------------------------------------------------------- */

const CONTROL =
  'focus-ring block w-full rounded-md border border-border-strong bg-surface px-2.5 text-sm ' +
  'text-neutral-900 shadow-xs transition-colors placeholder:text-neutral-400 ' +
  'hover:border-neutral-400 focus-visible:border-accent-500 ' +
  'disabled:cursor-not-allowed disabled:bg-neutral-50 disabled:text-neutral-500 ' +
  'aria-[invalid=true]:border-danger-500 aria-[invalid=true]:hover:border-danger-500';

interface FieldShellProps {
  readonly id: string;
  readonly label: string;
  readonly hint?: string | undefined;
  readonly error?: string | null | undefined;
  readonly className?: string | undefined;
  readonly children: ReactNode;
}

/** Label, control, hint and error message in the order a screen reader needs them. */
function FieldShell({ id, label, hint, error, className, children }: FieldShellProps) {
  return (
    <div className={cn('flex min-w-0 flex-col gap-1.5', className)}>
      <label className="text-xs font-medium text-neutral-700" htmlFor={id}>
        {label}
      </label>

      {children}

      {hint !== undefined && error == null && (
        <p className="text-xs text-neutral-500" id={`${id}-hint`}>
          {hint}
        </p>
      )}

      {error != null && (
        <p className="text-xs font-medium text-danger-700" id={`${id}-error`} role="alert">
          {error}
        </p>
      )}
    </div>
  );
}

/** Wires `aria-describedby` to whichever of the hint / error is actually rendered. */
function describedBy(id: string, hint: string | undefined, error: string | null | undefined) {
  if (error != null) {
    return `${id}-error`;
  }

  return hint === undefined ? undefined : `${id}-hint`;
}

interface InputProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'className' | 'id'> {
  readonly label: string;
  readonly hint?: string | undefined;
  readonly error?: string | null | undefined;
  readonly className?: string | undefined;
  readonly ref?: Ref<HTMLInputElement> | undefined;
}

export function Input({ label, hint, error, className, ref, ...rest }: InputProps) {
  const id = useId();

  return (
    <FieldShell id={id} label={label} hint={hint} error={error} className={className}>
      <input
        id={id}
        ref={ref}
        className={cn(CONTROL, 'h-9')}
        aria-invalid={error != null}
        aria-describedby={describedBy(id, hint, error)}
        {...rest}
      />
    </FieldShell>
  );
}

interface SelectProps extends Omit<SelectHTMLAttributes<HTMLSelectElement>, 'className' | 'id'> {
  readonly label: string;
  readonly hint?: string | undefined;
  readonly error?: string | null | undefined;
  readonly className?: string | undefined;
  readonly children: ReactNode;
  readonly ref?: Ref<HTMLSelectElement> | undefined;
}

export function Select({ label, hint, error, className, children, ref, ...rest }: SelectProps) {
  const id = useId();

  return (
    <FieldShell id={id} label={label} hint={hint} error={error} className={className}>
      {/* The native chevron is replaced so the control does not read as an
          unstyled browser default beside the other fields. The icon is inert:
          clicks pass through to the select underneath. */}
      <div className="relative">
        <select
          id={id}
          ref={ref}
          className={cn(CONTROL, 'h-9 cursor-pointer appearance-none pr-8')}
          aria-invalid={error != null}
          aria-describedby={describedBy(id, hint, error)}
          {...rest}
        >
          {children}
        </select>

        <ChevronDown
          className="pointer-events-none absolute top-1/2 right-2.5 size-4 -translate-y-1/2 text-neutral-500"
          aria-hidden="true"
        />
      </div>
    </FieldShell>
  );
}

interface TextareaProps extends Omit<
  TextareaHTMLAttributes<HTMLTextAreaElement>,
  'className' | 'id'
> {
  readonly label: string;
  readonly hint?: string | undefined;
  readonly error?: string | null | undefined;
  readonly className?: string | undefined;
  readonly ref?: Ref<HTMLTextAreaElement> | undefined;
}

export function Textarea({ label, hint, error, className, ref, ...rest }: TextareaProps) {
  const id = useId();

  return (
    <FieldShell id={id} label={label} hint={hint} error={error} className={className}>
      <textarea
        id={id}
        ref={ref}
        className={cn(CONTROL, 'min-h-20 py-2 leading-5')}
        aria-invalid={error != null}
        aria-describedby={describedBy(id, hint, error)}
        {...rest}
      />
    </FieldShell>
  );
}

interface CheckboxProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'className' | 'type'> {
  readonly label: ReactNode;
  readonly className?: string | undefined;
  readonly ref?: Ref<HTMLInputElement> | undefined;
}

/**
 * The native checkbox, restyled through `accent-color` rather than replaced. A real
 * checkbox keeps the platform's keyboard behaviour and assistive-technology support,
 * which a `div` with a tick icon does not.
 */
export function Checkbox({ label, className, ref, ...rest }: CheckboxProps) {
  return (
    <label
      className={cn(
        'inline-flex cursor-pointer items-center gap-2 text-sm text-neutral-800',
        className,
      )}
    >
      <input
        type="checkbox"
        ref={ref}
        className="focus-ring size-4 shrink-0 cursor-pointer rounded-sm border-border-strong accent-accent-600"
        {...rest}
      />
      <span>{label}</span>
    </label>
  );
}
