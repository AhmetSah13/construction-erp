import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ApiError } from '../api/http';
import LoginPage from './LoginPage';
import { signIn } from './authApi';

vi.mock('./authApi', () => ({ signIn: vi.fn() }));

const signInMock = vi.mocked(signIn);

describe('LoginPage', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('reports missing credentials without calling the API', async () => {
    const user = userEvent.setup();

    render(<LoginPage onSignedIn={vi.fn()} />);

    await user.click(screen.getByRole('button', { name: 'Oturum aç' }));

    expect(await screen.findByText('E-posta adresi gerekli.')).toBeInTheDocument();
    expect(screen.getByText('Parola gerekli.')).toBeInTheDocument();
    expect(signInMock).not.toHaveBeenCalled();
  });

  it('rejects a malformed email address without calling the API', async () => {
    const user = userEvent.setup();

    render(<LoginPage onSignedIn={vi.fn()} />);

    await user.type(screen.getByLabelText('E-posta'), 'not-an-email');
    await user.type(screen.getByLabelText('Parola'), 'Some-Password-1');
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }));

    expect(await screen.findByText('Geçerli bir e-posta adresi girin.')).toBeInTheDocument();
    expect(signInMock).not.toHaveBeenCalled();
  });

  it('shows the server message when the credentials are rejected', async () => {
    const user = userEvent.setup();

    signInMock.mockRejectedValue(new ApiError(401, 'The email address or password is incorrect.'));

    render(<LoginPage onSignedIn={vi.fn()} />);

    await user.type(screen.getByLabelText('E-posta'), 'admin@construction-erp.test');
    await user.type(screen.getByLabelText('Parola'), 'wrong-password');
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }));

    expect(
      await screen.findByText('The email address or password is incorrect.'),
    ).toBeInTheDocument();

    // The form stays usable so the credentials can be corrected.
    expect(screen.getByRole('button', { name: 'Oturum aç' })).toBeEnabled();
  });

  it('reports a network failure', async () => {
    const user = userEvent.setup();

    signInMock.mockRejectedValue(new TypeError('Failed to fetch'));

    render(<LoginPage onSignedIn={vi.fn()} />);

    await user.type(screen.getByLabelText('E-posta'), 'admin@construction-erp.test');
    await user.type(screen.getByLabelText('Parola'), 'Some-Password-1');
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }));

    expect(
      await screen.findByText('Sunucuya ulaşılamadı. Lütfen tekrar deneyin.'),
    ).toBeInTheDocument();
  });

  it('surfaces server-side field validation', async () => {
    const user = userEvent.setup();

    signInMock.mockRejectedValue(
      new ApiError(400, 'One or more validation errors occurred.', {
        password: ['Password is required.'],
      }),
    );

    render(<LoginPage onSignedIn={vi.fn()} />);

    await user.type(screen.getByLabelText('E-posta'), 'admin@construction-erp.test');
    await user.type(screen.getByLabelText('Parola'), 'x');
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }));

    expect(await screen.findByText('Password is required.')).toBeInTheDocument();
    expect(screen.getByLabelText('Parola')).toHaveAttribute('aria-invalid', 'true');
  });

  it('hands the signed-in user to its parent', async () => {
    const user = userEvent.setup();
    const onSignedIn = vi.fn();

    const authenticated = {
      id: '9f1c2f4c-4b0e-4a2f-9d0e-5a6f7b8c9d01',
      email: 'admin@construction-erp.test',
      displayName: 'Bootstrap Administrator',
      roles: ['Administrator'],
    };

    signInMock.mockResolvedValue(authenticated);

    render(<LoginPage onSignedIn={onSignedIn} />);

    await user.type(screen.getByLabelText('E-posta'), '  admin@construction-erp.test  ');
    await user.type(screen.getByLabelText('Parola'), 'Correct-Password-1');
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }));

    expect(signInMock).toHaveBeenCalledWith('admin@construction-erp.test', 'Correct-Password-1');
    expect(onSignedIn).toHaveBeenCalledWith(authenticated);
  });
});
