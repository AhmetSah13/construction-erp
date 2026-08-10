import { describe, expect, it } from 'vitest';

import appSource from '../App.tsx?raw';

import { NAVIGATION } from './navigation';
import { canonicalBackFor, ROUTE_FAMILIES, ROUTE_TABLE, type RouteKind } from './routeMeta';

/**
 * The navigation contract, enforced rather than reviewed (UX-01).
 *
 * The failure this exists to prevent is a specific one: a new create, detail or
 * edit page ships, and nobody notices it has no way back until a user is stuck
 * on it. Declaring the route in `App.tsx` and forgetting `routeMeta.ts` fails
 * here, and `PageHeader` turns a declared parent into a visible link, so the
 * two together mean a deep page cannot quietly arrive without one.
 */

/** Every page component's source, keyed by its path relative to `src`. */
const PAGE_SOURCES = import.meta.glob('../**/*Page.tsx', {
  query: '?raw',
  import: 'default',
  eager: true,
}) as Readonly<Record<string, string>>;

/** Every `path="…"` in the route table `App.tsx` declares, with a leading slash. */
function declaredRoutePaths(): readonly string[] {
  const paths = [...appSource.matchAll(/<Route[^>]*?\spath="([^"]+)"/gsu)].map((match) => match[1]!);

  return paths.filter((path) => path !== '*').map((path) => (path === '/' ? path : `/${path}`));
}

/** The index route (`<Route index …>`) is the dashboard, whose path is `/`. */
function declaresIndexRoute(): boolean {
  return /<Route\s+index\b/u.test(appSource);
}

const DEEP_KINDS: readonly RouteKind[] = ['create', 'detail', 'edit', 'action'];

describe('route metadata', () => {
  it('covers exactly the routes the application declares', () => {
    const declared = [...declaredRoutePaths()];

    if (declaresIndexRoute()) {
      declared.push('/');
    }

    const known = ROUTE_TABLE.map((entry) => entry.path);

    expect([...declared].sort()).toEqual([...known].sort());
  });

  it('gives every page deeper than a list a way back', () => {
    const uncovered = ROUTE_TABLE.filter(
      (entry) => DEEP_KINDS.includes(entry.kind) && entry.back === null,
    );

    expect(uncovered.map((entry) => entry.path)).toEqual([]);
  });

  it('sends every back target to an address inside the application', () => {
    for (const entry of ROUTE_TABLE) {
      if (entry.back === null) {
        continue;
      }

      const target = entry.back({ id: '11111111-1111-1111-1111-111111111111' });

      expect(target.to.startsWith('/'), `${entry.path} → ${target.to}`).toBe(true);
      expect(target.to.startsWith('//'), `${entry.path} → ${target.to}`).toBe(false);
      // The label is the whole phrase the reader reads, not a bare noun.
      expect(target.label, entry.path).toMatch(/dön$/u);
    }
  });

  it('returns a create page to its list and an edit page to its record', () => {
    expect(canonicalBackFor('/inventory/warehouses/new')).toEqual({
      to: '/inventory/warehouses',
      label: 'Depolara dön',
    });

    expect(canonicalBackFor('/parties/new')).toEqual({ to: '/parties', label: 'Carilere dön' });

    expect(canonicalBackFor('/inventory/opening-stock/new')).toEqual({
      to: '/inventory/opening-stock',
      label: 'Açılış Stoklarına dön',
    });

    expect(canonicalBackFor('/projects/abc/edit')).toEqual({
      to: '/projects/abc',
      label: 'Proje detayına dön',
    });
  });

  it('leaves the routes the menu reaches directly without a back link', () => {
    expect(canonicalBackFor('/')).toBeNull();
    expect(canonicalBackFor('/parties')).toBeNull();
    expect(canonicalBackFor('/purchasing')).toBeNull();
    expect(canonicalBackFor('/inventory')).toBeNull();
    expect(canonicalBackFor('/inventory/import')).toBeNull();
  });

  it('keeps every route family reachable from the main menu', () => {
    const destinations = new Set(
      NAVIGATION.flatMap((group) => [...group.items, ...(group.setup?.items ?? [])]).map(
        (item) => item.to,
      ),
    );

    for (const family of ROUTE_FAMILIES) {
      expect(destinations.has(family.base), family.base).toBe(true);
    }
  });
});

describe('page contract', () => {
  it('gives every page a PageHeader, which is what carries the back link', () => {
    const withoutHeader = Object.entries(PAGE_SOURCES)
      // The sign-in form is rendered outside the application shell: there is no
      // menu, no header, and nowhere to go back to.
      .filter(([path]) => !path.endsWith('auth/LoginPage.tsx'))
      .filter(([, source]) => !source.includes("from '../ui/PageHeader'"))
      .map(([path]) => path);

    expect(withoutHeader).toEqual([]);
  });

  it('ends a page that cannot load in PageError, not in a bare Alert', () => {
    // `return (<Alert …>)` is the shape that loses the back link: it replaces
    // the whole page, header included, with a message and no way out.
    const deadEnds = Object.entries(PAGE_SOURCES)
      .filter(([, source]) => /return \(\s*<Alert/u.test(source))
      .map(([path]) => path);

    expect(deadEnds).toEqual([]);
  });

  it('leaves the back link to the header and the error state, so no page has two', () => {
    // `PageHeader` and `PageError` are the only callers of `BackLink`; a page
    // rendering its own would sit alongside one of them and show a second.
    const handRolled = Object.entries(PAGE_SOURCES)
      .filter(([, source]) => source.includes("from '../ui/BackLink'"))
      .map(([path]) => path);

    expect(handRolled).toEqual([]);
  });
});
