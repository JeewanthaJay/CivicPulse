import { useCallback, useEffect, useMemo, useRef, useState, type ChangeEvent, type FormEvent, type ReactNode } from 'react';
import { Link, useLocation, useParams } from 'react-router-dom';
import {
  CheckCircle2,
  Clock,
  ExternalLink,
  History as HistoryIcon,
  ImagePlus,
  Lock,
  MapPin,
  MessageSquare,
  Pencil,
  RotateCcw,
  Send,
  ShieldCheck,
  TriangleAlert,
  UserPlus,
  Wrench,
  X,
} from 'lucide-react';
import { toast } from 'sonner';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { PriorityBadge, RoleBadge, StatusBadge } from '@/components/common/IssueBadges';
import { PageHeader } from '@/components/common/PageHeader';
import { ErrorState } from '@/components/common/States';
import { AssignmentDialog, type AssignmentDialogTarget } from '@/components/issues/AssignmentDialog';
import { SinglePointMap } from '@/components/map/IssueMap';
import { Alert, Skeleton, Toggle } from '@/components/ui/feedback';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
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
import { useLoad } from '@/hooks/useLoad';
import { useRealtimeRefresh } from '@/hooks/useRealtimeRefresh';
import { errorMessage, isApiError } from '@/lib/api';
import { issuesApi, lookupsApi } from '@/lib/endpoints';
import type {
  Category,
  DuplicateCandidate,
  IssueComment,
  IssueDetail,
  IssueHistory,
  IssueImage,
  IssuePriority,
  IssueStatus,
} from '@/lib/types';
import {
  cn,
  formatDateTime,
  formatFileSize,
  formatRelative,
  PRIORITIES,
  PRIORITY_META,
  STATUS_META,
} from '@/lib/utils';

const ALLOWED_IMAGE_TYPES = ['image/jpeg', 'image/png', 'image/webp'];
/** Absolute server-side hard cap per file (independent of the configurable per-issue image size setting). */
const HARD_MAX_IMAGE_BYTES = 20 * 1024 * 1024;
const COMMENT_MAX_LENGTH = 2000;
const REMARKS_MAX_LENGTH = 1000;

interface IssueLocationState {
  justCreated?: boolean;
  possibleDuplicates?: DuplicateCandidate[];
  uploadWarning?: string | null;
}

// ---------------------------------------------------------------------------
// Transition copy
// ---------------------------------------------------------------------------

const TRANSITION_ACTION: Record<IssueStatus, { label: string; dialogTitle: string; hint: string }> = {
  Submitted: { label: 'Reopen', dialogTitle: 'Move back to submitted', hint: 'Optional remarks for the audit trail.' },
  UnderReview: {
    label: 'Start review',
    dialogTitle: 'Start reviewing this report',
    hint: 'Optional remarks for the reporter and the audit trail.',
  },
  Approved: {
    label: 'Approve issue',
    dialogTitle: 'Approve this report',
    hint: 'Optional remarks. Approving makes the report ready to be assigned to a staff member.',
  },
  Assigned: { label: 'Assign', dialogTitle: 'Assign this issue', hint: 'Assignments are managed from the assignment dialog.' },
  InProgress: {
    label: 'Start work',
    dialogTitle: 'Start work on this issue',
    hint: 'Optional remarks. The reporter will be told that work has started.',
  },
  Resolved: {
    label: 'Mark as resolved',
    dialogTitle: 'Mark this issue as resolved',
    hint: 'Optional remarks describing the fix. The reporter will be asked to confirm the resolution and can reopen the issue if the problem persists.',
  },
  Rejected: {
    label: 'Reject',
    dialogTitle: 'Reject this report',
    hint: 'Explain why the report is not being accepted. Rejecting is final and cannot be undone.',
  },
  Reopened: {
    label: 'Reopen issue',
    dialogTitle: 'Reopen this issue',
    hint: 'Describe what is still wrong so the department knows what to check.',
  },
};

// ---------------------------------------------------------------------------
// Status change dialog
// ---------------------------------------------------------------------------

function StatusChangeDialog({
  issue,
  target,
  open,
  onOpenChange,
  onChanged,
}: {
  issue: IssueDetail;
  target: IssueStatus | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onChanged: (updated: IssueDetail) => void;
}) {
  const [remarks, setRemarks] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    if (open) {
      setRemarks('');
      setError(null);
    }
  }, [open, target]);

  if (!target) return null;
  const copy = TRANSITION_ACTION[target];
  const meta = STATUS_META[target];
  const isReject = target === 'Rejected';

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (remarks.trim().length > REMARKS_MAX_LENGTH) {
      setError(`Remarks cannot exceed ${REMARKS_MAX_LENGTH} characters.`);
      return;
    }
    setSaving(true);
    setError(null);
    try {
      const updated = await issuesApi.changeStatus(issue.id, target, remarks.trim() || undefined);
      toast.success(`${issue.referenceNumber} is now ${STATUS_META[target].label.toLowerCase()}.`);
      onChanged(updated);
      onOpenChange(false);
    } catch (caught) {
      setError(errorMessage(caught, 'Unable to change the status right now. Please try again.'));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={(next) => (!saving ? onOpenChange(next) : undefined)}>
      <DialogContent className="max-w-lg">
        <DialogHeader>
          <DialogTitle className="flex flex-wrap items-center gap-2">
            {copy.dialogTitle}
            <StatusBadge status={target} />
          </DialogTitle>
          <DialogDescription>{meta.description}</DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4" noValidate>
          {error ? <Alert variant={isReject ? 'warning' : 'danger'}>{error}</Alert> : null}

          <FormField label={isReject ? 'Reason (optional)' : 'Remarks (optional)'} htmlFor="status-remarks" hint={copy.hint}>
            <Textarea
              id="status-remarks"
              rows={4}
              maxLength={REMARKS_MAX_LENGTH}
              value={remarks}
              disabled={saving}
              placeholder={isReject ? 'e.g. This is private property, not a public road.' : 'Add a short note…'}
              onChange={(event) => setRemarks(event.target.value)}
            />
            <p className="text-right text-[11px] text-muted-foreground">
              {remarks.length}/{REMARKS_MAX_LENGTH}
            </p>
          </FormField>

          <DialogFooter>
            <Button variant="outline" onClick={() => onOpenChange(false)} disabled={saving}>
              Cancel
            </Button>
            <Button type="submit" variant={isReject ? 'destructive' : 'default'} loading={saving}>
              {saving ? 'Updating…' : copy.label}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

// ---------------------------------------------------------------------------
// Edit report dialog (reporter, while the report is still Submitted)
// ---------------------------------------------------------------------------

interface EditFieldErrors {
  title?: string;
  description?: string;
  categoryId?: string;
  priority?: string;
}

function EditReportDialog({
  issue,
  categories,
  open,
  onOpenChange,
  onSaved,
}: {
  issue: IssueDetail;
  categories: Category[];
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onSaved: (updated: IssueDetail) => void;
}) {
  const [title, setTitle] = useState(issue.title);
  const [description, setDescription] = useState(issue.description);
  const [categoryId, setCategoryId] = useState(issue.categoryId);
  const [priority, setPriority] = useState<IssuePriority>(issue.priority);
  const [errors, setErrors] = useState<EditFieldErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    if (!open) return;
    setTitle(issue.title);
    setDescription(issue.description);
    setCategoryId(issue.categoryId);
    setPriority(issue.priority);
    setErrors({});
    setFormError(null);
  }, [open, issue]);

  const activeCategories = useMemo(() => categories.filter((category) => category.isActive), [categories]);
  const categoryMissing = Boolean(categoryId) && !activeCategories.some((category) => category.id === categoryId);

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const next: EditFieldErrors = {};
    if (title.trim().length < 5 || title.trim().length > 150) next.title = 'The title must be between 5 and 150 characters.';
    if (description.trim().length < 20 || description.trim().length > 4000) next.description = 'The description must be between 20 and 4000 characters.';
    if (!categoryId) next.categoryId = 'Choose a category.';
    setErrors(next);
    setFormError(null);
    if (Object.values(next).some(Boolean)) return;

    setSaving(true);
    try {
      const updated = await issuesApi.update(issue.id, {
        title: title.trim(),
        description: description.trim(),
        categoryId,
        priority,
      });
      toast.success('Report updated.');
      onSaved(updated);
      onOpenChange(false);
    } catch (caught) {
      if (isApiError(caught) && caught.errors) {
        const mapped: EditFieldErrors = {
          title: caught.fieldError('title'),
          description: caught.fieldError('description'),
          categoryId: caught.fieldError('categoryId'),
          priority: caught.fieldError('priority'),
        };
        if (Object.values(mapped).some(Boolean)) {
          setErrors(mapped);
          setFormError('Please correct the highlighted fields.');
          return;
        }
      }
      setFormError(errorMessage(caught, 'Unable to update the report right now. Please try again.'));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={(next) => (!saving ? onOpenChange(next) : undefined)}>
      <DialogContent className="max-w-xl">
        <DialogHeader>
          <DialogTitle>Edit report</DialogTitle>
          <DialogDescription>
            You can correct this report while it is still waiting for review. Once a manager starts reviewing it, the details are locked.
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4" noValidate>
          {formError ? <Alert variant="danger">{formError}</Alert> : null}

          <FormField label="Title" htmlFor="edit-title" required error={errors.title}>
            <Input
              id="edit-title"
              maxLength={150}
              value={title}
              disabled={saving}
              onChange={(event) => {
                setTitle(event.target.value);
                setErrors((current) => ({ ...current, title: undefined }));
              }}
              aria-invalid={Boolean(errors.title)}
            />
          </FormField>

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Category" htmlFor="edit-category" required error={errors.categoryId}>
              <Select
                id="edit-category"
                value={categoryId}
                disabled={saving}
                onChange={(event) => {
                  setCategoryId(event.target.value);
                  setErrors((current) => ({ ...current, categoryId: undefined }));
                }}
                aria-invalid={Boolean(errors.categoryId)}
              >
                <option value="">Select a category</option>
                {categoryMissing ? <option value={categoryId}>{issue.categoryName} (inactive)</option> : null}
                {activeCategories.map((category) => (
                  <option key={category.id} value={category.id}>
                    {category.name}
                  </option>
                ))}
              </Select>
            </FormField>
            <FormField label="Priority" htmlFor="edit-priority" required error={errors.priority}>
              <Select
                id="edit-priority"
                value={priority}
                disabled={saving}
                onChange={(event) => setPriority(event.target.value as IssuePriority)}
              >
                {PRIORITIES.map((value) => (
                  <option key={value} value={value}>
                    {PRIORITY_META[value].label}
                  </option>
                ))}
              </Select>
            </FormField>
          </div>

          <FormField label="Description" htmlFor="edit-description" required error={errors.description}>
            <Textarea
              id="edit-description"
              rows={6}
              maxLength={4000}
              value={description}
              disabled={saving}
              onChange={(event) => {
                setDescription(event.target.value);
                setErrors((current) => ({ ...current, description: undefined }));
              }}
              aria-invalid={Boolean(errors.description)}
            />
            <p className="text-right text-[11px] text-muted-foreground">{description.length}/4000 characters</p>
          </FormField>

          <DialogFooter>
            <Button variant="outline" onClick={() => onOpenChange(false)} disabled={saving}>
              Cancel
            </Button>
            <Button type="submit" loading={saving}>
              {saving ? 'Saving…' : 'Save changes'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

// ---------------------------------------------------------------------------
// Small building blocks
// ---------------------------------------------------------------------------

function DetailRow({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex items-start justify-between gap-4 py-2.5">
      <dt className="shrink-0 text-xs font-medium tracking-wide text-muted-foreground uppercase">{label}</dt>
      <dd className="min-w-0 text-right text-sm text-foreground">{children}</dd>
    </div>
  );
}

function DetailSkeleton({ backTo }: { backTo: { to: string; label: string } }) {
  return (
    <div>
      <PageHeader backTo={backTo} title={<Skeleton className="h-8 w-80 max-w-full" />} description={<Skeleton className="mt-1 h-4 w-52" />} />
      <div className="grid gap-5 xl:grid-cols-[minmax(0,1fr)_360px]">
        <div className="space-y-5">
          <div className="rounded-xl border bg-card p-5 shadow-card">
            <Skeleton className="h-4 w-32" />
            <Skeleton className="mt-4 h-4 w-full" />
            <Skeleton className="mt-2 h-4 w-11/12" />
            <Skeleton className="mt-2 h-4 w-3/4" />
            <Skeleton className="mt-5 h-48 w-full" />
          </div>
          <div className="rounded-xl border bg-card p-5 shadow-card">
            <Skeleton className="h-4 w-28" />
            <Skeleton className="mt-4 h-20 w-full" />
            <Skeleton className="mt-3 h-20 w-full" />
          </div>
        </div>
        <div className="space-y-5">
          <div className="rounded-xl border bg-card p-5 shadow-card">
            <Skeleton className="h-4 w-24" />
            {Array.from({ length: 6 }).map((_, index) => (
              <Skeleton key={index} className="mt-3 h-4 w-full" />
            ))}
          </div>
          <Skeleton className="h-56 w-full rounded-xl" />
        </div>
      </div>
    </div>
  );
}

// ---------------------------------------------------------------------------
// Page
// ---------------------------------------------------------------------------

export function IssueDetailPage() {
  const { id } = useParams<{ id: string }>();
  const location = useLocation();
  const { user } = useAuth();

  const navState = (location.state ?? null) as IssueLocationState | null;
  const [bannerDismissed, setBannerDismissed] = useState(false);
  useEffect(() => {
    setBannerDismissed(false);
  }, [location.key]);

  const [issue, setIssue] = useState<IssueDetail | null>(null);
  const [comments, setComments] = useState<IssueComment[]>([]);
  const [history, setHistory] = useState<IssueHistory[]>([]);
  const [duplicates, setDuplicates] = useState<DuplicateCandidate[]>([]);
  const [loading, setLoading] = useState(true);
  const [notFound, setNotFound] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [secondaryError, setSecondaryError] = useState<string | null>(null);
  const [reloadToken, setReloadToken] = useState(0);
  const loadedIdRef = useRef<string | null>(null);

  const reload = useCallback(() => setReloadToken((token) => token + 1), []);
  useRealtimeRefresh(reload, id ?? null);

  useEffect(() => {
    if (!id) return;
    let cancelled = false;
    const switchingIssue = loadedIdRef.current !== id;

    if (switchingIssue) {
      setLoading(true);
      setLoadError(null);
      setNotFound(false);
      setIssue(null);
      setComments([]);
      setHistory([]);
      setDuplicates([]);
      setSecondaryError(null);
    }

    (async () => {
      try {
        const detail = await issuesApi.get(id);
        if (cancelled) return;
        loadedIdRef.current = id;
        setIssue(detail);
        setLoadError(null);
        setNotFound(false);
        setSecondaryError(null);

        const [commentsResult, historyResult, duplicatesResult] = await Promise.allSettled([
          issuesApi.comments(id),
          issuesApi.history(id),
          detail.permissions.canViewDuplicates ? issuesApi.duplicates(id) : Promise.resolve([] as DuplicateCandidate[]),
        ]);
        if (cancelled) return;
        if (commentsResult.status === 'fulfilled') setComments(commentsResult.value);
        if (historyResult.status === 'fulfilled') setHistory(historyResult.value);
        if (duplicatesResult.status === 'fulfilled') setDuplicates(duplicatesResult.value);
        if ([commentsResult, historyResult, duplicatesResult].some((result) => result.status === 'rejected')) {
          setSecondaryError('Some of the activity on this issue could not be loaded. Use refresh to try again.');
        }
      } catch (caught) {
        if (cancelled) return;
        if (isApiError(caught) && caught.status === 404) {
          loadedIdRef.current = null;
          setNotFound(true);
          setIssue(null);
          setLoadError(errorMessage(caught, 'This issue could not be found, or you do not have access to it.'));
        } else if (loadedIdRef.current === id) {
          setSecondaryError(errorMessage(caught, 'Unable to refresh this issue right now.'));
        } else {
          setLoadError(errorMessage(caught, 'Unable to load this issue right now.'));
        }
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [id, reloadToken]);

  // Categories are only needed by the edit dialog but loading them alongside keeps the dialog instant.
  const categoriesState = useLoad(lookupsApi.categories, { refreshOnNotification: false });

  // Dialog state ------------------------------------------------------------
  const [statusTarget, setStatusTarget] = useState<IssueStatus | null>(null);
  const [statusDialogOpen, setStatusDialogOpen] = useState(false);
  const [assignTarget, setAssignTarget] = useState<AssignmentDialogTarget | null>(null);
  const [editOpen, setEditOpen] = useState(false);
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [confirmError, setConfirmError] = useState<string | null>(null);
  const [lightbox, setLightbox] = useState<IssueImage | null>(null);

  // Comment composer --------------------------------------------------------
  const [commentBody, setCommentBody] = useState('');
  const [internalNote, setInternalNote] = useState(false);
  const [postingComment, setPostingComment] = useState(false);
  const [commentError, setCommentError] = useState<string | null>(null);

  // Image upload --------------------------------------------------------------
  const [uploading, setUploading] = useState(false);
  const fileInputRef = useRef<HTMLInputElement>(null);

  const sortedComments = useMemo(() => [...comments].sort((a, b) => a.createdAt.localeCompare(b.createdAt)), [comments]);
  const workflowTransitions = useMemo(
    () => (issue ? issue.allowedTransitions.filter((next) => next !== 'Assigned') : []),
    [issue],
  );

  const backTo = useMemo(() => {
    switch (user?.role) {
      case 'Citizen':
        return { to: '/my-reports', label: 'Back to my reports' };
      case 'Admin':
        return { to: '/issues', label: 'Back to all issues' };
      case 'DepartmentManager':
        return { to: '/issues', label: 'Back to department issues' };
      default:
        return { to: '/issues', label: 'Back to assigned issues' };
    }
  }, [user?.role]);

  const openStatusDialog = (next: IssueStatus) => {
    setStatusTarget(next);
    setStatusDialogOpen(true);
  };

  const handleChanged = (updated: IssueDetail) => {
    setIssue(updated);
    reload();
  };

  const handleConfirmResolution = async () => {
    if (!issue) return;
    setConfirming(true);
    setConfirmError(null);
    try {
      const updated = await issuesApi.confirmResolution(issue.id);
      setIssue(updated);
      toast.success('Thanks for confirming — the issue is now closed on your side.');
      setConfirmOpen(false);
      reload();
    } catch (caught) {
      setConfirmError(errorMessage(caught, 'Unable to confirm the resolution right now. Please try again.'));
    } finally {
      setConfirming(false);
    }
  };

  const submitComment = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!issue) return;
    const body = commentBody.trim();
    if (!body) {
      setCommentError('Write a comment before posting.');
      return;
    }
    if (body.length > COMMENT_MAX_LENGTH) {
      setCommentError(`Comments cannot exceed ${COMMENT_MAX_LENGTH} characters.`);
      return;
    }
    const asInternal = issue.permissions.canViewInternalNotes && internalNote;

    setPostingComment(true);
    setCommentError(null);
    try {
      const created = await issuesApi.addComment(issue.id, body, asInternal);
      setComments((current) => [...current, created]);
      setCommentBody('');
      setInternalNote(false);
      toast.success(created.isInternal ? 'Internal note added.' : 'Comment posted.');
    } catch (caught) {
      setCommentError(errorMessage(caught, 'Unable to post your comment right now.'));
    } finally {
      setPostingComment(false);
    }
  };

  const handleImageSelection = async (event: ChangeEvent<HTMLInputElement>) => {
    const fileList = event.target.files;
    event.target.value = '';
    if (!issue || !fileList || fileList.length === 0) return;

    const files = Array.from(fileList);
    const unsupported = files.find((file) => !ALLOWED_IMAGE_TYPES.includes(file.type));
    if (unsupported) {
      toast.error(`"${unsupported.name}" is not supported`, { description: 'Upload JPEG, PNG or WebP images.' });
      return;
    }
    const tooLarge = files.find((file) => file.size > HARD_MAX_IMAGE_BYTES);
    if (tooLarge) {
      toast.error(`"${tooLarge.name}" is too large`, { description: 'Each image must be 20 MB or smaller.' });
      return;
    }

    setUploading(true);
    try {
      const updated = await issuesApi.uploadImages(issue.id, files);
      setIssue(updated);
      toast.success(files.length === 1 ? 'Photo added.' : `${files.length} photos added.`);
      reload();
    } catch (caught) {
      toast.error('Photos could not be uploaded', {
        description: errorMessage(caught, 'Check the file types and sizes, then try again.'),
      });
    } finally {
      setUploading(false);
    }
  };

  if (loading && !issue) {
    return <DetailSkeleton backTo={backTo} />;
  }

  if (!issue) {
    return (
      <div>
        <PageHeader backTo={backTo} title={notFound ? 'Issue not found' : 'Issue'} />
        <ErrorState
          message={loadError ?? 'This issue could not be found.'}
          onRetry={notFound ? undefined : reload}
        />
        <div className="mt-5 flex justify-center">
          <Button asChild variant="outline">
            <Link to={backTo.to}>{backTo.label}</Link>
          </Button>
        </div>
      </div>
    );
  }

  const { permissions } = issue;
  const showCreatedBanner = Boolean(navState?.justCreated) && !bannerDismissed;
  const createdDuplicates = navState?.possibleDuplicates ?? [];

  return (
    <div>
      <PageHeader
        backTo={backTo}
        title={
          <span className="flex flex-col gap-1.5">
            <span className="font-mono text-xs font-semibold tracking-wide text-primary">{issue.referenceNumber}</span>
            <span>{issue.title}</span>
          </span>
        }
        description={
          <span className="flex flex-wrap items-center gap-x-4 gap-y-1.5">
            <span className="inline-flex items-center gap-1.5">
              <Clock className="size-3.5" aria-hidden="true" /> Reported {formatRelative(issue.createdAt)} by {issue.reporterName}
            </span>
          </span>
        }
        actions={
          <>
            {permissions.canEdit ? (
              <Button variant="outline" onClick={() => setEditOpen(true)}>
                <Pencil /> Edit report
              </Button>
            ) : null}
            {permissions.canConfirmResolution ? (
              <Button
                variant="success"
                onClick={() => {
                  setConfirmError(null);
                  setConfirmOpen(true);
                }}
              >
                <CheckCircle2 /> Confirm resolution
              </Button>
            ) : null}
            {permissions.canAssign ? (
              <Button
                onClick={() =>
                  setAssignTarget({
                    mode: 'create',
                    issueId: issue.id,
                    issueReference: issue.referenceNumber,
                    issueTitle: issue.title,
                    departmentId: issue.departmentId,
                    departmentName: issue.departmentName,
                  })
                }
              >
                <UserPlus /> {issue.assignedToId ? 'Reassign' : 'Assign staff'}
              </Button>
            ) : null}
            {workflowTransitions.map((next, index) => {
              const isReject = next === 'Rejected';
              const isReopen = next === 'Reopened';
              const isPrimary = !isReject && !isReopen && !permissions.canAssign && !permissions.canConfirmResolution && index === 0;
              return (
                <Button
                  key={next}
                  variant={isPrimary ? 'default' : 'outline'}
                  className={cn((isReject || isReopen) && 'border-destructive/30 text-destructive hover:bg-red-50 hover:text-destructive')}
                  onClick={() => openStatusDialog(next)}
                >
                  {isReopen ? <RotateCcw /> : isReject ? <X /> : null}
                  {TRANSITION_ACTION[next].label}
                </Button>
              );
            })}
          </>
        }
      />

      {/* Status strip ------------------------------------------------------- */}
      <div className="mb-5 flex flex-col gap-3 rounded-xl border bg-card px-4 py-3.5 shadow-card sm:flex-row sm:items-center sm:justify-between">
        <div className="flex flex-wrap items-center gap-2">
          <StatusBadge status={issue.status} />
          <PriorityBadge priority={issue.priority} />
          {permissions.isReporter ? <span className="text-xs font-medium text-muted-foreground">You reported this</span> : null}
          {permissions.isAssignedStaff ? <span className="text-xs font-medium text-muted-foreground">Assigned to you</span> : null}
        </div>
        <p className="text-xs leading-relaxed text-muted-foreground sm:max-w-md sm:text-right">{STATUS_META[issue.status].description}</p>
      </div>

      {showCreatedBanner ? (
        <Alert
          variant="success"
          title="Report submitted"
          className="mb-5"
          action={
            <button
              type="button"
              onClick={() => setBannerDismissed(true)}
              className="-mt-0.5 -mr-1 grid size-7 place-items-center rounded-md text-emerald-800/70 transition-colors hover:bg-emerald-100 hover:text-emerald-900"
              aria-label="Dismiss"
            >
              <X className="size-4" />
            </button>
          }
        >
          <p>
            Your report <span className="font-mono font-semibold">{issue.referenceNumber}</span> was saved and the responsible department has been notified. We will keep you updated at every step.
          </p>
          {createdDuplicates.length > 0 ? (
            <div className="mt-2">
              <p className="font-medium">We found {createdDuplicates.length} similar {createdDuplicates.length === 1 ? 'report' : 'reports'} nearby:</p>
              <ul className="mt-1 space-y-1">
                {createdDuplicates.map((candidate) => (
                  <li key={candidate.issueId} className="flex flex-wrap items-center gap-x-2">
                    <Link to={`/issues/${candidate.issueId}`} className="font-mono text-xs font-semibold underline underline-offset-2">
                      {candidate.referenceNumber}
                    </Link>
                    <span className="text-xs">{candidate.title}</span>
                    <span className="text-xs opacity-75">({Math.round(candidate.distanceMeters)} m away)</span>
                  </li>
                ))}
              </ul>
            </div>
          ) : null}
        </Alert>
      ) : null}

      {navState?.uploadWarning ? (
        <Alert variant="warning" title="Your report was saved, but the photos could not be uploaded" className="mb-5">
          {navState.uploadWarning} You can add the photos again below.
        </Alert>
      ) : null}

      {secondaryError ? (
        <Alert
          variant="warning"
          className="mb-5"
          action={
            <Button variant="ghost" size="sm" onClick={reload}>
              Refresh
            </Button>
          }
        >
          {secondaryError}
        </Alert>
      ) : null}

      <div className="grid gap-5 xl:grid-cols-[minmax(0,1fr)_360px]">
        {/* Main column ------------------------------------------------------ */}
        <div className="min-w-0 space-y-5">
          {/* Description & photos */}
          <Card>
            <CardHeader>
              <CardTitle>Description</CardTitle>
            </CardHeader>
            <CardContent className="space-y-5">
              <p className="text-sm leading-relaxed whitespace-pre-line text-foreground">{issue.description}</p>

              <div>
                <div className="mb-2.5 flex flex-wrap items-center justify-between gap-2">
                  <h4 className="flex items-center gap-2 text-sm font-semibold text-foreground">
                    Photos
                    <span className="rounded-full bg-muted px-2 py-0.5 text-[11px] font-medium text-muted-foreground">{issue.images.length}</span>
                  </h4>
                  {permissions.canUploadImages ? (
                    <>
                      <Button variant="outline" size="sm" onClick={() => fileInputRef.current?.click()} loading={uploading}>
                        {!uploading ? <ImagePlus /> : null}
                        {uploading ? 'Uploading…' : 'Add photos'}
                      </Button>
                      <input
                        ref={fileInputRef}
                        type="file"
                        accept={ALLOWED_IMAGE_TYPES.join(',')}
                        multiple
                        className="sr-only"
                        onChange={(event) => void handleImageSelection(event)}
                      />
                    </>
                  ) : null}
                </div>

                {issue.images.length === 0 ? (
                  <p className="rounded-xl border border-dashed bg-muted/20 px-4 py-6 text-center text-sm text-muted-foreground">
                    {permissions.canUploadImages
                      ? 'No photos yet. A picture helps the crew see what needs fixing — add JPEG, PNG or WebP images.'
                      : 'No photos were attached to this report.'}
                  </p>
                ) : (
                  <ul className="grid grid-cols-2 gap-3 sm:grid-cols-3">
                    {issue.images.map((image) => (
                      <li key={image.id}>
                        <button
                          type="button"
                          onClick={() => setLightbox(image)}
                          className="group block w-full overflow-hidden rounded-xl border bg-muted outline-none focus-visible:ring-2 focus-visible:ring-ring/60"
                          aria-label={`View photo ${image.originalFileName}`}
                        >
                          <img
                            src={image.url}
                            alt={image.originalFileName}
                            loading="lazy"
                            className="aspect-[4/3] w-full object-cover transition-transform duration-300 group-hover:scale-[1.03]"
                          />
                        </button>
                      </li>
                    ))}
                  </ul>
                )}
              </div>
            </CardContent>
          </Card>

          {/* Comments */}
          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2">
                <MessageSquare className="size-4 text-primary" /> Comments
                <span className="rounded-full bg-muted px-2 py-0.5 text-[11px] font-medium text-muted-foreground">{sortedComments.length}</span>
              </CardTitle>
              <CardDescription>
                {permissions.canViewInternalNotes
                  ? 'Updates visible to everyone involved, plus internal notes that only staff and managers can read.'
                  : 'Follow the conversation with the team handling your report.'}
              </CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
              {sortedComments.length === 0 ? (
                <p className="rounded-xl border border-dashed bg-muted/20 px-4 py-6 text-center text-sm text-muted-foreground">
                  No comments yet.{permissions.canComment ? ' Be the first to add an update.' : ''}
                </p>
              ) : (
                <ul className="space-y-3">
                  {sortedComments.map((comment) => (
                    <li
                      key={comment.id}
                      className={cn(
                        'rounded-xl border p-4',
                        comment.isInternal ? 'border-amber-200 bg-amber-50/60' : 'bg-background',
                      )}
                    >
                      <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
                        <div className="flex flex-wrap items-center gap-2">
                          <span className="text-sm font-semibold text-foreground">{comment.authorName}</span>
                          <RoleBadge role={comment.authorRole} />
                          {comment.isInternal ? (
                            <span className="inline-flex items-center gap-1 rounded-full border border-amber-200 bg-amber-100 px-2 py-0.5 text-[11px] font-medium text-amber-900">
                              <Lock className="size-3" aria-hidden="true" /> Internal note
                            </span>
                          ) : null}
                        </div>
                        <span className="text-xs text-muted-foreground" title={formatDateTime(comment.createdAt)}>
                          {formatRelative(comment.createdAt)}
                        </span>
                      </div>
                      <p className="mt-2 text-sm leading-relaxed break-words whitespace-pre-line text-foreground">{comment.body}</p>
                    </li>
                  ))}
                </ul>
              )}

              {permissions.canComment ? (
                <form onSubmit={submitComment} className="space-y-3 rounded-xl border bg-muted/20 p-4" noValidate>
                  <FormField label="Add a comment" htmlFor="new-comment">
                    <Textarea
                      id="new-comment"
                      rows={3}
                      maxLength={COMMENT_MAX_LENGTH}
                      placeholder="Share an update or ask a question…"
                      value={commentBody}
                      disabled={postingComment}
                      onChange={(event) => {
                        setCommentBody(event.target.value);
                        setCommentError(null);
                      }}
                      aria-invalid={Boolean(commentError)}
                    />
                  </FormField>

                  {permissions.canViewInternalNotes ? (
                    <div className="flex items-start justify-between gap-3 rounded-lg border border-amber-200/80 bg-amber-50/60 px-3 py-2.5">
                      <div className="flex items-start gap-2">
                        <ShieldCheck className="mt-0.5 size-4 shrink-0 text-amber-700" aria-hidden="true" />
                        <div>
                          <label htmlFor="internal-note-toggle" className="text-sm font-medium text-foreground">
                            Internal note
                          </label>
                          <p className="text-xs leading-relaxed text-muted-foreground">Only staff, managers and administrators can see internal notes. The reporter will not be notified.</p>
                        </div>
                      </div>
                      <Toggle id="internal-note-toggle" checked={internalNote} onCheckedChange={setInternalNote} disabled={postingComment} aria-label="Post as an internal note" />
                    </div>
                  ) : null}

                  {commentError ? <p className="text-xs font-medium text-destructive">{commentError}</p> : null}

                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <span className="text-[11px] text-muted-foreground">
                      {commentBody.length}/{COMMENT_MAX_LENGTH}
                    </span>
                    <Button type="submit" size="sm" loading={postingComment}>
                      {!postingComment ? <Send /> : null}
                      {internalNote && permissions.canViewInternalNotes ? 'Add internal note' : 'Post comment'}
                    </Button>
                  </div>
                </form>
              ) : (
                <p className="text-xs text-muted-foreground">You do not have permission to comment on this issue.</p>
              )}
            </CardContent>
          </Card>

          {/* Status history */}
          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2">
                <HistoryIcon className="size-4 text-primary" /> History
              </CardTitle>
              <CardDescription>Every status change on this report, oldest first.</CardDescription>
            </CardHeader>
            <CardContent>
              {history.length === 0 ? (
                <p className="text-sm text-muted-foreground">No history has been recorded yet.</p>
              ) : (
                <ol className="relative space-y-5 border-l border-border pl-5">
                  {history.map((entry) => (
                    <li key={entry.id} className="relative">
                      <span className="absolute top-1.5 -left-[26px] size-2.5 rounded-full border-2 border-card bg-primary" aria-hidden="true" />
                      <div className="flex flex-wrap items-center gap-2">
                        {entry.fromStatus ? (
                          <>
                            <StatusBadge status={entry.fromStatus} />
                            <span className="text-xs text-muted-foreground" aria-hidden="true">
                              →
                            </span>
                          </>
                        ) : null}
                        <StatusBadge status={entry.toStatus} />
                      </div>
                      <p className="mt-1.5 text-xs text-muted-foreground">
                        <span className="font-medium text-foreground">{entry.changedByName}</span> · {formatDateTime(entry.changedAt)}
                      </p>
                      {entry.remarks ? (
                        <p className="mt-1.5 rounded-lg bg-muted/50 px-3 py-2 text-sm leading-relaxed whitespace-pre-line text-foreground">{entry.remarks}</p>
                      ) : null}
                    </li>
                  ))}
                </ol>
              )}
            </CardContent>
          </Card>
        </div>

        {/* Side column ------------------------------------------------------ */}
        <div className="min-w-0 space-y-5">
          <Card>
            <CardHeader>
              <CardTitle>Details</CardTitle>
            </CardHeader>
            <CardContent className="pt-0">
              <dl className="divide-y">
                <DetailRow label="Status">
                  <StatusBadge status={issue.status} />
                </DetailRow>
                <DetailRow label="Priority">
                  <PriorityBadge priority={issue.priority} />
                </DetailRow>
                <DetailRow label="Category">{issue.categoryName}</DetailRow>
                <DetailRow label="Department">
                  {issue.departmentName ? (
                    issue.departmentName
                  ) : (
                    <span className="text-muted-foreground">Not assigned yet</span>
                  )}
                </DetailRow>
                <DetailRow label="Assigned to">
                  {issue.assignedToName ? (
                    <span className="inline-flex items-center gap-1.5">
                      <Wrench className="size-3.5 text-muted-foreground" aria-hidden="true" /> {issue.assignedToName}
                    </span>
                  ) : (
                    <span className="text-muted-foreground">Nobody yet</span>
                  )}
                </DetailRow>
                <DetailRow label="Reported by">{issue.reporterName}</DetailRow>
                <DetailRow label="Reported">{formatDateTime(issue.createdAt)}</DetailRow>
                <DetailRow label="Last update">{formatDateTime(issue.updatedAt)}</DetailRow>
                {issue.resolvedAt ? (
                  <DetailRow label="Resolved">
                    {formatDateTime(issue.resolvedAt)}
                    {issue.resolutionConfirmedAt ? (
                      <span className="mt-1 flex items-center justify-end gap-1 text-xs font-medium text-emerald-700">
                        <CheckCircle2 className="size-3.5" aria-hidden="true" /> Confirmed {formatRelative(issue.resolutionConfirmedAt)}
                      </span>
                    ) : (
                      <span className="mt-1 block text-xs text-muted-foreground">Awaiting reporter confirmation</span>
                    )}
                  </DetailRow>
                ) : null}
                {issue.rejectedAt ? <DetailRow label="Rejected">{formatDateTime(issue.rejectedAt)}</DetailRow> : null}
              </dl>
            </CardContent>
          </Card>

          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2">
                <MapPin className="size-4 text-primary" /> Location
              </CardTitle>
            </CardHeader>
            <CardContent className="space-y-3">
              <p className="text-sm leading-relaxed text-foreground">{issue.address}</p>
              <SinglePointMap latitude={issue.latitude} longitude={issue.longitude} />
              <p className="font-mono text-[11px] text-muted-foreground">
                {issue.latitude.toFixed(5)}, {issue.longitude.toFixed(5)}
              </p>
            </CardContent>
          </Card>

          {permissions.canViewDuplicates ? (
            <Card>
              <CardHeader>
                <CardTitle className="flex items-center gap-2">
                  <TriangleAlert className="size-4 text-primary" /> Similar reports nearby
                </CardTitle>
                <CardDescription>Possible duplicates found by location, category, wording and time. They are never merged automatically.</CardDescription>
              </CardHeader>
              <CardContent>
                {duplicates.length === 0 ? (
                  <p className="text-sm text-muted-foreground">No similar reports were found nearby.</p>
                ) : (
                  <ul className="space-y-2.5">
                    {duplicates.map((candidate) => (
                      <li key={candidate.issueId} className="rounded-xl border bg-background/60 p-3">
                        <div className="flex items-center justify-between gap-2">
                          <span className="font-mono text-[11px] font-semibold text-primary">{candidate.referenceNumber}</span>
                          <StatusBadge status={candidate.status} />
                        </div>
                        <p className="mt-1 text-sm font-medium leading-snug text-foreground">{candidate.title}</p>
                        <p className="mt-0.5 text-xs text-muted-foreground">{candidate.address}</p>
                        <div className="mt-2 flex flex-wrap items-center justify-between gap-2 text-[11px] text-muted-foreground">
                          <span>
                            {Math.round(candidate.distanceMeters)} m away · {Math.round(candidate.similarityScore * 100)}% similar
                          </span>
                          <Link to={`/issues/${candidate.issueId}`} className="inline-flex items-center gap-1 font-semibold text-primary hover:underline">
                            View report <ExternalLink className="size-3" />
                          </Link>
                        </div>
                      </li>
                    ))}
                  </ul>
                )}
              </CardContent>
            </Card>
          ) : null}
        </div>
      </div>

      {/* Dialogs -------------------------------------------------------------- */}
      <StatusChangeDialog
        issue={issue}
        target={statusTarget}
        open={statusDialogOpen}
        onOpenChange={(next) => {
          setStatusDialogOpen(next);
          if (!next) setStatusTarget(null);
        }}
        onChanged={handleChanged}
      />

      {assignTarget ? (
        <AssignmentDialog
          open
          target={assignTarget}
          onOpenChange={(next) => {
            if (!next) setAssignTarget(null);
          }}
          onSaved={() => {
            setAssignTarget(null);
            reload();
          }}
        />
      ) : null}

      {permissions.canEdit ? (
        <EditReportDialog
          issue={issue}
          categories={categoriesState.data ?? []}
          open={editOpen}
          onOpenChange={setEditOpen}
          onSaved={handleChanged}
        />
      ) : null}

      <ConfirmDialog
        open={confirmOpen}
        onOpenChange={(next) => (!confirming ? setConfirmOpen(next) : undefined)}
        title="Confirm the fix"
        description="Let us know the problem has been resolved. This records your confirmation on the report for the department."
        confirmLabel={confirming ? 'Confirming…' : "Yes, it's fixed"}
        cancelLabel="Not yet"
        variant="success"
        loading={confirming}
        onConfirm={handleConfirmResolution}
      >
        {confirmError ? <Alert variant="danger">{confirmError}</Alert> : null}
      </ConfirmDialog>

      <Dialog open={lightbox !== null} onOpenChange={(next) => (!next ? setLightbox(null) : undefined)}>
        <DialogContent className="max-w-3xl p-3 sm:p-4">
          {lightbox ? (
            <>
              <DialogHeader className="px-1 pt-1">
                <DialogTitle className="truncate pr-8 text-sm">{lightbox.originalFileName}</DialogTitle>
                <DialogDescription className="text-xs">
                  {formatFileSize(lightbox.sizeBytes)} · Uploaded {formatDateTime(lightbox.createdAt)}
                </DialogDescription>
              </DialogHeader>
              <div className="overflow-hidden rounded-lg bg-slate-950">
                <img src={lightbox.url} alt={lightbox.originalFileName} className="mx-auto max-h-[70dvh] w-auto object-contain" />
              </div>
              <div className="flex justify-end px-1 pb-1">
                <Button asChild variant="outline" size="sm">
                  <a href={lightbox.url} target="_blank" rel="noreferrer">
                    Open original <ExternalLink />
                  </a>
                </Button>
              </div>
            </>
          ) : null}
        </DialogContent>
      </Dialog>
    </div>
  );
}
