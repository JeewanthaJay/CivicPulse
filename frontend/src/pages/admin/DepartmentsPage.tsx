import { useMemo, useState, type FormEvent } from 'react';
import { Building2, Pencil, PlusCircle, RefreshCw, UserRound } from 'lucide-react';
import { toast } from 'sonner';
import { ActiveBadge } from '@/components/common/IssueBadges';
import { PageHeader } from '@/components/common/PageHeader';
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
import { FormField, Input, Textarea } from '@/components/ui/input';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow, TableWrap } from '@/components/ui/table';
import { useLoad } from '@/hooks/useLoad';
import { errorMessage, isApiError } from '@/lib/api';
import { adminApi } from '@/lib/endpoints';
import type { Department } from '@/lib/types';
import { cn, formatNumber } from '@/lib/utils';

const CODE_PATTERN = /^[A-Za-z0-9_-]+$/;
const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

type DepartmentDialogMode = { type: 'create' } | { type: 'edit'; department: Department };

interface DepartmentFieldErrors {
  name?: string;
  code?: string;
  description?: string;
  contactEmail?: string;
  contactPhone?: string;
}

function DepartmentFormDialog({
  mode,
  onOpenChange,
  onSaved,
}: {
  mode: DepartmentDialogMode;
  onOpenChange: (open: boolean) => void;
  onSaved: () => void;
}) {
  const editing = mode.type === 'edit' ? mode.department : null;

  const [name, setName] = useState(editing?.name ?? '');
  const [code, setCode] = useState(editing?.code ?? '');
  const [description, setDescription] = useState(editing?.description ?? '');
  const [contactEmail, setContactEmail] = useState(editing?.contactEmail ?? '');
  const [contactPhone, setContactPhone] = useState(editing?.contactPhone ?? '');
  const [isActive, setIsActive] = useState(editing?.isActive ?? true);
  const [errors, setErrors] = useState<DepartmentFieldErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const clearError = (field: keyof DepartmentFieldErrors) => setErrors((current) => ({ ...current, [field]: undefined }));

  const validate = (): DepartmentFieldErrors => {
    const next: DepartmentFieldErrors = {};
    const trimmedName = name.trim();
    const trimmedCode = code.trim();
    const trimmedEmail = contactEmail.trim();
    const trimmedPhone = contactPhone.trim();

    if (trimmedName.length < 2 || trimmedName.length > 120) next.name = 'The department name must be between 2 and 120 characters.';
    if (trimmedCode.length < 2 || trimmedCode.length > 12) next.code = 'The code must be between 2 and 12 characters.';
    else if (!CODE_PATTERN.test(trimmedCode)) next.code = 'The code may only contain letters, digits, hyphens and underscores.';
    if (description.trim().length > 500) next.description = 'The description cannot exceed 500 characters.';
    if (trimmedEmail && (trimmedEmail.length > 256 || !EMAIL_PATTERN.test(trimmedEmail))) next.contactEmail = 'Enter a valid contact email address.';
    if (trimmedPhone.length > 30) next.contactPhone = 'The contact phone cannot exceed 30 characters.';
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

    const payload = {
      name: name.trim(),
      code: code.trim().toUpperCase(),
      description: description.trim() || null,
      contactEmail: contactEmail.trim() || null,
      contactPhone: contactPhone.trim() || null,
    };

    setSaving(true);
    try {
      if (editing) {
        const saved = await adminApi.updateDepartment(editing.id, { ...payload, isActive });
        toast.success('Department updated.', { description: `${saved.name} was saved.` });
      } else {
        const saved = await adminApi.createDepartment(payload);
        toast.success('Department created.', { description: `${saved.name} (${saved.code}) is now available for assignments.` });
      }
      onSaved();
      onOpenChange(false);
    } catch (caught) {
      if (isApiError(caught) && caught.errors) {
        const mapped: DepartmentFieldErrors = {
          name: caught.fieldError('name'),
          code: caught.fieldError('code'),
          description: caught.fieldError('description'),
          contactEmail: caught.fieldError('contactEmail'),
          contactPhone: caught.fieldError('contactPhone'),
        };
        if (Object.values(mapped).some(Boolean)) {
          setErrors(mapped);
          setFormError('Please correct the highlighted fields.');
          return;
        }
      }
      setFormError(errorMessage(caught, 'Unable to save this department right now. Please try again.'));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open onOpenChange={(open) => (!saving ? onOpenChange(open) : undefined)}>
      <DialogContent className="max-w-xl">
        <DialogHeader>
          <DialogTitle>{editing ? 'Edit department' : 'Add department'}</DialogTitle>
          <DialogDescription>
            {editing
              ? 'Update how this department appears to staff and managers. Deactivating it hides it from new assignments while keeping its history.'
              : 'Departments receive approved reports and are staffed by field teams and a department manager.'}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4" noValidate>
          {formError ? <Alert variant="danger">{formError}</Alert> : null}

          <div className="grid gap-4 sm:grid-cols-[minmax(0,1fr)_180px]">
            <FormField label="Name" htmlFor="department-name" required error={errors.name}>
              <Input
                id="department-name"
                maxLength={120}
                placeholder="e.g. Roads & Drainage"
                value={name}
                disabled={saving}
                onChange={(event) => {
                  setName(event.target.value);
                  clearError('name');
                }}
                aria-invalid={Boolean(errors.name)}
              />
            </FormField>
            <FormField label="Code" htmlFor="department-code" required error={errors.code} hint="Short unique code, shown in filters.">
              <Input
                id="department-code"
                maxLength={12}
                placeholder="ROADS"
                className="font-mono uppercase"
                value={code}
                disabled={saving}
                onChange={(event) => {
                  setCode(event.target.value.toUpperCase());
                  clearError('code');
                }}
                aria-invalid={Boolean(errors.code)}
              />
            </FormField>
          </div>

          <FormField label="Description" htmlFor="department-description" error={errors.description} hint="Optional. What this department is responsible for.">
            <Textarea
              id="department-description"
              rows={3}
              maxLength={500}
              value={description}
              disabled={saving}
              onChange={(event) => {
                setDescription(event.target.value);
                clearError('description');
              }}
              aria-invalid={Boolean(errors.description)}
            />
            <p className="text-right text-[11px] text-muted-foreground">{description.length}/500 characters</p>
          </FormField>

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Contact email" htmlFor="department-email" error={errors.contactEmail} hint="Optional.">
              <Input
                id="department-email"
                type="email"
                placeholder="roads@city.gov"
                value={contactEmail}
                disabled={saving}
                onChange={(event) => {
                  setContactEmail(event.target.value);
                  clearError('contactEmail');
                }}
                aria-invalid={Boolean(errors.contactEmail)}
              />
            </FormField>
            <FormField label="Contact phone" htmlFor="department-phone" error={errors.contactPhone} hint="Optional.">
              <Input
                id="department-phone"
                type="tel"
                placeholder="+94 11 234 5678"
                value={contactPhone}
                disabled={saving}
                onChange={(event) => {
                  setContactPhone(event.target.value);
                  clearError('contactPhone');
                }}
                aria-invalid={Boolean(errors.contactPhone)}
              />
            </FormField>
          </div>

          {editing ? (
            <div className="rounded-xl border bg-muted/30 px-4 py-3">
              <div className="flex items-start justify-between gap-4">
                <div>
                  <label htmlFor="department-active-toggle" className="text-sm font-medium text-foreground">
                    Department active
                  </label>
                  <p className="mt-0.5 text-xs leading-relaxed text-muted-foreground">
                    {isActive
                      ? 'Managers can assign issues to staff in this department.'
                      : 'Inactive departments are hidden from lookups and cannot receive new assignments. Existing issues and history are kept.'}
                  </p>
                </div>
                <Toggle id="department-active-toggle" checked={isActive} onCheckedChange={setIsActive} disabled={saving} aria-label="Department active" />
              </div>
            </div>
          ) : null}

          <DialogFooter>
            <Button variant="outline" onClick={() => onOpenChange(false)} disabled={saving}>
              Cancel
            </Button>
            <Button type="submit" loading={saving}>
              {saving ? 'Saving…' : editing ? 'Save changes' : 'Create department'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

export function DepartmentsPage() {
  const { data, loading, error, reload } = useLoad(adminApi.departments, { refreshOnNotification: true });
  const [dialogMode, setDialogMode] = useState<DepartmentDialogMode | null>(null);

  const departments = useMemo(() => data ?? [], [data]);
  const activeCount = departments.filter((department) => department.isActive).length;
  const staffCount = departments.reduce((sum, department) => sum + department.staffCount, 0);

  return (
    <div>
      <PageHeader
        title="Departments"
        description="The city departments that receive, own and resolve community reports."
        actions={
          <>
            <Button variant="outline" onClick={reload} disabled={loading}>
              <RefreshCw className={loading ? 'animate-spin' : undefined} /> Refresh
            </Button>
            <Button onClick={() => setDialogMode({ type: 'create' })}>
              <PlusCircle /> Add department
            </Button>
          </>
        }
      />

      {error && !data ? (
        <ErrorState message={error} onRetry={reload} />
      ) : loading && !data ? (
        <ListSkeleton rows={5} />
      ) : data && departments.length === 0 ? (
        <EmptyState
          icon={Building2}
          title="No departments yet"
          description="Create a department so approved reports can be assigned to a team."
          action={
            <Button onClick={() => setDialogMode({ type: 'create' })}>
              <PlusCircle /> Add department
            </Button>
          }
        />
      ) : data ? (
        <>
          {error ? <p className="mb-3 text-sm font-medium text-destructive">{error}</p> : null}

          <div className="mb-4 flex flex-wrap items-center gap-x-5 gap-y-1 text-xs text-muted-foreground">
            <span>
              <span className="font-semibold text-foreground">{departments.length}</span> {departments.length === 1 ? 'department' : 'departments'}
            </span>
            <span>
              <span className="font-semibold text-foreground">{activeCount}</span> active
            </span>
            <span>
              <span className="font-semibold text-foreground">{formatNumber(staffCount)}</span> active staff assigned
            </span>
          </div>

          <Card className={cn('overflow-hidden transition-opacity', loading && 'opacity-60')} aria-busy={loading}>
            <TableWrap>
              <Table className="min-w-[860px]">
                <TableHeader>
                  <TableRow>
                    <TableHead>Department</TableHead>
                    <TableHead>Description</TableHead>
                    <TableHead>Contact</TableHead>
                    <TableHead className="text-right">Active staff</TableHead>
                    <TableHead>Status</TableHead>
                    <TableHead className="text-right">Actions</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {departments.map((department) => (
                    <TableRow key={department.id} className={cn(!department.isActive && 'bg-muted/20')}>
                      <TableCell>
                        <div className="flex items-center gap-3">
                          <span className="grid size-9 shrink-0 place-items-center rounded-xl bg-primary/10 text-primary">
                            <Building2 className="size-4" aria-hidden="true" />
                          </span>
                          <div className="min-w-0">
                            <p className="truncate text-sm font-semibold text-foreground">{department.name}</p>
                            <p className="font-mono text-[11px] font-medium text-muted-foreground">{department.code}</p>
                          </div>
                        </div>
                      </TableCell>
                      <TableCell className="max-w-[300px]">
                        {department.description ? (
                          <span className="line-clamp-2 text-xs leading-relaxed text-muted-foreground" title={department.description}>
                            {department.description}
                          </span>
                        ) : (
                          <span className="text-xs text-muted-foreground/60">—</span>
                        )}
                      </TableCell>
                      <TableCell>
                        {department.contactEmail || department.contactPhone ? (
                          <div className="space-y-0.5 text-xs text-muted-foreground">
                            {department.contactEmail ? <p className="truncate">{department.contactEmail}</p> : null}
                            {department.contactPhone ? <p>{department.contactPhone}</p> : null}
                          </div>
                        ) : (
                          <span className="text-xs text-muted-foreground/60">—</span>
                        )}
                      </TableCell>
                      <TableCell className="text-right">
                        <span className="inline-flex items-center gap-1.5 text-sm font-semibold text-foreground tabular-nums">
                          <UserRound className="size-3.5 text-muted-foreground" aria-hidden="true" />
                          {department.staffCount}
                        </span>
                      </TableCell>
                      <TableCell>
                        <ActiveBadge active={department.isActive} />
                      </TableCell>
                      <TableCell className="text-right">
                        <Button variant="outline" size="sm" onClick={() => setDialogMode({ type: 'edit', department })}>
                          <Pencil /> Edit
                        </Button>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </TableWrap>
          </Card>
        </>
      ) : null}

      {dialogMode ? (
        <DepartmentFormDialog
          mode={dialogMode}
          onOpenChange={(open) => {
            if (!open) setDialogMode(null);
          }}
          onSaved={reload}
        />
      ) : null}
    </div>
  );
}
