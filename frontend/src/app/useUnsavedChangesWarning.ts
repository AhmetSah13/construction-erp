import { useEffect } from 'react';

/**
 * Warns before work in progress is thrown away by leaving the page.
 *
 * Covers the exits the browser owns: closing the tab, reloading, pressing Back
 * out of the application, following a link to somewhere else entirely. The
 * browser shows its own wording for these — the text cannot be set, by design,
 * so a page cannot invent an urgent-sounding reason to keep someone there.
 *
 * It does **not** cover moving between pages inside the application, because
 * that never unloads the document. Catching those needs `useBlocker`, which in
 * React Router 7 reads `useDataRouterContext` and therefore only exists inside
 * a data router (`createBrowserRouter`). This application mounts a plain
 * `<BrowserRouter>` in `main.tsx`, so the hook throws if called. Closing that
 * gap means moving the whole route tree onto a data router — a change to how
 * every route is declared, not a change to this hook.
 *
 * Passing `false` attaches nothing at all, so an untouched form never warns.
 */
export function useUnsavedChangesWarning(hasUnsavedChanges: boolean): void {
  useEffect(() => {
    if (!hasUnsavedChanges) {
      return;
    }

    function warn(event: BeforeUnloadEvent): void {
      // `preventDefault` is the modern way to ask for the confirmation dialog.
      event.preventDefault();
    }

    window.addEventListener('beforeunload', warn);

    return () => window.removeEventListener('beforeunload', warn);
  }, [hasUnsavedChanges]);
}
