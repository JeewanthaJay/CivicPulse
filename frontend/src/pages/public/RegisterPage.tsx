import { useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Eye, EyeOff, UserPlus } from 'lucide-react';
import { toast } from 'sonner';
import { PasswordChecklist, isStrongPassword } from '@/components/common/PasswordChecklist';
import { Alert } from '@/components/ui/feedback';
import { Button } from '@/components/ui/button';
import { FormField, Input } from '@/components/ui/input';
import { useAuth } from '@/contexts/AuthContext';
import { errorMessage, isApiError } from '@/lib/api';

interface FieldErrors {
  firstName?: string;
  lastName?: string;
  email?: string;
  phoneNumber?: string;
  password?: string;
  confirmPassword?: string;
}

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const PHONE_PATTERN = /^[0-9+\-\s()]*$/;

export function RegisterPage() {
  const { register } = useAuth();
  const navigate = useNavigate();
  const [form, setForm] = useState({ firstName: '', lastName: '', email: '', phoneNumber: '', password: '', confirmPassword: '' });
  const [showPassword, setShowPassword] = useState(false);
  const [errors, setErrors] = useState<FieldErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const update = (field: keyof typeof form) => (value: string) => {
    setForm((current) => ({ ...current, [field]: value }));
    setErrors((current) => ({ ...current, [field]: undefined, ...(field === 'password' ? { confirmPassword: undefined } : {}) }));
  };

  const validate = (): FieldErrors => {
    const next: FieldErrors = {};
    if (form.firstName.trim().length < 2 || form.firstName.trim().length > 80) next.firstName = 'First name must be between 2 and 80 characters.';
    if (form.lastName.trim().length < 2 || form.lastName.trim().length > 80) next.lastName = 'Last name must be between 2 and 80 characters.';
    if (!EMAIL_PATTERN.test(form.email.trim())) next.email = 'Enter a valid email address.';
    if (form.phoneNumber.trim() && (!PHONE_PATTERN.test(form.phoneNumber.trim()) || form.phoneNumber.trim().length > 20)) {
      next.phoneNumber = 'Phone number may contain digits, spaces and + - ( ) only (max 20 characters).';
    }
    if (!isStrongPassword(form.password)) next.password = 'Your password does not meet all of the requirements below.';
    if (form.confirmPassword !== form.password) next.confirmPassword = 'Passwords do not match.';
    return next;
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const validation = validate();
    setErrors(validation);
    setFormError(null);
    if (Object.values(validation).some(Boolean)) return;

    setSubmitting(true);
    try {
      const user = await register({
        firstName: form.firstName.trim(),
        lastName: form.lastName.trim(),
        email: form.email.trim(),
        password: form.password,
        phoneNumber: form.phoneNumber.trim() || undefined,
      });
      toast.success(`Welcome to CivicPulse, ${user.firstName}!`, { description: 'Your account is ready. Report your first issue any time.' });
      navigate('/dashboard', { replace: true });
    } catch (caught) {
      if (isApiError(caught) && caught.errors) {
        const next: FieldErrors = {};
        for (const field of ['firstName', 'lastName', 'email', 'phoneNumber', 'password'] as const) {
          const message = caught.fieldError(field);
          if (message) next[field] = message;
        }
        setErrors(next);
        if (Object.values(next).some(Boolean)) {
          setFormError('Please correct the highlighted fields.');
          return;
        }
      }
      setFormError(errorMessage(caught, 'Unable to create your account. Please try again.'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="relative overflow-hidden px-4 py-12 sm:py-16">
      <div className="absolute inset-x-0 top-0 -z-10 h-64 bg-gradient-to-b from-primary/10 to-transparent" aria-hidden="true" />
      <div className="mx-auto w-full max-w-lg">
        <div className="rounded-2xl border bg-card p-6 shadow-elevated sm:p-8">
          <span className="grid size-11 place-items-center rounded-xl bg-primary/10 text-primary">
            <UserPlus className="size-5" />
          </span>
          <h1 className="mt-4 text-2xl font-bold tracking-tight">Create your account</h1>
          <p className="mt-1.5 text-sm text-muted-foreground">
            Report local problems, follow their progress and help improve your neighbourhood.
          </p>

          {formError ? (
            <Alert variant="danger" className="mt-5">
              {formError}
            </Alert>
          ) : null}

          <form onSubmit={handleSubmit} className="mt-6 space-y-4" noValidate>
            <div className="grid gap-4 sm:grid-cols-2">
              <FormField label="First name" htmlFor="register-first-name" required error={errors.firstName}>
                <Input
                  id="register-first-name"
                  autoComplete="given-name"
                  autoFocus
                  value={form.firstName}
                  onChange={(event) => update('firstName')(event.target.value)}
                  aria-invalid={Boolean(errors.firstName)}
                />
              </FormField>
              <FormField label="Last name" htmlFor="register-last-name" required error={errors.lastName}>
                <Input
                  id="register-last-name"
                  autoComplete="family-name"
                  value={form.lastName}
                  onChange={(event) => update('lastName')(event.target.value)}
                  aria-invalid={Boolean(errors.lastName)}
                />
              </FormField>
            </div>

            <FormField label="Email address" htmlFor="register-email" required error={errors.email}>
              <Input
                id="register-email"
                type="email"
                autoComplete="email"
                placeholder="you@example.com"
                value={form.email}
                onChange={(event) => update('email')(event.target.value)}
                aria-invalid={Boolean(errors.email)}
              />
            </FormField>

            <FormField label="Phone number" htmlFor="register-phone" hint="Optional — used by staff if they need to reach you." error={errors.phoneNumber}>
              <Input
                id="register-phone"
                type="tel"
                autoComplete="tel"
                placeholder="+94 77 123 4567"
                value={form.phoneNumber}
                onChange={(event) => update('phoneNumber')(event.target.value)}
                aria-invalid={Boolean(errors.phoneNumber)}
              />
            </FormField>

            <FormField label="Password" htmlFor="register-password" required error={errors.password}>
              <div className="relative">
                <Input
                  id="register-password"
                  type={showPassword ? 'text' : 'password'}
                  autoComplete="new-password"
                  value={form.password}
                  onChange={(event) => update('password')(event.target.value)}
                  className="pr-10"
                  aria-invalid={Boolean(errors.password)}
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
              <PasswordChecklist password={form.password} className="mt-2" />
            </FormField>

            <FormField label="Confirm password" htmlFor="register-confirm" required error={errors.confirmPassword}>
              <Input
                id="register-confirm"
                type={showPassword ? 'text' : 'password'}
                autoComplete="new-password"
                value={form.confirmPassword}
                onChange={(event) => update('confirmPassword')(event.target.value)}
                aria-invalid={Boolean(errors.confirmPassword)}
              />
            </FormField>

            <Button type="submit" className="h-11 w-full" loading={submitting}>
              {submitting ? 'Creating your account…' : 'Create account'}
            </Button>
          </form>

          <p className="mt-6 text-center text-sm text-muted-foreground">
            Already have an account?{' '}
            <Link to="/login" className="font-semibold text-primary hover:underline">
              Sign in
            </Link>
          </p>
        </div>
      </div>
    </div>
  );
}
