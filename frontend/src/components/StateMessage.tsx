import type { ReactNode } from 'react';

import { toMessage } from '../api/errorMessage';

/** Shown while a query is in flight for the first time. */
export function LoadingState({ label }: { readonly label: string }) {
  return (
    <p className="state state--loading" role="status">
      {label}
    </p>
  );
}

/** Shown when a query succeeded but matched nothing. */
export function EmptyState({ children }: { readonly children: ReactNode }) {
  return <p className="state state--empty">{children}</p>;
}

/** Shown when a request failed. */
export function ErrorState({ error }: { readonly error: unknown }) {
  return (
    <p className="state state--error" role="alert">
      {toMessage(error)}
    </p>
  );
}
