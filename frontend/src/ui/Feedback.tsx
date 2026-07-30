import { AlertTriangle, CheckCircle2, Info, XCircle } from 'lucide-react';
import type { ComponentType, ReactNode } from 'react';

import { cn } from './cn';

/* ---------------------------------------------------------------------------
   Feedback: alerts, empty states and loading skeletons.
   --------------------------------------------------------------------------- */

export type AlertTone = 'info' | 'success' | 'warning' | 'danger';

const ALERT_TONES: Record<AlertTone, { readonly box: string; readonly icon: string }> = {
  info: { box: 'border-info-200 bg-info-50 text-info-700', icon: 'text-info-600' },
  success: { box: 'border-success-200 bg-success-50 text-success-700', icon: 'text-success-600' },
  warning: { box: 'border-warning-200 bg-warning-50 text-warning-700', icon: 'text-warning-600' },
  danger: { box: 'border-danger-200 bg-danger-50 text-danger-700', icon: 'text-danger-600' },
};

const ALERT_ICONS: Record<AlertTone, ComponentType<{ className?: string }>> = {
  info: Info,
  success: CheckCircle2,
  warning: AlertTriangle,
  danger: XCircle,
};

interface AlertProps {
  readonly tone?: AlertTone | undefined;
  readonly title?: string | undefined;
  readonly className?: string | undefined;
  readonly children: ReactNode;
}

/**
 * An inline message about the page or an action on it.
 *
 * Errors and warnings are announced: a failure the reader never hears about is
 * a failure they will repeat. The icon is decorative — the tone is carried by
 * the words, so the message still reads correctly without colour or icon.
 */
export function Alert({ tone = 'info', title, className, children }: AlertProps) {
  const Icon = ALERT_ICONS[tone];
  const isUrgent = tone === 'danger' || tone === 'warning';

  return (
    <div
      className={cn(
        'flex gap-2.5 rounded-md border px-3 py-2.5 text-sm',
        ALERT_TONES[tone].box,
        className,
      )}
      role={isUrgent ? 'alert' : 'status'}
    >
      <Icon className={cn('mt-0.5 size-4 shrink-0', ALERT_TONES[tone].icon)} aria-hidden="true" />

      <div className="min-w-0">
        {title !== undefined && <p className="font-semibold">{title}</p>}
        <div className={cn(title !== undefined && 'mt-0.5')}>{children}</div>
      </div>
    </div>
  );
}

interface EmptyStateProps {
  readonly icon?: ComponentType<{ className?: string }> | undefined;
  readonly title: string;
  readonly description?: string | undefined;
  /** The action that resolves the emptiness — usually "create the first one". */
  readonly action?: ReactNode | undefined;
  readonly className?: string | undefined;
}

/** Shown when a query succeeded and matched nothing. It says what to do next. */
export function EmptyState({ icon: Icon, title, description, action, className }: EmptyStateProps) {
  return (
    <div
      className={cn(
        'flex flex-col items-center rounded-lg border border-dashed border-border-strong',
        'bg-surface px-6 py-10 text-center',
        className,
      )}
    >
      {Icon !== undefined && <Icon className="mb-3 size-6 text-neutral-400" aria-hidden="true" />}

      <p className="text-base font-semibold text-neutral-900">{title}</p>

      {description !== undefined && (
        <p className="mt-1 max-w-md text-sm text-neutral-600">{description}</p>
      )}

      {action !== undefined && <div className="mt-4">{action}</div>}
    </div>
  );
}

interface SkeletonProps {
  readonly className?: string | undefined;
}

/**
 * A grey placeholder in the shape of the content that is loading.
 *
 * `aria-hidden`: the shapes mean nothing read aloud. The surrounding view is
 * responsible for announcing that something is loading — see {@link LoadingBlock}.
 */
export function Skeleton({ className }: SkeletonProps) {
  return (
    <div className={cn('animate-pulse rounded-sm bg-neutral-200', className)} aria-hidden="true" />
  );
}

interface LoadingBlockProps {
  /** Announced to assistive technology, e.g. "Projeler yükleniyor…". */
  readonly label: string;
  readonly rows?: number | undefined;
  readonly className?: string | undefined;
}

/** A skeleton list plus the status message that makes it perceivable non-visually. */
export function LoadingBlock({ label, rows = 3, className }: LoadingBlockProps) {
  return (
    <div className={cn('flex flex-col gap-2.5', className)}>
      <span className="sr-only" role="status">
        {label}
      </span>

      {Array.from({ length: rows }, (_, index) => (
        <Skeleton key={index} className="h-9 w-full" />
      ))}
    </div>
  );
}
