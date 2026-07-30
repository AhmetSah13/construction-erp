import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import App from './App';
import { fetchCurrentUser, signIn, signOut, type AuthenticatedUser } from './auth/authApi';

vi.mock('./auth/authApi', () => ({
  fetchCurrentUser: vi.fn(),
  signIn: vi.fn(),
  signOut: vi.fn(),
}));

const emptyPage = { items: [], page: 1, pageSize: 1, totalCount: 0, totalPages: 0 };

// The dashboard reads record counts from four list endpoints. They are not what these
// tests are about, so each one is stubbed to an empty page.
vi.mock('./projects/projectsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./projects/projectsApi')>()),
  listProjects: vi.fn(() => Promise.resolve(emptyPage)),
}));

vi.mock('./parties/partiesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./parties/partiesApi')>()),
  listParties: vi.fn(() => Promise.resolve(emptyPage)),
}));

vi.mock('./finance/expensesApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./finance/expensesApi')>()),
  listExpenses: vi.fn(() => Promise.resolve(emptyPage)),
}));

vi.mock('./finance/supplierPaymentsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./finance/supplierPaymentsApi')>()),
  listSupplierPayments: vi.fn(() => Promise.resolve(emptyPage)),
}));

const fetchCurrentUserMock = vi.mocked(fetchCurrentUser);
const signInMock = vi.mocked(signIn);
const signOutMock = vi.mocked(signOut);

/**
 * `App` is the session gate that sits inside the router and the query client; both are
 * provided by `main.tsx` at runtime and have to be provided here too.
 */
function renderApp() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={['/']}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const administrator: AuthenticatedUser = {
  id: '9f1c2f4c-4b0e-4a2f-9d0e-5a6f7b8c9d01',
  email: 'admin@construction-erp.test',
  displayName: 'Bootstrap Administrator',
  roles: ['Administrator'],
};

/** Opens the header's user dropdown and returns the sign-out item inside it. */
async function openUserMenu(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole('button', { name: administrator.displayName }));

  return screen.getByRole('menuitem', { name: 'Çıkış yap' });
}

describe('App', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('reports that the session is being checked before anything is rendered', async () => {
    fetchCurrentUserMock.mockResolvedValue(null);

    renderApp();

    expect(screen.getByRole('status')).toHaveTextContent('Oturum kontrol ediliyor…');

    await screen.findByRole('button', { name: 'Oturum aç' });
  });

  it('shows the login form when there is no session', async () => {
    fetchCurrentUserMock.mockResolvedValue(null);

    renderApp();

    expect(await screen.findByRole('button', { name: 'Oturum aç' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1, name: 'Construction ERP' })).toBeInTheDocument();
    expect(screen.queryByRole('menuitem', { name: 'Çıkış yap' })).not.toBeInTheDocument();
  });

  it('shows the authenticated shell when the session cookie is still valid', async () => {
    fetchCurrentUserMock.mockResolvedValue(administrator);

    renderApp();

    expect(
      await screen.findByRole('button', { name: administrator.displayName }),
    ).toBeInTheDocument();
  });

  it('labels the main navigation in Turkish, grouped as the product describes it', async () => {
    fetchCurrentUserMock.mockResolvedValue(administrator);

    renderApp();

    const navigation = await screen.findByRole('navigation', { name: 'Ana menü' });

    for (const label of [
      'Genel Bakış',
      'Projeler',
      'Cariler',
      'Finansal Hesaplar',
      'Giderler',
      'Tedarikçi Ödemeleri',
    ]) {
      expect(within(navigation).getByRole('link', { name: label })).toBeInTheDocument();
    }

    expect(within(navigation).getByRole('heading', { name: 'Finans' })).toBeInTheDocument();

    // "Party" is the domain model's word, not the user's.
    expect(
      within(navigation).queryByRole('link', { name: /part(y|ies)/i }),
    ).not.toBeInTheDocument();
  });

  it('marks the route the reader is on as the current page', async () => {
    const user = userEvent.setup();

    fetchCurrentUserMock.mockResolvedValue(administrator);

    renderApp();

    const navigation = await screen.findByRole('navigation', { name: 'Ana menü' });

    expect(within(navigation).getByRole('link', { name: 'Genel Bakış' })).toHaveAttribute(
      'aria-current',
      'page',
    );

    await user.click(within(navigation).getByRole('link', { name: 'Projeler' }));

    expect(within(navigation).getByRole('link', { name: 'Projeler' })).toHaveAttribute(
      'aria-current',
      'page',
    );
    expect(within(navigation).getByRole('link', { name: 'Genel Bakış' })).not.toHaveAttribute(
      'aria-current',
    );
  });

  it('names the current page in the header', async () => {
    const user = userEvent.setup();

    fetchCurrentUserMock.mockResolvedValue(administrator);

    renderApp();

    const navigation = await screen.findByRole('navigation', { name: 'Ana menü' });

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Genel Bakış');

    await user.click(within(navigation).getByRole('link', { name: 'Tedarikçi Ödemeleri' }));

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Tedarikçi Ödemeleri');
  });

  it('falls back to the login form when the session lookup fails', async () => {
    fetchCurrentUserMock.mockRejectedValue(new TypeError('Failed to fetch'));

    renderApp();

    expect(await screen.findByRole('button', { name: 'Oturum aç' })).toBeInTheDocument();
  });

  it('moves from the login form to the authenticated shell after a successful sign-in', async () => {
    const user = userEvent.setup();

    fetchCurrentUserMock.mockResolvedValue(null);
    signInMock.mockResolvedValue(administrator);

    renderApp();

    await user.type(await screen.findByLabelText('E-posta'), administrator.email);
    await user.type(screen.getByLabelText('Parola'), 'Correct-Password-1');
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }));

    expect(
      await screen.findByRole('button', { name: administrator.displayName }),
    ).toBeInTheDocument();
  });

  it('signs out from the user menu rather than from a permanent button', async () => {
    const user = userEvent.setup();

    fetchCurrentUserMock.mockResolvedValue(administrator);
    signOutMock.mockResolvedValue();

    renderApp();

    await screen.findByRole('button', { name: administrator.displayName });

    // Sign-out is one level down: it is not reachable until the menu is opened.
    expect(screen.queryByRole('menuitem', { name: 'Çıkış yap' })).not.toBeInTheDocument();

    await user.click(await openUserMenu(user));

    expect(signOutMock).toHaveBeenCalledTimes(1);
    expect(await screen.findByRole('button', { name: 'Oturum aç' })).toBeInTheDocument();
    expect(screen.queryByText(administrator.email)).not.toBeInTheDocument();
  });

  it('keeps the session and reports the failure when signing out does not succeed', async () => {
    const user = userEvent.setup();

    fetchCurrentUserMock.mockResolvedValue(administrator);
    signOutMock.mockRejectedValue(new TypeError('Failed to fetch'));

    renderApp();

    await user.click(await openUserMenu(user));

    expect(
      await screen.findByText('Oturum kapatılamadı. Lütfen tekrar deneyin.'),
    ).toBeInTheDocument();

    await waitFor(() => {
      expect(screen.getByRole('menuitem', { name: 'Çıkış yap' })).toBeEnabled();
    });
  });
});
