import { useEffect, useMemo, useState, type FormEvent } from 'react';
import { Info } from 'lucide-react';
import { toast } from 'sonner';
import { Alert } from '@/components/ui/feedback';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { FormField, Input, Select, Textarea } from '@/components/ui/input';
import { useAuth } from '@/contexts/AuthContext';
import { errorMessage, isApiError } from '@/lib/api';
import { assignmentsApi, lookupsApi } from '@/lib/endpoints';
import type { Assignment, AssignmentCandidate, Department } from '@/lib/types';

export type AssignmentDialogTarget =
  | {
      mode: 'create';
      /** Issue being assigned (used by the create endpoint and shown in the dialog header). */
      issueId: string;
      issueReference: string;
      issueTitle: string;
      /** Pre-selected department (for admins; defaults to the issue's current department when it has one). */
      departmentId?: string | null;
      departmentName?: string | null;
    }
  | {
      mode: 'update';
      assignment: Assignment;
    };

export interface AssignmentDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  target: AssignmentDialogTarget;
  /** Called after the server accepted the change. */
  onSaved: (assignment: Assignment) => void;
}

const REMARKS_MAX_LENGTH = 1000;

function staffOptionLabel(candidate: AssignmentCandidate): string {
  const load = candidate.isActive
    ? `${candidate.activeAssignments} active ${candidate.activeAssignments === 1 ? 'assignment' : 'assignments'}`
    : 'inactive account';
  return `${candidate.fullName} — ${load}`;
}

/**
 * Create or update an issue assignment. Managers are pinned to their own department; admins choose any active
 * department first. Staff lists are loaded per department, including inactive accounts (clearly labelled),
 * because the API refuses to assign new work to them.
 */
export function AssignmentDialog({ open, onOpenChange, target, onSaved }: AssignmentDialogProps) {
  const { user } = useAuth();
  const isAdmin = user?.role === 'Admin';
  const isUpdate = target.mode === 'update';

  const initialDepartmentId = isUpdate
    ? target.assignment.departmentId
    : user?.role === 'DepartmentManager'
      ? (user.departmentId ?? '')
      : (target.departmentId ?? '');
  const initialAssignedToId = isUpdate ? target.assignment.assignedToId : '';

  const targetKey = isUpdate
    ? `update:${target.assignment.id}`
    : `create:${target.issueId}:${initialDepartmentId}`;

  const [departments, setDepartments] = useState<Department[]>([]);
  const [departmentsLoading, setDepartmentsLoading] = useState(false);
  const [departmentId, setDepartmentId] = useState(initialDepartmentId);
  const [assignedToId, setAssignedToId] = useState(initialAssignedToId);
  const [remarks, setRemarks] = useState(isUpdate ? target.assignment.remarks : '');

  const [candidates, setCandidates] = useState<AssignmentCandidate[]>([]);
  const [staffLoading, setStaffLoading] = useState(false);
  const [staffError, setStaffError] = useState<string | null>(null);

  const [fieldErrors, setFieldErrors] = useState<{ departmentId?: string; assignedToId?: string; remarks?: string }>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const issueReference = isUpdate ? target.assignment.issueReference : target.issueReference;
  const issueTitle = isUpdate ? target.assignment.issueTitle : target.issueTitle;
  const currentDepartmentName = isUpdate ? target.assignment.departmentName : (target.mode === 'create' ? target.departmentName : undefined);
  const currentAssigneeName = isUpdate ? target.assignment.assignedToName : undefined;

  // Reset the form every time the dialog opens for a (possibly different) target.
  useEffect(() => {
    if (!open) return;
    setDepartmentId(initialDepartmentId);
    setAssignedToId(initialAssignedToId);
    setRemarks(isUpdate ? target.assignment.remarks : '');
    setFieldErrors({});
    setFormError(null);
    setCandidates([]);
    setStaffError(null);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, targetKey]);

  // Admins pick from active departments; managers are fixed to their own department.
  useEffect(() => {
    if (!open || !isAdmin) return;
    let cancelled = false;
    setDepartmentsLoading(true);
    lookupsApi
      .departments()
      .then((result) => {
        if (!cancelled) setDepartments(result.filter((department) => department.isActive));
      })
      .catch((caught: unknown) => {
        if (!cancelled) setFormError(errorMessage(caught, 'Unable to load departments right now.'));
      })
      .finally(() => {
        if (!cancelled) setDepartmentsLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [open, isAdmin]);

  // Load eligible staff for the selected department (managers: the server scopes the list to their department).
  const departmentKey = isAdmin ? departmentId : '__own__';
  useEffect(() => {
    if (!open) return;
    if (!isAdmin && user?.role !== 'DepartmentManager') return;
    if (isAdmin && !departmentId) {
      setCandidates([]);
      setStaffError(null);
      return;
    }

    let cancelled = false;
    setStaffLoading(true);
    setStaffError(null);
    assignmentsApi
      .staff(isAdmin ? departmentId : undefined)
      .then((result) => {
        if (!cancelled) setCandidates(result);
      })
      .catch((caught: unknown) => {
        if (!cancelled) {
          setCandidates([]);
          setStaffError(errorMessage(caught, 'Unable to load staff members for this department.'));
        }
      })
      .finally(() => {
        if (!cancelled) setStaffLoading(false);
      });

    return () => {
      cancelled = true;
    };
  }, [open, isAdmin, departmentId, departmentKey, user?.role]);

  const activeCandidates = useMemo(() => candidates.filter((candidate) => candidate.isActive), [candidates]);
  const inactiveCount = candidates.length - activeCandidates.length;

  // If the currently saved assignee is not part of the returned list (role changed, other department, ...),
  // keep an option for them so the select shows the true current value instead of silently picking the first staff member.
  const staffOptions = useMemo(() => {
    if (!assignedToId || candidates.some((candidate) => candidate.id === assignedToId)) return candidates;
    const fallback: AssignmentCandidate = {
      id: assignedToId,
      fullName: currentAssigneeName ?? 'Current assignee',
      email: '',
      departmentId: departmentId || null,
      departmentName: null,
      isActive: true,
      activeAssignments: 0,
    };
    return [fallback, ...candidates];
  }, [assignedToId, candidates, currentAssigneeName, departmentId]);

  const missingCurrentDepartment =
    isAdmin && Boolean(departmentId) && !departmentsLoading && departments.length > 0 && !departments.some((department) => department.id === departmentId);

  const clearFieldError = (field: keyof typeof fieldErrors) => setFieldErrors((current) => ({ ...current, [field]: undefined }));

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const nextErrors: typeof fieldErrors = {};
    if (!departmentId) nextErrors.departmentId = 'Select the department that will carry out the work.';
    if (!assignedToId) nextErrors.assignedToId = 'Select the staff member who will handle this issue.';
    if (remarks.trim().length > REMARKS_MAX_LENGTH) nextErrors.remarks = `Remarks cannot exceed ${REMARKS_MAX_LENGTH} characters.`;

    setFieldErrors(nextErrors);
    setFormError(null);
    if (Object.values(nextErrors).some(Boolean)) return;

    const trimmedRemarks = remarks.trim();
    setSaving(true);
    try {
      let saved: Assignment;
      if (isUpdate) {
        saved = await assignmentsApi.update(target.assignment.id, {
          departmentId,
          assignedToId,
          remarks: trimmedRemarks || null,
        });
        toast.success('Assignment updated.', {
          description: target.assignment.assignedToId === saved.assignedToId && target.assignment.departmentId === saved.departmentId
            ? `Remarks for ${saved.issueReference} were saved.`
            : `${saved.issueReference} is now assigned to ${saved.assignedToName}.`,
        });
      } else {
        saved = await assignmentsApi.create({
          issueId: target.issueId,
          departmentId,
          assignedToId,
          remarks: trimmedRemarks || null,
        });
        toast.success(`${saved.issueReference} assigned to ${saved.assignedToName}.`, {
          description: `${saved.departmentName} has been notified.`,
        });
      }
      onSaved(saved);
      onOpenChange(false);
    } catch (caught) {
      if (isApiError(caught) && caught.errors) {
        const mapped: typeof fieldErrors = {
          departmentId: caught.fieldError('departmentId'),
          assignedToId: caught.fieldError('assignedToId'),
          remarks: caught.fieldError('remarks'),
        };
        if (Object.values(mapped).some(Boolean)) {
          setFieldErrors(mapped);
          setFormError('Please correct the highlighted fields.');
          return;
        }
      }
      setFormError(errorMessage(caught, 'Unable to save the assignment right now. Please try again.'));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={(next) => (!saving ? onOpenChange(next) : undefined)}>
      <DialogContent className="max-w-lg">
        <DialogHeader>
          <DialogTitle>{isUpdate ? 'Edit assignment' : 'Assign issue'}</DialogTitle>
          <DialogDescription>
            <span className="font-mono text-xs font-semibold text-primary">{issueReference}</span> · {issueTitle}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4" noValidate>
          {formError ? <Alert variant="danger">{formError}</Alert> : null}

          {isAdmin ? (
            <FormField label="Department" htmlFor="assignment-department" required error={fieldErrors.departmentId} hint="Only active departments can receive new work.">
              <Select
                id="assignment-department"
                value={departmentId}
                disabled={departmentsLoading || saving}
                onChange={(event) => {
                  setDepartmentId(event.target.value);
                  setAssignedToId('');
                  clearFieldError('departmentId');
                  clearFieldError('assignedToId');
                }}
                aria-invalid={Boolean(fieldErrors.departmentId)}
              >
                <option value="">{departmentsLoading ? 'Loading departments…' : 'Select a department'}</option>
                {missingCurrentDepartment ? (
                  <option value={departmentId}>{currentDepartmentName ?? 'Current department'} (inactive)</option>
                ) : null}
                {departments.map((department) => (
                  <option key={department.id} value={department.id}>
                    {department.name}
                  </option>
                ))}
              </Select>
            </FormField>
          ) : (
            <FormField label="Department" htmlFor="assignment-department" hint="As a department manager you can only assign work inside your own department.">
              <Input id="assignment-department" value={user?.departmentName ?? 'Your department'} readOnly disabled />
            </FormField>
          )}

          <FormField
            label="Assign to"
            htmlFor="assignment-staff"
            required
            error={fieldErrors.assignedToId ?? staffError ?? undefined}
            hint={
              staffError
                ? undefined
                : candidates.length > 0
                  ? inactiveCount > 0
                    ? `${activeCandidates.length} active ${activeCandidates.length === 1 ? 'staff member' : 'staff members'}. Inactive accounts are listed but cannot receive new work.`
                    : 'Workload shows how many issues each person is currently handling.'
                  : undefined
            }
          >
            <Select
              id="assignment-staff"
              value={assignedToId}
              disabled={!departmentId || staffLoading || saving || Boolean(staffError)}
              onChange={(event) => {
                setAssignedToId(event.target.value);
                clearFieldError('assignedToId');
              }}
              aria-invalid={Boolean(fieldErrors.assignedToId || staffError)}
            >
              <option value="">
                {!departmentId
                  ? 'Select a department first'
                  : staffLoading
                    ? 'Loading staff…'
                    : staffOptions.length === 0
                      ? 'No staff members in this department'
                      : 'Select a staff member'}
              </option>
              {staffOptions.map((candidate) => (
                <option key={candidate.id} value={candidate.id}>
                  {staffOptionLabel(candidate)}
                </option>
              ))}
            </Select>
          </FormField>

          {staffError ? (
            <p className="flex items-start gap-2 text-xs text-muted-foreground">
              <Info className="mt-0.5 size-3.5 shrink-0" aria-hidden="true" />
              Staff could not be loaded. Close the dialog and try again, or check that the department has active staff members.
            </p>
          ) : null}

          <FormField
            label="Remarks"
            htmlFor="assignment-remarks"
            error={fieldErrors.remarks}
            hint="Optional. A short note for the assignee, for example access details or equipment needed."
          >
            <Textarea
              id="assignment-remarks"
              rows={3}
              maxLength={REMARKS_MAX_LENGTH}
              placeholder="e.g. Bring the long ladder — the street light is above the shop awning."
              value={remarks}
              disabled={saving}
              onChange={(event) => {
                setRemarks(event.target.value);
                clearFieldError('remarks');
              }}
              aria-invalid={Boolean(fieldErrors.remarks)}
            />
            <p className="text-right text-[11px] text-muted-foreground">
              {remarks.length}/{REMARKS_MAX_LENGTH}
            </p>
          </FormField>

          <DialogFooter>
            <Button variant="outline" onClick={() => onOpenChange(false)} disabled={saving}>
              Cancel
            </Button>
            <Button type="submit" loading={saving} disabled={staffLoading || Boolean(staffError) || !departmentId}>
              {saving ? 'Saving…' : isUpdate ? 'Save assignment' : 'Assign issue'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
