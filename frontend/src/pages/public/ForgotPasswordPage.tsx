import { useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { ArrowLeft, ExternalLink, KeyRound, MailCheck } from 'lucide-react';
import { Alert } from '@/components/ui/feedback';
import { Button } from '@/components/ui/button';
import { FormField, Input } from '@/components/ui/input';
import { authApi, errorMessage } from '@/lib/api';

export function ForgotPasswordPage() {
  const [email, setEmail] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [result, setResult] = useState<{ message: string; resetLink?: string | null } | null>(null);

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!email.trim()) {
      setError('Enter the email address associated with your account.');
      return;
    }

    setSubmitting(true);
    setError(null);
    try {
      const response = await authApi.forgotPassword(email.trim());
      setResult(response);
    } catch (caught) {
      setError(errorMessage(caught, 'Unable to process your request right now. Please try again.'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="relative overflow-hidden px-4 py-14 sm:py-20">
      <div className="absolute inset-x-0 top-0 -z-10 h-64 bg-gradient-to-b from-primary/10 to-transparent" aria-hidden="true" />
      <div className="mx-auto w-full max-w-md">
        <div className="rounded-2xl border bg-card p-6 shadow-elevated sm:p-8">
          <span className="grid size-11 place-items-center rounded-xl bg-primary/10 text-primary">
            <KeyRound className="size-5" />
          </span>
          <h1 className="mt-4 text-2xl font-bold tracking-tight">Forgot your password?</h1>
          <p className="mt-1.5 text-sm text-muted-foreground">
            Enter your email address and we&apos;ll send you a secure link to choose a new password.
          </p>

          {result ? (
            <div className="mt-6 space-y-4">
              <Alert variant="success" title="Check your inbox">
                {result.message}
              </Alert>

              {result.resetLink ? (
                <Alert variant="info" title="Development environment">
                  <p>
                    Email delivery is not configured here, so the reset link is shown directly. It is never returned by the
                    API in production.
                  </p>
                  <a
                    href={result.resetLink}
                    className="mt-2 inline-flex items-center gap-1.5 font-semibold text-primary underline underline-offset-2"
                  >
                    Open password reset link <ExternalLink className="size-3.5" />
                  </a>
                </Alert>
              ) : (
                <p className="flex items-start gap-2 text-xs leading-relaxed text-muted-foreground">
                  <MailCheck className="mt-0.5 size-4 shrink-0" />
                  The link expires after a short time. If it doesn&apos;t arrive, check your spam folder or request another
                  one. For your security, we show the same message whether or not an account exists for that address.
                </p>
              )}

              <Button variant="outline" className="w-full" onClick={() => { setResult(null); setEmail(''); }}>
                Use a different email
              </Button>
            </div>
          ) : (
            <form onSubmit={handleSubmit} className="mt-6 space-y-4" noValidate>
              {error ? <Alert variant="danger">{error}</Alert> : null}
              <FormField label="Email address" htmlFor="forgot-email" required>
                <Input
                  id="forgot-email"
                  type="email"
                  autoComplete="email"
                  autoFocus
                  placeholder="you@example.com"
                  value={email}
                  onChange={(event) => setEmail(event.target.value)}
                />
              </FormField>
              <Button type="submit" className="h-11 w-full" loading={submitting}>
                {submitting ? 'Sending link…' : 'Send reset link'}
              </Button>
            </form>
          )}

          <div className="mt-6 text-center">
            <Link to="/login" className="inline-flex items-center gap-1.5 text-sm font-medium text-primary hover:underline">
              <ArrowLeft className="size-4" /> Back to sign in
            </Link>
          </div>
        </div>
      </div>
    </div>
  );
}
