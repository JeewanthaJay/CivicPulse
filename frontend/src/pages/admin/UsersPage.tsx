import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Eye, EyeOff, Pencil, PlusCircle, RefreshCw, Search, UserPlus, Users, X } from 'lucide-react';
import { toast } from 'sonner';
import { ActiveBadge, RoleBadge } from '@/components/common/IssueBadges';
import { PageHeader } from '@/components/common/PageHeader';
import { Pagination } from '@/components/common/Pagination';
import { PasswordChecklist, isStrongPassword } from '@/components/common/PasswordChecklist';
import { EmptyState, ErrorState, ListSkeleton } from '@/components/common/States';
import { Alert, Toggle } from '@/components/ui/feedback';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { FormField, Input, Select } from '@/components/ui/input';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow, TableWrap } from '@/components/ui/table';
import { useAuth } from '@/contexts/AuthContext';
import { useLoad } from '@/hooks/useLoad';
import { useRealtimeRefresh } from '@/hooks/useRealtimeRefresh';
import { errorMessage, isApiError } from '@/lib/api';
import { adminApi, type AdminUserListParams } from '@/lib/endpoints';
import type { AdminUser, Department, PagedResult, Role } from '@/lib/types';
import { cn, formatDate, initials, ROLE_LABELS, ROLES } from '@/lib/utils';

const PAGE_SIZE = 10;

const ROLE_VALUES = new Set<string>(ROLES);

const SORT_OPTIONS = [
  { value: 'newest', label: 'Newest accounts first', sortBy: 'createdAt', sortDirection: 'desc' },
  { value: 'oldest', label: 'Oldest accounts first', sortBy: 'createdAt', sortDirection: 'asc' },
  { value: 'name', label: 'Name (A–Z)', sortBy: 'name', sortDirection: 'asc' },
  { value: 'email', label: 'Email (A–Z)', sortBy: 'email', sortDirection: 'asc' },
  { value: 'role', label: 'Role', sortBy: 'role', sortDirection: 'asc' },
] as const;

type SortValue = (typeof SORT_OPTIONS)[number]['value'];
const SORT_VALUES = new Set<string>(SORT_OPTIONS.map((option) => option.value));

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const PHONE_PATTERN = /^[0-9+\-\s()]*$/;

function requiresDepartment(role: Role): boolean {
  return role === 'Staff' || role === 'DepartmentManager';
}

// ---------------------------------------------------------------------------
// Create / edit user dialog
// ---------------------------------------------------------------------------

type UserDialogMode = { type: 'create' } | { type: 'edit'; user: AdminUser };

interface UserFieldErrors {
  firstName?: string;
  lastName?: string;
  email?: string;
  password?: string;
  confirmPassword?: string;
  phoneNumber?: string;
  role?: string;
  departmentId?: string;
}

function UserFormDialog({
  mode,
  departments,
  onOpenChange,
  onSaved,
}: {
  mode: UserDialogMode;
  departments: Department[];
  onOpenChange: (open: boolean) => void;
  onSaved: (user: AdminUser) => void;
}) {
  const { user: currentUser } = useAuth();
  const editing = mode.type === 'edit' ? mode.user : null;
  const editingSelf = Boolean(editing && editing.id === currentUser?.id);

  const [firstName, setFirstName] = useState(editing?.firstName ?? '');
  const [lastName, setLastName] = useState(editing?.lastName ?? '');
  const [email, setEmail] = useState(editing?.email ?? '');
  const [phoneNumber, setPhoneNumber] = useState(editing?.phoneNumber ?? '');
  const [role, setRole] = useState<Role>(editing?.role ?? 'Citizen');
  const [departmentId, setDepartmentId] = useState(editing?.departmentId ?? '');
  const [isActive, setIsActive] = useState(editing?.isActive ?? true);
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [errors, setErrors] = useState<UserFieldErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const needsDepartment = requiresDepartment(role);

  // Keep the form in sync if the dialog is reused for another user without unmounting.
  useEffect(() => {
    setFirstName(editing?.firstName ?? '');
    setLastName(editing?.lastName ?? '');
    setEmail(editing?.email ?? '');
    setPhoneNumber(editing?.phoneNumber ?? '');
    setRole(editing?.role ?? 'Citizen');
    setDepartmentId(editing?.departmentId ?? '');
    setIsActive(editing?.isActive ?? true);
    setPassword('');
    setConfirmPassword('');
    setErrors({});
    setFormError(null);
  }, [editing]);

  const activeDepartments = useMemo(() => departments.filter((department) => department.isActive), [departments]);
  const currentDepartmentInactive = needsDepartment && Boolean(departmentId) && !activeDepartments.some((department) => department.id === departmentId);
  const currentDepartmentName = editing?.departmentId === departmentId ? editing?.departmentName : departments.find((department) => department.id === departmentId)?.name;

  const clearError = (field: keyof UserFieldErrors) => setErrors((current) => ({ ...current, [field]: undefined }));

  const validate = (): UserFieldErrors => {
    const next: UserFieldErrors = {};
    const first = firstName.trim();
    const last = lastName.trim();
    const phone = phoneNumber.trim();

    if (first.length < 2 || first.length > 80) next.firstName = 'First name must be between 2 and 80 characters.';
    if (last.length < 2 || last.length > 80) next.lastName = 'Last name must be between 2 and 80 characters.';
    if (!editing) {
      const trimmedEmail = email.trim();
      if (!trimmedEmail) next.email = 'Enter an email address.';
      else if (trimmedEmail.length > 256 || !EMAIL_PATTERN.test(trimmedEmail)) next.email = 'Enter a valid email address.';
      if (!isStrongPassword(password)) next.password = 'The password does not meet all of the requirements below.';
      if (confirmPassword !== password) next.confirmPassword = 'Passwords do not match.';
    }
    if (phone && (phone.length > 20 || !PHONE_PATTERN.test(phone))) {
      next.phoneNumber = 'Phone number may contain digits, spaces and + - ( ) only (max 20 characters).';
    }
    if (needsDepartment && !departmentId) next.departmentId = 'Staff and department managers must belong to a department.';
    return next;
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const next = validate();
    setErrors(next);
    setFormError(null);
    if (Object.values(next).some(Boolean)) {
      setFormError('Please correct the highlighted fields.');
      return;
    }

    const trimmedPhone = phoneNumber.trim() || null;
    setSaving(true);
    try {
      let saved: AdminUser;
      if (editing) {
        saved = await adminApi.updateUser(editing.id, {
          firstName: firstName.trim(),
          lastName: lastName.trim(),
          role,
          departmentId: needsDepartment ? departmentId : null,
          isActive,
          phoneNumber: trimmedPhone,
        });
        toast.success('User updated.', { description: `${saved.fullName} (${ROLE_LABELS[saved.role]}) was saved.` });
      } else {
        saved = await adminApi.createUser({
          firstName: firstName.trim(),
          lastName: lastName.trim(),
          email: email.trim(),
          password,
          role,
          departmentId: needsDepartment ? departmentId : null,
          phoneNumber: trimmedPhone,
        });
        toast.success('User created.', { description: `${saved.fullName} can now sign in as ${ROLE_LABELS[saved.role]}.` });
      }
      onSaved(saved);
      onOpenChange(false);
    } catch (caught) {
      if (isApiError(caught) && caught.errors) {
        const mapped: UserFieldErrors = {
          firstName: caught.fieldError('firstName'),
          lastName: caught.fieldError('lastName'),
          email: caught.fieldError('email'),
          password: caught.fieldError('password'),
          phoneNumber: caught.fieldError('phoneNumber'),
          role: caught.fieldError('role'),
          departmentId: caught.fieldError('departmentId'),
        };
        if (Object.values(mapped).some(Boolean)) {
          setErrors(mapped);
          setFormError('Please correct the highlighted fields.');
          return;
        }
      }
      setFormError(errorMessage(caught, 'Unable to save this user right now. Please try again.'));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open onOpenChange={(open) => (!saving ? onOpenChange(open) : undefined)}>
      <DialogContent className="max-w-xl">
        <DialogHeader>
          <DialogTitle>{editing ? 'Edit user' : 'Add user'}</DialogTitle>
          <DialogDescription>
            {editing
              ? 'Update this person’s details, role, department or account status.'
              : 'Create an account directly. The person can sign in immediately with the password you set here.'}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4" noValidate>
          {formError ? <Alert variant="danger">{formError}</Alert> : null}

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="First name" htmlFor="user-first-name" required error={errors.firstName}>
              <Input
                id="user-first-name"
                autoComplete="off"
                maxLength={80}
                value={firstName}
                disabled={saving}
                onChange={(event) => {
                  setFirstName(event.target.value);
                  clearError('firstName');
                }}
                aria-invalid={Boolean(errors.firstName)}
              />
            </FormField>
            <FormField label="Last name" htmlFor="user-last-name" required error={errors.lastName}>
              <Input
                id="user-last-name"
                autoComplete="off"
                maxLength={80}
                value={lastName}
                disabled={saving}
                onChange={(event) => {
                  setLastName(event.target.value);
                  clearError('lastName');
                }}
                aria-invalid={Boolean(errors.lastName)}
              />
            </FormField>
          </div>

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField
              label="Email address"
              htmlFor="user-email"
              required={!editing}
              error={errors.email}
              hint={editing ? 'Email addresses cannot be changed here.' : undefined}
            >
              <Input
                id="user-email"
                type="email"
                autoComplete="off"
                value={email}
                readOnly={Boolean(editing)}
                disabled={Boolean(editing) || saving}
                onChange={(event) => {
                  setEmail(event.target.value);
                  clearError('email');
                }}
                aria-invalid={Boolean(errors.email)}
              />
            </FormField>
            <FormField label="Phone number" htmlFor="user-phone" error={errors.phoneNumber} hint="Optional.">
              <Input
                id="user-phone"
                type="tel"
                autoComplete="off"
                placeholder="+94 77 123 4567"
                value={phoneNumber}
                disabled={saving}
                onChange={(event) => {
                  setPhoneNumber(event.target.value);
                  clearError('phoneNumber');
                }}
                aria-invalid={Boolean(errors.phoneNumber)}
              />
            </FormField>
          </div>

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField
              label="Role"
              htmlFor="user-role"
              required
              error={errors.role}
              hint={editingSelf ? 'You cannot change your own administrator role.' : 'Citizens report issues; staff carry out work; managers run a department.'}
            >
              <Select
                id="user-role"
                value={role}
                disabled={saving || editingSelf}
                onChange={(event) => {
                  const nextRole = event.target.value as Role;
                  setRole(nextRole);
                  if (!requiresDepartment(nextRole)) setDepartmentId('');
                  clearError('role');
                  clearError('departmentId');
                }}
                aria-invalid={Boolean(errors.role)}
              >
                {ROLES.map((value) => (
                  <option key={value} value={value}>
                    {ROLE_LABELS[value]}
                  </option>
                ))}
              </Select>
            </FormField>

            {needsDepartment ? (
              <FormField
                label="Department"
                htmlFor="user-department"
                required
                error={errors.departmentId}
                hint={currentDepartmentInactive ? 'The current department is inactive. Choose an active department to save.' : undefined}
              >
                <Select
                  id="user-department"
                  value={departmentId}
                  disabled={saving}
                  onChange={(event) => {
                    setDepartmentId(event.target.value);
                    clearError('departmentId');
                  }}
                  aria-invalid={Boolean(errors.departmentId || currentDepartmentInactive)}
                >
                  <option value="">Select a department</option>
                  {currentDepartmentInactive ? (
                    <option value={departmentId} disabled>
                      {currentDepartmentName ?? 'Current department'} (inactive)
                    </option>
                  ) : null}
                  {activeDepartments.map((department) => (
                    <option key={department.id} value={department.id}>
                      {department.name}
                    </option>
                  ))}
                </Select>
              </FormField>
            ) : (
              <div className="hidden sm:block" aria-hidden="true" />
            )}
          </div>

          {!editing ? (
            <>
              <div className="grid gap-4 sm:grid-cols-2">
                <FormField label="Temporary password" htmlFor="user-password" required error={errors.password}>
                  <div className="relative">
                    <Input
                      id="user-password"
                      type={showPassword ? 'text' : 'password'}
                      autoComplete="new-password"
                      value={password}
                      disabled={saving}
                      onChange={(event) => {
                        setPassword(event.target.value);
                        clearError('password');
                        clearError('confirmPassword');
                      }}
                      className="pr-10"
                      aria-invalid={Boolean(errors.password)}
                    />
                    <button
                      type="button"
                      className="absolute top-1/2 right-2 grid size-7 -translate-y-1/2 place-items-center rounded-md text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
                      onClick={() => setShowPassword((visible) => !visible)}
                      aria-label={showPassword ? 'Hide passwords' : 'Show passwords'}
                      tabIndex={-1}
                    >
                      {showPassword ? <EyeOff className="size-4" /> : <Eye className="size-4" />}
                    </button>
                  </div>
                </FormField>
                <FormField label="Confirm password" htmlFor="user-password-confirm" required error={errors.confirmPassword}>
                  <Input
                    id="user-password-confirm"
                    type={showPassword ? 'text' : 'password'}
                    autoComplete="new-password"
                    value={confirmPassword}
                    disabled={saving}
                    onChange={(event) => {
                      setConfirmPassword(event.target.value);
                      clearError('confirmPassword');
                    }}
                    aria-invalid={Boolean(errors.confirmPassword)}
                  />
                </FormField>
              </div>
              <PasswordChecklist password={password} />
              <p className="text-xs leading-relaxed text-muted-foreground">
                Share the temporary password with the user through a secure channel and ask them to change it from their profile after signing in.
              </p>
            </>
          ) : (
            <div className="rounded-xl border bg-muted/30 px-4 py-3">
              <div className="flex items-start justify-between gap-4">
                <div>
                  <label htmlFor="user-active-toggle" className="text-sm font-medium text-foreground">
                    Account active
                  </label>
                  <p className="mt-0.5 text-xs leading-relaxed text-muted-foreground">
                    {editingSelf
                      ? 'You cannot deactivate your own account.'
                      : isActive
                        ? 'The user can sign in and use CivicPulse.'
                        : 'The user cannot sign in. Existing sessions are revoked when you save.'}
                  </p>
                </div>
                <Toggle
                  id="user-active-toggle"
                  checked={isActive}
                  onCheckedChange={setIsActive}
                  disabled={saving || editingSelf}
                  aria-label="Account active"
                />
              </div>
            </div>
          )}

          {editing ? (
            <p className="text-xs leading-relaxed text-muted-foreground">
              Changing a user’s role or deactivating their account signs them out of all active sessions.
            </p>
          ) : null}

          <DialogFooter>
            <Button variant="outline" onClick={() => onOpenChange(false)} disabled={saving}>
              Cancel
            </Button>
            <Button type="submit" loading={saving}>
              {saving ? 'Saving…' : editing ? 'Save changes' : 'Create user'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

// ---------------------------------------------------------------------------
// Page
// ---------------------------------------------------------------------------

export function UsersPage() {
  const { user: currentUser, refreshUser } = useAuth();
  const [searchParams, setSearchParams] = useSearchParams();

  const page = Math.max(1, Number.parseInt(searchParams.get('page') ?? '1', 10) || 1);
  const q = (searchParams.get('q') ?? '').trim();
  const rawRole = searchParams.get('role') ?? '';
  const role: Role | '' = ROLE_VALUES.has(rawRole) ? (rawRole as Role) : '';
  const department = searchParams.get('department') ?? '';
  const activeFilter = searchParams.get('active') === 'active' ? 'active' : searchParams.get('active') === 'inactive' ? 'inactive' : '';
  const rawSort = searchParams.get('sort') ?? 'newest';
  const sort: SortValue = SORT_VALUES.has(rawSort) ? (rawSort as SortValue) : 'newest';
  const hasFilters = Boolean(q || role || department || activeFilter || sort !== 'newest');

  const [searchText, setSearchText] = useState(q);
  useEffect(() => {
    setSearchText(q);
  }, [q]);

  const [data, setData] = useState<PagedResult<AdminUser> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reloadToken, setReloadToken] = useState(0);
  const [dialogMode, setDialogMode] = useState<UserDialogMode | null>(null);

  const departmentsState = useLoad(adminApi.departments, { refreshOnNotification: false });
  const departments = useMemo(() => departmentsState.data ?? [], [departmentsState.data]);

  const params = useMemo<AdminUserListParams>(() => {
    const option = SORT_OPTIONS.find((candidate) => candidate.value === sort) ?? SORT_OPTIONS[0];
    return {
      page,
      pageSize: PAGE_SIZE,
      search: q || undefined,
      role: role || undefined,
      departmentId: department || undefined,
      isActive: activeFilter === 'active' ? true : activeFilter === 'inactive' ? false : undefined,
      sortBy: option.sortBy,
      sortDirection: option.sortDirection,
    };
  }, [page, q, role, department, activeFilter, sort]);
  const requestKey = JSON.stringify(params);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);
    const current = JSON.parse(requestKey) as AdminUserListParams;
    adminApi
      .users(current)
      .then((result) => {
        if (!cancelled) setData(result);
      })
      .catch((caught: unknown) => {
        if (!cancelled) setError(errorMessage(caught, 'Unable to load users right now.'));
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [requestKey, reloadToken]);

  const reload = useCallback(() => setReloadToken((token) => token + 1), []);
  useRealtimeRefresh(reload);

  const updateParams = (changes: Record<string, string | null>) => {
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        for (const [key, value] of Object.entries(changes)) {
          if (value === null || value === '') next.delete(key);
          else next.set(key, value);
        }
        if (!('page' in changes)) next.delete('page');
        return next;
      },
      { replace: true },
    );
  };

  const handleSearchSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    updateParams({ q: searchText.trim() || null });
  };

  const clearFilters = () => setSearchParams({}, { replace: true });

  const handleSaved = (saved: AdminUser) => {
    if (saved.id === currentUser?.id) {
      void refreshUser();
    }
    reload();
  };

  return (
    <div>
      <PageHeader
        title="Users"
        description="Manage everyone who can sign in to CivicPulse: citizens, field staff, department managers and administrators."
        actions={
          <>
            <Button variant="outline" onClick={reload} disabled={loading}>
              <RefreshCw className={loading ? 'animate-spin' : undefined} /> Refresh
            </Button>
            <Button onClick={() => setDialogMode({ type: 'create' })}>
              <UserPlus /> Add user
            </Button>
          </>
        }
      />

      <Card className="mb-5 p-4">
        <form onSubmit={handleSearchSubmit} className="grid gap-3 md:grid-cols-2 xl:grid-cols-12" role="search" aria-label="Filter users">
          <div className="space-y-1.5 md:col-span-2 xl:col-span-4">
            <label htmlFor="users-search" className="text-sm font-medium leading-none text-foreground">
              Search
            </label>
            <div className="flex gap-2">
              <div className="relative flex-1">
                <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden="true" />
                <Input
                  id="users-search"
                  type="search"
                  placeholder="Name or email address"
                  value={searchText}
                  onChange={(event) => setSearchText(event.target.value)}
                  className="pl-9"
                />
              </div>
              <Button type="submit" variant="secondary" aria-label="Search users">
                Search
              </Button>
            </div>
          </div>

          <div className="space-y-1.5 xl:col-span-2">
            <label htmlFor="users-role" className="text-sm font-medium leading-none text-foreground">
              Role
            </label>
            <Select id="users-role" value={role} onChange={(event) => updateParams({ role: event.target.value || null })}>
              <option value="">All roles</option>
              {ROLES.map((value) => (
                <option key={value} value={value}>
                  {ROLE_LABELS[value]}
                </option>
              ))}
            </Select>
          </div>

          <div className="space-y-1.5 xl:col-span-2">
            <label htmlFor="users-department" className="text-sm font-medium leading-none text-foreground">
              Department
            </label>
            <Select id="users-department" value={department} onChange={(event) => updateParams({ department: event.target.value || null })}>
              <option value="">All departments</option>
              {departments.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.name}
                  {item.isActive ? '' : ' (inactive)'}
                </option>
              ))}
            </Select>
          </div>

          <div className="space-y-1.5 xl:col-span-2">
            <label htmlFor="users-active" className="text-sm font-medium leading-none text-foreground">
              Account status
            </label>
            <Select id="users-active" value={activeFilter} onChange={(event) => updateParams({ active: event.target.value || null })}>
              <option value="">All accounts</option>
              <option value="active">Active only</option>
              <option value="inactive">Inactive only</option>
            </Select>
          </div>

          <div className="space-y-1.5 xl:col-span-2">
            <label htmlFor="users-sort" className="text-sm font-medium leading-none text-foreground">
              Sort by
            </label>
            <Select id="users-sort" value={sort} onChange={(event) => updateParams({ sort: event.target.value === 'newest' ? null : event.target.value })}>
              {SORT_OPTIONS.map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </Select>
          </div>

          {hasFilters ? (
            <div className="flex items-end md:col-span-2 xl:col-span-12">
              <Button type="button" variant="ghost" size="sm" onClick={clearFilters}>
                <X /> Clear filters
              </Button>
            </div>
          ) : null}
        </form>
      </Card>

      {loading && !data ? (
        <ListSkeleton rows={6} />
      ) : error && !data ? (
        <ErrorState message={error} onRetry={reload} />
      ) : data && data.items.length === 0 ? (
        <EmptyState
          icon={hasFilters ? Search : Users}
          title={hasFilters ? 'No users match these filters' : 'No users yet'}
          description={
            hasFilters
              ? 'Try a different search term or clear the filters to see all accounts.'
              : 'Create the first account with the “Add user” button.'
          }
          action={
            hasFilters ? (
              <Button variant="outline" onClick={clearFilters}>
                <X /> Clear filters
              </Button>
            ) : (
              <Button onClick={() => setDialogMode({ type: 'create' })}>
                <PlusCircle /> Add user
              </Button>
            )
          }
        />
      ) : data ? (
        <>
          {error ? <p className="mb-3 text-sm font-medium text-destructive">{error}</p> : null}
          <Card className={cn('overflow-hidden transition-opacity', loading && 'opacity-60')} aria-busy={loading}>
            <TableWrap>
              <Table className="min-w-[920px]">
                <TableHeader>
                  <TableRow>
                    <TableHead>User</TableHead>
                    <TableHead>Role</TableHead>
                    <TableHead>Department</TableHead>
                    <TableHead>Phone</TableHead>
                    <TableHead>Status</TableHead>
                    <TableHead>Joined</TableHead>
                    <TableHead className="text-right">Actions</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {data.items.map((account) => (
                    <TableRow key={account.id} className={cn(!account.isActive && 'bg-muted/20')}>
                      <TableCell>
                        <div className="flex items-center gap-3">
                          <span
                            className={cn(
                              'grid size-9 shrink-0 place-items-center rounded-full text-xs font-bold',
                              account.isActive ? 'bg-primary/10 text-primary' : 'bg-muted text-muted-foreground',
                            )}
                          >
                            {initials(account.fullName)}
                          </span>
                          <div className="min-w-0">
                            <p className="flex items-center gap-2 truncate text-sm font-semibold text-foreground">
                              {account.fullName}
                              {account.id === currentUser?.id ? (
                                <span className="rounded-full bg-primary/10 px-1.5 py-0.5 text-[10px] font-semibold text-primary">You</span>
                              ) : null}
                            </p>
                            <p className="truncate text-xs text-muted-foreground">{account.email}</p>
                          </div>
                        </div>
                      </TableCell>
                      <TableCell>
                        <RoleBadge role={account.role} />
                      </TableCell>
                      <TableCell className="whitespace-nowrap text-sm text-muted-foreground">{account.departmentName ?? '—'}</TableCell>
                      <TableCell className="whitespace-nowrap text-sm text-muted-foreground">{account.phoneNumber ?? '—'}</TableCell>
                      <TableCell>
                        <ActiveBadge active={account.isActive} />
                      </TableCell>
                      <TableCell className="whitespace-nowrap text-sm text-muted-foreground">{formatDate(account.createdAt)}</TableCell>
                      <TableCell className="text-right">
                        <Button variant="outline" size="sm" onClick={() => setDialogMode({ type: 'edit', user: account })}>
                          <Pencil /> Edit
                        </Button>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </TableWrap>
          </Card>

          <Pagination
            page={data.page}
            totalPages={data.totalPages}
            totalCount={data.totalCount}
            pageSize={data.pageSize}
            itemLabel="users"
            onPageChange={(nextPage) => updateParams({ page: nextPage <= 1 ? null : String(nextPage) })}
          />
        </>
      ) : null}

      {dialogMode ? (
        <UserFormDialog
          mode={dialogMode}
          departments={departments}
          onOpenChange={(open) => {
            if (!open) setDialogMode(null);
          }}
          onSaved={handleSaved}
        />
      ) : null}
    </div>
  );
}
