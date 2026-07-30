import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, type RenderResult } from '@testing-library/react';
import type { ReactNode } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';

/**
 * Renders a page inside the providers it needs at runtime: a router and a fresh React Query
 * client. A new client per test keeps one test's cached response from answering the next
 * test's query.
 */
export function renderWithProviders(
  ui: ReactNode,
  options: { readonly route?: string; readonly path?: string } = {},
): RenderResult {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false, gcTime: 0 },
      mutations: { retry: false },
    },
  });

  const route = options.route ?? '/';
  const path = options.path ?? route;

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[route]}>
        <Routes>
          <Route path={path} element={ui} />
          {/* Stands in for wherever the page navigates after a successful save. */}
          <Route path="*" element={<div data-testid="navigated" />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}
