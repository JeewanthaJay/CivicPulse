import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { Eye, EyeOff, KeyRound, ShieldCheck, UserRound } from 'lucide-react';
import { toast } from 'sonner';
import { RoleBadge } from '@/components/common/IssueBadges';
import { PageHeader } from '@/components/common/PageHeader';
import { PasswordChecklist, isStrongPassword } from '@/components/common/PasswordChecklist';
import { Alert } from '@/components/ui/feedback';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { FormField, Input } from '@/components/ui/input';
import { useAuth } from '@/contexts/AuthContext';
import { authApi, errorMessage, isApiError } from '@/lib/api';
import { formatDate, initials } from '@/lib/utils';

const PHONE_PATTERN = /^[0-9+\-\s()]*$/;

const PASSWORD_MAX_LENGTH = 128;

interface ProfileFieldErrors {
  firstName?: string;
  lastName?: string;
  phoneNumber?: string;
}

export function ProfilePage() {
  const { user, updateUser, logout } = useAuth();
  const navigate = useNavigate();

  const [firstName, setFirstName] = useState(user?.firstName ?? '');
  const [lastName, setLastName] = useState(user?.lastName ?? '');
  const [phoneNumber, setPhoneNumber] = useState(user?.phoneNumber ?? '');
  const [profileErrors, setProfileErrors] = useState<ProfileFieldErrors>({});
  const [profileError, setProfileError] = useState<string | null>(null);
  const [savingProfile, setSavingProfile] = useState(false);

  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [showPasswords, setShowPasswords] = useState(false);
  const [passwordErrors, setPasswordErrors] = useState<{ currentPassword?: string; newPassword?: string; confirmPassword?: string }>({});
  const [passwordError, setPasswordError] = useState<string | null>(null);
  const [changingPassword, setChangingPassword] = useState(false);

  if (!user) return null;

  const handleProfileSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const nextErrors: ProfileFieldErrors = {};
    const trimmedFirst = firstName.trim();
    const trimmedLast = lastName.trim();
    const trimmedPhone = phoneNumber.trim();

    if (trimmedFirst.length < 2 || trimmedFirst.length > 80) nextErrors.firstName = 'First name must be between 2 and 80 characters.';
    if (trimmedLast.length < 2 || trimmedLast.length > 80) nextErrors.lastName = 'Last name must be between 2 and 80 characters.';
    if (trimmedPhone && (!PHONE_PATTERN.test(trimmedPhone) || trimmedPhone.length > 20)) {
      nextErrors.phoneNumber = 'Phone number may contain digits, spaces and + - ( ) only (max 20 characters).';
    }

    setProfileErrors(nextErrors);
    setProfileError(null);
    if (Object.values(nextErrors).some(Boolean)) return;

    setSavingProfile(true);
    try {
      const updated = await authApi.updateProfile({
        firstName: trimmedFirst,
        lastName: trimmedLast,
        phoneNumber: trimmedPhone || null,
      });
      updateUser(updated);
      setFirstName(updated.firstName);
      setLastName(updated.lastName);
      setPhoneNumber(updated.phoneNumber ?? '');
      toast.success('Profile updated.');
    } catch (caught) {
      if (isApiError(caught) && caught.errors) {
        const mapped: ProfileFieldErrors = {};
        for (const field of ['firstName', 'lastName', 'phoneNumber'] as const) {
          const message = caught.fieldError(field);
          if (message) mapped[field] = message;
        }
        setProfileErrors(mapped);
        if (Object.values(mapped).some(Boolean)) {
          setProfileError('Please correct the highlighted fields.');
          return;
        }
      }
      setProfileError(errorMessage(caught, 'Unable to update your profile right now.'));
    } finally {
      setSavingProfile(false);
    }
  };

  const handlePasswordSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const nextErrors: typeof passwordErrors = {};
    if (!currentPassword) nextErrors.currentPassword = 'Enter your current password.';
    if (!isStrongPassword(newPassword)) nextErrors.newPassword = 'Your new password does not meet all of the requirements below.';
    else if (newPassword.length > PASSWORD_MAX_LENGTH) nextErrors.newPassword = `Password cannot be longer than ${PASSWORD_MAX_LENGTH} characters.`;
    if (confirmPassword !== newPassword) nextErrors.confirmPassword = 'Passwords do not match.';
    if (currentPassword && newPassword && currentPassword === newPassword) {
      nextErrors.newPassword = 'The new password must be different from your current password.';
    }

    setPasswordErrors(nextErrors);
    setPasswordError(null);
    if (Object.values(nextErrors).some(Boolean)) return;

    setChangingPassword(true);
    try {
      const response = await authApi.changePassword({ currentPassword, newPassword });
      toast.success(response.message || 'Password changed. For your security, please sign in again.');
      await logout();
      navigate('/login', { replace: true });
    } catch (caught) {
      if (isApiError(caught) && caught.errors) {
        const mapped: typeof passwordErrors = {};
        for (const field of ['currentPassword', 'newPassword'] as const) {
          const message = caught.fieldError(field);
          if (message) mapped[field] = message;
        }
        setPasswordErrors(mapped);
      }
      setPasswordError(errorMessage(caught, 'Unable to change your password right now.'));
    } finally {
      setChangingPassword(false);
    }
  };

  return (
    <div>
      <PageHeader title="Profile & security" description="Keep your contact details up to date and manage your password." />

      <div className="grid gap-5 lg:grid-cols-[minmax(0,1.05fr)_minmax(0,0.95fr)]">
        <div className="space-y-5">
          <Card>
            <CardContent className="pt-5">
              <div className="flex flex-wrap items-center gap-4">
                <span className="grid size-14 shrink-0 place-items-center rounded-2xl bg-primary/10 text-lg font-bold text-primary">
                  {initials(user.fullName)}
                </span>
                <div className="min-w-0 flex-1">
                  <p className="truncate text-lg font-semibold text-foreground">{user.fullName}</p>
                  <p className="truncate text-sm text-muted-foreground">{user.email}</p>
                  <div className="mt-1.5 flex flex-wrap items-center gap-2">
                    <RoleBadge role={user.role} />
                    {user.departmentName ? <span className="text-xs text-muted-foreground">{user.departmentName}</span> : null}
                    <span className="text-xs text-muted-foreground">· Member since {formatDate(user.createdAt)}</span>
                  </div>
                </div>
              </div>
            </CardContent>
          </Card>

          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2">
                <UserRound className="size-4 text-primary" /> Personal details
              </CardTitle>
              <CardDescription>Your name is shown on your reports, comments and assignments.</CardDescription>
            </CardHeader>
            <CardContent>
              {profileError ? (
                <Alert variant="danger" className="mb-4">
                  {profileError}
                </Alert>
              ) : null}

              <form onSubmit={handleProfileSubmit} className="space-y-4" noValidate>
                <div className="grid gap-4 sm:grid-cols-2">
                  <FormField label="First name" htmlFor="profile-first-name" required error={profileErrors.firstName}>
                    <Input
                      id="profile-first-name"
                      autoComplete="given-name"
                      value={firstName}
                      onChange={(event) => {
                        setFirstName(event.target.value);
                        setProfileErrors((current) => ({ ...current, firstName: undefined }));
                      }}
                      aria-invalid={Boolean(profileErrors.firstName)}
                    />
                  </FormField>
                  <FormField label="Last name" htmlFor="profile-last-name" required error={profileErrors.lastName}>
                    <Input
                      id="profile-last-name"
                      autoComplete="family-name"
                      value={lastName}
                      onChange={(event) => {
                        setLastName(event.target.value);
                        setProfileErrors((current) => ({ ...current, lastName: undefined }));
                      }}
                      aria-invalid={Boolean(profileErrors.lastName)}
                    />
                  </FormField>
                </div>

                <FormField label="Email address" htmlFor="profile-email" hint="Your email is used to sign in and cannot be changed here.">
                  <Input id="profile-email" type="email" value={user.email} readOnly disabled />
                </FormField>

                <FormField label="Phone number" htmlFor="profile-phone" hint="Optional. Staff may use it to reach you about a report." error={profileErrors.phoneNumber}>
                  <Input
                    id="profile-phone"
                    type="tel"
                    autoComplete="tel"
                    placeholder="+94 77 123 4567"
                    value={phoneNumber}
                    onChange={(event) => {
                      setPhoneNumber(event.target.value);
                      setProfileErrors((current) => ({ ...current, phoneNumber: undefined }));
                    }}
                    aria-invalid={Boolean(profileErrors.phoneNumber)}
                  />
                </FormField>

                <div className="flex flex-wrap items-center gap-3 pt-1">
                  <Button type="submit" loading={savingProfile}>
                    {savingProfile ? 'Saving…' : 'Save changes'}
                  </Button>
                  {firstName.trim() !== user.firstName || lastName.trim() !== user.lastName || phoneNumber.trim() !== (user.phoneNumber ?? '') ? (
                    <Button
                      type="button"
                      variant="ghost"
                      onClick={() => {
                        setFirstName(user.firstName);
                        setLastName(user.lastName);
                        setPhoneNumber(user.phoneNumber ?? '');
                        setProfileErrors({});
                        setProfileError(null);
                      }}
                    >
                      Reset
                    </Button>
                  ) : null}
                </div>
              </form>
            </CardContent>
          </Card>
        </div>

        <div className="space-y-5">
          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2">
                <KeyRound className="size-4 text-primary" /> Change password
              </CardTitle>
              <CardDescription>Choose a strong password you do not use anywhere else.</CardDescription>
            </CardHeader>
            <CardContent>
              {passwordError ? (
                <Alert variant="danger" className="mb-4">
                  {passwordError}
                </Alert>
              ) : null}

              <form onSubmit={handlePasswordSubmit} className="space-y-4" noValidate>
                <FormField label="Current password" htmlFor="password-current" required error={passwordErrors.currentPassword}>
                  <Input
                    id="password-current"
                    type={showPasswords ? 'text' : 'password'}
                    autoComplete="current-password"
                    value={currentPassword}
                    onChange={(event) => {
                      setCurrentPassword(event.target.value);
                      setPasswordErrors((current) => ({ ...current, currentPassword: undefined }));
                    }}
                    aria-invalid={Boolean(passwordErrors.currentPassword)}
                  />
                </FormField>

                <FormField label="New password" htmlFor="password-new" required error={passwordErrors.newPassword}>
                  <div className="relative">
                    <Input
                      id="password-new"
                      type={showPasswords ? 'text' : 'password'}
                      autoComplete="new-password"
                      value={newPassword}
                      onChange={(event) => {
                        setNewPassword(event.target.value);
                        setPasswordErrors((current) => ({ ...current, newPassword: undefined, confirmPassword: undefined }));
                      }}
                      className="pr-10"
                      aria-invalid={Boolean(passwordErrors.newPassword)}
                    />
                    <button
                      type="button"
                      className="absolute top-1/2 right-2 grid size-7 -translate-y-1/2 place-items-center rounded-md text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
                      onClick={() => setShowPasswords((visible) => !visible)}
                      aria-label={showPasswords ? 'Hide passwords' : 'Show passwords'}
                      tabIndex={-1}
                    >
                      {showPasswords ? <EyeOff className="size-4" /> : <Eye className="size-4" />}
                    </button>
                  </div>
                  <PasswordChecklist password={newPassword} className="mt-2" />
                </FormField>

                <FormField label="Confirm new password" htmlFor="password-confirm" required error={passwordErrors.confirmPassword}>
                  <Input
                    id="password-confirm"
                    type={showPasswords ? 'text' : 'password'}
                    autoComplete="new-password"
                    value={confirmPassword}
                    onChange={(event) => {
                      setConfirmPassword(event.target.value);
                      setPasswordErrors((current) => ({ ...current, confirmPassword: undefined }));
                    }}
                    aria-invalid={Boolean(passwordErrors.confirmPassword)}
                  />
                </FormField>

                <Button type="submit" className="w-full" loading={changingPassword}>
                  {changingPassword ? 'Updating password…' : 'Update password'}
                </Button>
                <p className="text-xs leading-relaxed text-muted-foreground">
                  Changing your password signs you out everywhere. You will need to sign in again with your new password.
                </p>
              </form>
            </CardContent>
          </Card>

          <Card className="border-primary/15 bg-primary/[0.03]">
            <CardHeader>
              <CardTitle className="flex items-center gap-2">
                <ShieldCheck className="size-4 text-primary" /> Account security
              </CardTitle>
            </CardHeader>
            <CardContent className="space-y-2.5 text-sm leading-relaxed text-muted-foreground">
              <p>Sessions use short-lived access tokens. Your refresh token is stored in a secure, HTTP-only cookie that scripts cannot read.</p>
              <p>When you sign out or change your password, every active session is revoked immediately.</p>
            </CardContent>
          </Card>
        </div>
      </div>
    </div>
  );
}
