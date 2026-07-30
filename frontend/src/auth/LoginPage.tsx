import { HardHat } from 'lucide-react';
import { useState, type FormEvent } from 'react';

import { ApiError } from '../api/http';
import Button from '../ui/Button';
import { Alert } from '../ui/Feedback';
import { Input } from '../ui/Field';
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
    emailError = 'E-posta adresi gerekli.';
  } else if (!EMAIL_PATTERN.test(email.trim())) {
    emailError = 'Geçerli bir e-posta adresi girin.';
  }

  return {
    email: emailError,
    password: password === '' ? 'Parola gerekli.' : null,
  };
}

/**
 * The only screen an anonymous visitor can reach.
 *
 * A single centred panel: there is exactly one thing to do here, and nothing on
 * the page competes with it.
 */
export default function LoginPage({ onSignedIn }: LoginPageProps) {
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
        error instanceof ApiError ? error.message : 'Sunucuya ulaşılamadı. Lütfen tekrar deneyin.',
      );
      setSubmitting(false);
    }
  }

  return (
    <main className="flex min-h-dvh flex-col items-center justify-center bg-surface-sunken px-4 py-10">
      <div className="w-full max-w-sm">
        <div className="mb-6 flex flex-col items-center text-center">
          <span
            className="mb-3 inline-flex size-11 items-center justify-center rounded-lg bg-accent-600 shadow-sm"
            aria-hidden="true"
          >
            <HardHat className="size-6 text-neutral-0" />
          </span>

          <h1 className="text-2xl font-semibold tracking-tight text-neutral-900">
            Construction ERP
          </h1>
          <p className="mt-1 text-sm text-neutral-600">Şantiye ve finans yönetim sistemi</p>
        </div>

        <form
          className="flex flex-col gap-4 rounded-xl border border-border bg-surface p-6 shadow-sm"
          onSubmit={(event) => void handleSubmit(event)}
          noValidate
        >
          <h2 className="text-base font-semibold text-neutral-900">Oturum aç</h2>

          {formError !== null && <Alert tone="danger">{formError}</Alert>}

          <Input
            label="E-posta"
            name="email"
            type="email"
            autoComplete="username"
            autoFocus
            value={email}
            onChange={(event) => setEmail(event.target.value)}
            error={fieldErrors.email}
            disabled={submitting}
          />

          <Input
            label="Parola"
            name="password"
            type="password"
            autoComplete="current-password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            error={fieldErrors.password}
            disabled={submitting}
          />

          <Button type="submit" variant="primary" block disabled={submitting} className="mt-1">
            {submitting ? 'Oturum açılıyor…' : 'Oturum aç'}
          </Button>
        </form>

        <p className="mt-4 text-center text-xs text-neutral-500">
          Bu sistem yalnızca yetkili çalışanlar içindir.
        </p>
      </div>
    </main>
  );
}
