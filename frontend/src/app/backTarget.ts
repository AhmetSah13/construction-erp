import { useLocation, type Location } from 'react-router-dom';

import { canonicalBackFor } from './routeMeta';

/**
 * Where a page's back action goes, and what it says.
 *
 * The label is the whole phrase ("Mal Girişlerine dön"), so the wording always
 * matches the place the link actually lands.
 */
export interface BackTarget {
  readonly to: string;
  readonly label: string;
}

/** Origins pages hand to the links they open, so the next page can come back here. */
export const BACK_TO_DASHBOARD: BackTarget = { to: '/', label: "Genel Bakış'a dön" };

export function backToProject(projectId: string): BackTarget {
  return { to: `/projects/${projectId}`, label: 'Proje detayına dön' };
}

export function backToParty(partyId: string): BackTarget {
  return { to: `/parties/${partyId}`, label: 'Cari detayına dön' };
}

/**
 * Attaches the current page to a link, so the page it opens can offer a way
 * back to here rather than to its own parent.
 *
 * Spread onto a `Link`/`ButtonLink`: `<ButtonLink to="…" {...fromHere(target)} />`.
 */
export function fromHere(origin: BackTarget): { readonly state: { readonly from: BackTarget } } {
  return { state: { from: origin } };
}

/** Whether router state carries an origin this application actually wrote. */
function readOrigin(location: Location): BackTarget | null {
  const state: unknown = location.state;

  if (typeof state !== 'object' || state === null || !('from' in state)) {
    return null;
  }

  const from: unknown = (state as { from: unknown }).from;

  if (typeof from !== 'object' || from === null) {
    return null;
  }

  const { to, label } = from as { to?: unknown; label?: unknown };

  // A single leading slash: an in-app path, never "//evil.example" or a full
  // URL that would take the reader out of the ERP.
  if (typeof to !== 'string' || typeof label !== 'string') {
    return null;
  }

  if (!to.startsWith('/') || to.startsWith('//')) {
    return null;
  }

  return { to, label };
}

/**
 * The back target for the page the reader is on: where this application sent
 * them from if it recorded that, and the route's canonical parent otherwise.
 * `null` on a route the menu reaches directly, which has nowhere to go back to.
 *
 * The canonical fallback is what makes a deep link safe. Someone arriving from a
 * pasted address, a bookmark or a refresh has no origin to return to, and
 * `history.back()` could put them outside the ERP entirely — so they get the
 * list the record belongs to instead.
 *
 * Pages rarely call this: `AppLayout` / `ShellBackNav` does, and renders the
 * link in the sticky chrome, so a page cannot be written that forgets it —
 * including error states that never mount `PageHeader`. Forms call it for
 * their "İptal" button, so Cancel and the back link can never disagree.
 */
export function usePageBack(): BackTarget | null {
  const location = useLocation();

  return readOrigin(location) ?? canonicalBackFor(location.pathname);
}

/**
 * Where a form's "İptal" button goes: the same place as the back link above the
 * title. The fallback is only reached by a route with no declared parent, which
 * a form should never be.
 */
export function useCancelHref(fallback: string): string {
  return usePageBack()?.to ?? fallback;
}
