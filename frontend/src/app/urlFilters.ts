import { useCallback, useMemo } from 'react';
import { useSearchParams } from 'react-router-dom';

/**
 * List filters kept in the address bar instead of in component state.
 *
 * A list the reader has searched, filtered and paged through is a place they
 * were, not a transient widget setting. Putting that in the URL is what makes
 * the ordinary things work: Back returns to the list as they left it, the page
 * survives a refresh, and the address can be sent to a colleague. It also means
 * no hidden global store has to remember it for them.
 *
 * Everything is a string, because that is what a query string holds. Callers
 * parse what they need — `=== '1'` for a flag, `Number(...)` for a page — which
 * keeps this hook free of any one list's vocabulary.
 *
 * Filter changes `replace` the history entry rather than pushing one, so typing
 * six letters into a search box leaves one entry to go back through rather than
 * six. Paging pushes, because moving between pages is real navigation.
 */
export type UrlFilters<K extends string> = Readonly<Record<K, string>>;

export interface UseUrlFiltersResult<K extends string> {
  readonly filters: UrlFilters<K>;
  /** Updates the given keys, replacing the current history entry. */
  readonly setFilters: (next: Partial<Record<K, string>>) => void;
  /** Updates the given keys, pushing a new history entry. */
  readonly pushFilters: (next: Partial<Record<K, string>>) => void;
}

export function useUrlFilters<const K extends string>(keys: readonly K[]): UseUrlFiltersResult<K> {
  const [searchParams, setSearchParams] = useSearchParams();

  // `keys` is a literal array written inline at the call site, so it is a new
  // array on every render; the joined form is what actually identifies it.
  const keyList = keys.join(',');

  const filters = useMemo(() => {
    const entries = keyList.split(',').map((key) => [key, searchParams.get(key) ?? ''] as const);

    return Object.fromEntries(entries) as UrlFilters<K>;
  }, [keyList, searchParams]);

  const apply = useCallback(
    (next: Partial<Record<K, string>>, replace: boolean) => {
      setSearchParams(
        (current) => {
          const updated = new URLSearchParams(current);

          for (const [key, value] of Object.entries(next)) {
            // An empty filter leaves no trace in the address, so a list with
            // nothing applied is plain `/projects`.
            if (value === undefined || value === '') {
              updated.delete(key);
            } else {
              updated.set(key, String(value));
            }
          }

          return updated;
        },
        { replace },
      );
    },
    [setSearchParams],
  );

  return {
    filters,
    setFilters: useCallback((next: Partial<Record<K, string>>) => apply(next, true), [apply]),
    pushFilters: useCallback((next: Partial<Record<K, string>>) => apply(next, false), [apply]),
  };
}
