import { useNavigate } from 'react-router-dom';

import Button from './Button';
import { cn } from './cn';

interface FormActionsProps {
  /**
   * Where "İptal" lands. Pass the same value the page's back link uses
   * (`useCancelHref`), so the two cannot send the reader to different places.
   */
  readonly cancelHref: string;
  /** A save is in flight: both buttons lock and the primary one says so. */
  readonly busy: boolean;
  /** Additionally disables saving — a form that cannot be submitted yet. */
  readonly submitDisabled?: boolean | undefined;
  readonly submitLabel?: string | undefined;
  readonly pendingLabel?: string | undefined;
  /**
   * Pins the bar to the bottom of the viewport while the form is taller than
   * it. For long forms only — see the note below.
   */
  readonly sticky?: boolean | undefined;
  readonly className?: string | undefined;
}

/**
 * The one place a form is finished or abandoned: Kaydet, and İptal beside it.
 *
 * One primary action and one secondary, in that order, on every form — so the
 * reader never has to work out which of two accented buttons is the real one.
 *
 * `sticky` is for the long ones (a goods receipt with a dozen lines, a new
 * cari): the bar follows the reader down instead of sitting a screen and a half
 * below the fold. It sticks within the panel it closes rather than floating over
 * the page, so it can never cover a field — once the form ends, so does the bar.
 * Short forms do not get it: a footer that is already on screen has nothing to
 * gain from following the reader around.
 */
export default function FormActions({
  cancelHref,
  busy,
  submitDisabled = false,
  submitLabel = 'Kaydet',
  pendingLabel = 'Kaydediliyor…',
  sticky = false,
  className,
}: FormActionsProps) {
  const navigate = useNavigate();

  return (
    <footer
      className={cn(
        'flex flex-wrap items-center justify-end gap-2 border-t border-border bg-neutral-25 px-4 py-3',
        sticky && 'sticky bottom-0 z-10 rounded-b-lg',
        className,
      )}
    >
      <Button type="button" variant="outline" onClick={() => navigate(cancelHref)} disabled={busy}>
        İptal
      </Button>
      <Button type="submit" variant="primary" disabled={busy || submitDisabled}>
        {busy ? pendingLabel : submitLabel}
      </Button>
    </footer>
  );
}
