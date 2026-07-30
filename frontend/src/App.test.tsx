import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import App from './App';
import { fetchCurrentUser, signIn, signOut, type AuthenticatedUser } from './auth/authApi';

vi.mock('./auth/authApi', () => ({
  fetchCurrentUser: vi.fn(),
  signIn: vi.fn(),
  signOut: vi.fn(),
}));

const fetchCurrentUserMock = vi.mocked(fetchCurrentUser);
const signInMock = vi.mocked(signIn);
const signOutMock = vi.mocked(signOut);

const administrator: AuthenticatedUser = {
  id: '9f1c2f4c-4b0e-4a2f-9d0e-5a6f7b8c9d01',
  email: 'admin@construction-erp.test',
  displayName: 'Bootstrap Administrator',
  roles: ['Administrator'],
};

describe('App', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('renders the application shell heading', async () => {
    fetchCurrentUserMock.mockResolvedValue(null);

    render(<App />);

    expect(screen.getByRole('heading', { level: 1, name: 'Construction ERP' })).toBeInTheDocument();

    await screen.findByRole('button', { name: 'Sign in' });
  });

  it('shows the login form when there is no session', async () => {
    fetchCurrentUserMock.mockResolvedValue(null);

    render(<App />);

    expect(await screen.findByRole('button', { name: 'Sign in' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Sign out' })).not.toBeInTheDocument();
  });

  it('shows the authenticated shell when the session cookie is still valid', async () => {
    fetchCurrentUserMock.mockResolvedValue(administrator);

    render(<App />);

    expect(await screen.findByText('Bootstrap Administrator')).toBeInTheDocument();
    expect(screen.getByText('Roles: Administrator')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Sign out' })).toBeInTheDocument();
  });

  it('falls back to the login form when the session lookup fails', async () => {
    fetchCurrentUserMock.mockRejectedValue(new TypeError('Failed to fetch'));

    render(<App />);

    expect(await screen.findByRole('button', { name: 'Sign in' })).toBeInTheDocument();
  });

  it('moves from the login form to the authenticated shell after a successful sign-in', async () => {
    const user = userEvent.setup();

    fetchCurrentUserMock.mockResolvedValue(null);
    signInMock.mockResolvedValue(administrator);

    render(<App />);

    await user.type(await screen.findByLabelText('Email'), administrator.email);
    await user.type(screen.getByLabelText('Password'), 'Correct-Password-1');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByRole('button', { name: 'Sign out' })).toBeInTheDocument();
    expect(screen.getByText('Bootstrap Administrator')).toBeInTheDocument();
  });

  it('returns to the login form after signing out', async () => {
    const user = userEvent.setup();

    fetchCurrentUserMock.mockResolvedValue(administrator);
    signOutMock.mockResolvedValue();

    render(<App />);

    await user.click(await screen.findByRole('button', { name: 'Sign out' }));

    expect(signOutMock).toHaveBeenCalledTimes(1);
    expect(await screen.findByRole('button', { name: 'Sign in' })).toBeInTheDocument();
    expect(screen.queryByText('Bootstrap Administrator')).not.toBeInTheDocument();
  });

  it('keeps the session and reports the failure when signing out does not succeed', async () => {
    const user = userEvent.setup();

    fetchCurrentUserMock.mockResolvedValue(administrator);
    signOutMock.mockRejectedValue(new TypeError('Failed to fetch'));

    render(<App />);

    await user.click(await screen.findByRole('button', { name: 'Sign out' }));

    expect(await screen.findByText('Could not sign out. Please try again.')).toBeInTheDocument();

    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Sign out' })).toBeEnabled();
    });
  });
});
