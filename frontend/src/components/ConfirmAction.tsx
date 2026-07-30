import { useState } from 'react';

interface ConfirmActionProps {
  readonly actionLabel: string;
  readonly confirmQuestion: string;
  readonly confirmLabel: string;
  readonly pendingLabel?: string;
  readonly pending: boolean;
  readonly onConfirm: () => void;
}

/**
 * Inline confirmation for irreversible finance actions (post / reverse), matching
 * {@link ArchiveAction}'s two-step pattern so tests can assert without `window.confirm`.
 */
export default function ConfirmAction({
  actionLabel,
  confirmQuestion,
  confirmLabel,
  pendingLabel,
  pending,
  onConfirm,
}: ConfirmActionProps) {
  const [confirming, setConfirming] = useState(false);

  if (!confirming) {
    return (
      <button type="button" onClick={() => setConfirming(true)} disabled={pending}>
        {actionLabel}
      </button>
    );
  }

  return (
    <span className="archive-action" role="group" aria-label={confirmQuestion}>
      <span className="archive-action__question">{confirmQuestion}</span>

      <button
        type="button"
        className="archive-action__confirm"
        onClick={() => {
          setConfirming(false);
          onConfirm();
        }}
        disabled={pending}
      >
        {pending ? (pendingLabel ?? `${confirmLabel}…`) : confirmLabel}
      </button>

      <button type="button" onClick={() => setConfirming(false)} disabled={pending}>
        Cancel
      </button>
    </span>
  );
}
