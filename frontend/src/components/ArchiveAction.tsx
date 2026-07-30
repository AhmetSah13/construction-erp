import { useState } from 'react';

interface ArchiveActionProps {
  readonly label: string;
  readonly pending: boolean;
  readonly onConfirm: () => void;
}

/**
 * Archiving hides a record from default lists; restore reopens it from the detail page.
 *
 * The confirmation is rendered inline rather than through `window.confirm`, so it is styled
 * with the rest of the page, does not block the tab, and can be asserted on in tests.
 */
export default function ArchiveAction({ label, pending, onConfirm }: ArchiveActionProps) {
  const [confirming, setConfirming] = useState(false);

  if (!confirming) {
    return (
      <button type="button" onClick={() => setConfirming(true)} disabled={pending}>
        Archive
      </button>
    );
  }

  return (
    <span className="archive-action" role="group" aria-label={`Archive ${label}`}>
      <span className="archive-action__question">Archive {label}?</span>

      <button
        type="button"
        className="archive-action__confirm"
        onClick={() => {
          setConfirming(false);
          onConfirm();
        }}
        disabled={pending}
      >
        {pending ? 'Archiving…' : 'Yes, archive'}
      </button>

      <button type="button" onClick={() => setConfirming(false)} disabled={pending}>
        Cancel
      </button>
    </span>
  );
}
