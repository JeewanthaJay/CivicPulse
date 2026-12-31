import { useState, type FormEvent } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { CheckCircle2, Eye, EyeOff, ShieldCheck } from 'lucide-react';
import { PasswordChecklist, isStrongPassword } from '@/components/common/PasswordChecklist';
import { Alert } from '@/components/ui/feedback';
import { Button } from '@/components/ui/button';
import { FormField, Input } from '@/components/ui/input';
import { authApi, errorMessage } from '@/lib/api';

export function ResetPasswordPage() {
  const [searchParams] = useSearchParams();
  const email = searchParams.get('email') ?? '';
  const token = searchParams.get('token') ?? '';

  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [fieldErrors, setFieldErrors] = useState<{ newPassword?: string; confirmPassword?: string }>({});
  const [submitting, setSubmitting] = useState(false);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);

  const linkIsComplete = Boolean(email && token);

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const nextErrors: typeof fieldErrors = {};
    if (!isStrongPassword(newPassword)) nextErrors.newPassword = 'Your password does not meet all of the requirements below.';
    if (confirmPassword !== newPassword) nextErrors.confirmPassword = 'Passwords do not match.';
    setFieldErrors(nextErrors);
    setError(null);
    if (Object.values(nextErrors).some(Boolean)) return;

    setSubmitting(true);
    try {
      const response = await authApi.resetPassword({ email, token, newPassword });
      setSuccessMessage(response.message);
    } catch (caught) {
      setError(errorMessage(caught, 'This reset link may have expired or already been used. Please request a new one.'));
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
            <ShieldCheck className="size-5" />
          </span>
          <h1 className="mt-4 text-2xl font-bold tracking-tight">Choose a new password</h1>

          {successMessage ? (
            <div className="mt-6 space-y-5">
              <Alert variant="success" title="Password updated">
                {successMessage}
              </Alert>
              <Button asChild className="h-11 w-full">
                <Link to="/login">
                  <CheckCircle2 /> Continue to sign in
                </Link>
              </Button>
            </div>
          ) : !linkIsComplete ? (
            <div className="mt-6 space-y-5">
              <Alert variant="warning" title="This reset link is incomplete">
                Open the full link from your password reset email, or request a new one below.
              </Alert>
              <Button asChild className="w-full">
                <Link to="/forgot-password">Request a new reset link</Link>
              </Button>
              <p className="text-center text-sm text-muted-foreground">
                <Link to="/login" className="font-medium text-primary hover:underline">
                  Back to sign in
                </Link>
              </p>
            </div>
          ) : (
            <>
              <p className="mt-1.5 text-sm text-muted-foreground">
                Setting a new password for <span className="font-semibold text-foreground">{email}</span>. For your security,
                all other sessions will be signed out.
              </p>

              {error ? (
                <Alert variant="danger" className="mt-5">
                  {error}
                </Alert>
              ) : null}

              <form onSubmit={handleSubmit} className="mt-6 space-y-4" noValidate>
                <FormField label="New password" htmlFor="reset-password" required error={fieldErrors.newPassword}>
                  <div className="relative">
                    <Input
                      id="reset-password"
                      type={showPassword ? 'text' : 'password'}
                      autoComplete="new-password"
                      autoFocus
                      value={newPassword}
                      onChange={(event) => {
                        setNewPassword(event.target.value);
                        setFieldErrors((current) => ({ ...current, newPassword: undefined, confirmPassword: undefined }));
                      }}
                      className="pr-10"
                      aria-invalid={Boolean(fieldErrors.newPassword)}
                    />
                    <button
                      type="button"
                      className="absolute top-1/2 right-2 grid size-7 -translate-y-1/2 place-items-center rounded-md text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
                      onClick={() => setShowPassword((visible) => !visible)}
                      aria-label={showPassword ? 'Hide password' : 'Show password'}
                      tabIndex={-1}
                    >
                      {showPassword ? <EyeOff className="size-4" /> : <Eye className="size-4" />}
                    </button>
                  </div>
                  <PasswordChecklist password={newPassword} className="mt-2" />
                </FormField>

                <FormField label="Confirm new password" htmlFor="reset-confirm" required error={fieldErrors.confirmPassword}>
                  <Input
                    id="reset-confirm"
                    type={showPassword ? 'text' : 'password'}
                    autoComplete="new-password"
                    value={confirmPassword}
                    onChange={(event) => {
                      setConfirmPassword(event.target.value);
                      setFieldErrors((current) => ({ ...current, confirmPassword: undefined }));
                    }}
                    aria-invalid={Boolean(fieldErrors.confirmPassword)}
                  />
                </FormField>

                <Button type="submit" className="h-11 w-full" loading={submitting}>
                  {submitting ? 'Updating password…' : 'Update password'}
                </Button>
              </form>

              <p className="mt-6 text-center text-sm text-muted-foreground">
                Remembered it?{' '}
                <Link to="/login" className="font-semibold text-primary hover:underline">
                  Sign in
                </Link>
              </p>
            </>
          )}
        </div>
      </div>
    </div>
  );
}
