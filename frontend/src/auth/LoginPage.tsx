import { useId, useState, type FormEvent } from 'react';

import { ApiError } from '../api/http';
import { signIn, type AuthenticatedUser } from './authApi';

interface LoginPageProps {
  readonly onSignedIn: (user: AuthenticatedUser) => void;
}

interface FieldErrors {
  readonly email: string | null;
  readonly password: string | null;
}

const NO_FIELD_ERRORS: FieldErrors = { email: null, password: null };

// Deliberately permissive. The server is the authority on whether an account exists; the form
// only catches obvious typing mistakes before a round trip.
const EMAIL_PATTERN = /^\S+@\S+\.\S+$/;

function validate(email: string, password: string): FieldErrors {
  let emailError: string | null = null;

  if (email.trim() === '') {
    emailError = 'Email is required.';
  } else if (!EMAIL_PATTERN.test(email.trim())) {
    emailError = 'Enter a valid email address.';
  }

  return {
    email: emailError,
    password: password === '' ? 'Password is required.' : null,
  };
}

export default function LoginPage({ onSignedIn }: LoginPageProps) {
  const emailId = useId();
  const passwordId = useId();

  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(NO_FIELD_ERRORS);
  const [formError, setFormError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  async function handleSubmit(event: FormEvent<HTMLFormElement>): Promise<void> {
    event.preventDefault();

    const errors = validate(email, password);

    setFieldErrors(errors);
    setFormError(null);

    if (errors.email !== null || errors.password !== null) {
      return;
    }

    setSubmitting(true);

    try {
      onSignedIn(await signIn(email.trim(), password));
    } catch (error) {
      if (error instanceof ApiError && error.validationErrors !== null) {
        // The server rejected a field the client considered acceptable.
        setFieldErrors({
          email: error.validationErrors['email']?.[0] ?? null,
          password: error.validationErrors['password']?.[0] ?? null,
        });
      }

      setFormError(
        error instanceof ApiError ? error.message : 'Could not reach the server. Please try again.',
      );
      setSubmitting(false);
    }
  }

  return (
    <main className="app-shell">
      <h1>Construction ERP</h1>

      <form className="sign-in" onSubmit={(event) => void handleSubmit(event)} noValidate>
        <h2>Sign in</h2>

        {formError !== null && (
          <p className="sign-in__error" role="alert">
            {formError}
          </p>
        )}

        <div className="sign-in__field">
          <label htmlFor={emailId}>Email</label>
          <input
            id={emailId}
            name="email"
            type="email"
            autoComplete="username"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
            aria-invalid={fieldErrors.email !== null}
            aria-describedby={fieldErrors.email !== null ? `${emailId}-error` : undefined}
            disabled={submitting}
          />
          {fieldErrors.email !== null && (
            <span className="sign-in__error" id={`${emailId}-error`} role="alert">
              {fieldErrors.email}
            </span>
          )}
        </div>

        <div className="sign-in__field">
          <label htmlFor={passwordId}>Password</label>
          <input
            id={passwordId}
            name="password"
            type="password"
            autoComplete="current-password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            aria-invalid={fieldErrors.password !== null}
            aria-describedby={fieldErrors.password !== null ? `${passwordId}-error` : undefined}
            disabled={submitting}
          />
          {fieldErrors.password !== null && (
            <span className="sign-in__error" id={`${passwordId}-error`} role="alert">
              {fieldErrors.password}
            </span>
          )}
        </div>

        <button type="submit" disabled={submitting}>
          {submitting ? 'Signing in…' : 'Sign in'}
        </button>
      </form>
    </main>
  );
}
