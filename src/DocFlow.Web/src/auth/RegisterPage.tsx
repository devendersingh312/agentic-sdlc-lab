import { useState, type FormEvent } from 'react';
import { AuthApiError, postAuth } from './api';

interface RegistrationAcknowledgment {
  message: string;
  next: '/sign-in';
}

type RegistrationField = 'displayName' | 'email' | 'password';

export function RegisterPage() {
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<Record<string, string[]>>({});
  const [message, setMessage] = useState('');
  const [acknowledgment, setAcknowledgment] = useState<RegistrationAcknowledgment>();

  async function register(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (pending) return;

    const form = new FormData(event.currentTarget);
    setPending(true);
    setErrors({});
    setMessage('');
    try {
      const response = await postAuth<RegistrationAcknowledgment>('/api/auth/register', {
        displayName: form.get('displayName'),
        email: form.get('email'),
        password: form.get('password'),
      });
      if (response) {
        setAcknowledgment(response);
      } else {
        setMessage('Please try again.');
      }
    } catch (error) {
      if (error instanceof AuthApiError && error.problem?.errors) {
        setErrors(error.problem.errors);
        setMessage('Correct the highlighted fields and try again.');
      } else {
        setMessage(error instanceof AuthApiError ? error.message : 'Please try again.');
      }
    } finally {
      setPending(false);
    }
  }

  function fieldError(field: RegistrationField) {
    return errors[field]?.length ? <p id={`${field}-error`}>{errors[field].join(' ')}</p> : null;
  }

  return (
    <main>
      <h1>Register for DocFlow</h1>
      {acknowledgment ? (
        <>
          <p role="status">{acknowledgment.message}</p>
          <a href={acknowledgment.next}>Sign in</a>
        </>
      ) : (
        <form onSubmit={register} noValidate>
          <div>
            <label htmlFor="displayName">Name</label>
            <input id="displayName" name="displayName" autoComplete="name" required
              aria-invalid={Boolean(errors.displayName)}
              aria-describedby={errors.displayName ? 'displayName-error' : undefined} />
            {fieldError('displayName')}
          </div>
          <div>
            <label htmlFor="email">Email</label>
            <input id="email" name="email" type="email" autoComplete="email" required
              aria-invalid={Boolean(errors.email)}
              aria-describedby={errors.email ? 'email-error' : undefined} />
            {fieldError('email')}
          </div>
          <div>
            <label htmlFor="password">Password</label>
            <p id="password-rules">
              Use 15 to 128 characters. Spaces are allowed, and known common or compromised passwords are rejected.
            </p>
            <input id="password" name="password" type="password" autoComplete="new-password" required
              aria-invalid={Boolean(errors.password)}
              aria-describedby={errors.password ? 'password-rules password-error' : 'password-rules'} />
            {fieldError('password')}
          </div>
          {message && <p role="alert">{message}</p>}
          <button type="submit" disabled={pending}>{pending ? 'Submitting…' : 'Register'}</button>
        </form>
      )}
    </main>
  );
}
