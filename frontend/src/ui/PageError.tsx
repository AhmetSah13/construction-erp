import type { ReactNode } from 'react';

import { Alert, type AlertTone } from './Feedback';

interface PageErrorProps {
  /** The heading the reader sees, e.g. "Proje yüklenemedi". */
  readonly title: string;
  /** The message itself: the server's words, or the reason the page is closed. */
  readonly children: ReactNode;
  readonly tone?: AlertTone | undefined;
}

/**
 * A page that cannot show what it was opened for.
 *
 * The way out is not here: `AppLayout` / `ShellBackNav` already owns it for every
 * authenticated route, including pages that return early before a `PageHeader`.
 * Duplicating the link beside the alert would give the reader two escapes that
 * look like a mistake (UX-01). Transient loading states need nothing either —
 * they resolve into either the real page or this alert.
 *
 * Use it *instead of* a header, in an early return.
 */
export default function PageError({ title, children, tone = 'danger' }: PageErrorProps) {
  return (
    <section>
      <Alert tone={tone} title={title}>
        {children}
      </Alert>
    </section>
  );
}
