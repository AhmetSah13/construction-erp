import type { ReactNode } from 'react';

import { cn } from './cn';
import {
  FINANCIAL_STATUS_LABELS_TR,
  FINANCIAL_STATUS_TONES,
  PROJECT_STATUS_LABELS_TR,
  PROJECT_STATUS_TONES,
  type FinancialStatusKey,
  type ProjectStatusKey,
  type StatusTone,
} from './statusLabels';

const TONES: Record<StatusTone, string> = {
  neutral: 'border-neutral-200 bg-neutral-100 text-neutral-700',
  info: 'border-info-200 bg-info-50 text-info-700',
  success: 'border-success-200 bg-success-50 text-success-700',
  warning: 'border-warning-200 bg-warning-50 text-warning-700',
  danger: 'border-danger-200 bg-danger-50 text-danger-700',
};

interface BadgeProps {
  readonly tone?: StatusTone | undefined;
  readonly className?: string | undefined;
  readonly children: ReactNode;
}

/** A small, quiet label. Counts, kinds, roles — anything that is not a lifecycle state. */
export function Badge({ tone = 'neutral', className, children }: BadgeProps) {
  return (
    <span
      className={cn(
        'inline-flex items-center rounded-sm border px-1.5 py-0.5 text-2xs font-medium whitespace-nowrap',
        TONES[tone],
        className,
      )}
    >
      {children}
    </span>
  );
}

interface StatusBadgeProps {
  readonly status: ProjectStatusKey | FinancialStatusKey;
  readonly className?: string | undefined;
}

/**
 * The Turkish label for a record's lifecycle state.
 *
 * The state is always spelled out in words; the tone only reinforces it. Colour
 * alone never carries meaning here, so the badge stays readable in greyscale and
 * for a reader who cannot distinguish the hues.
 *
 * `Draft` is shared between the two lifecycles and translates the same either
 * way ("Taslak"), so the overlap is harmless.
 */
export function StatusBadge({ status, className }: StatusBadgeProps) {
  const isProjectStatus = status in PROJECT_STATUS_LABELS_TR;

  const label = isProjectStatus
    ? PROJECT_STATUS_LABELS_TR[status as ProjectStatusKey]
    : FINANCIAL_STATUS_LABELS_TR[status as FinancialStatusKey];

  const tone = isProjectStatus
    ? PROJECT_STATUS_TONES[status as ProjectStatusKey]
    : FINANCIAL_STATUS_TONES[status as FinancialStatusKey];

  return (
    <Badge tone={tone} className={className}>
      {label}
    </Badge>
  );
}
