import { clsx, type ClassValue } from 'clsx';
import { twMerge } from 'tailwind-merge';
import type { IssuePriority, IssueStatus, NotificationType, Role } from './types';

export function cn(...inputs: ClassValue[]): string {
  return twMerge(clsx(inputs));
}

// ---------------------------------------------------------------------------
// Dates, numbers and text
// ---------------------------------------------------------------------------

const dateTimeFormatter = new Intl.DateTimeFormat('en-GB', {
  day: '2-digit',
  month: 'short',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  hour12: false,
});

const dateFormatter = new Intl.DateTimeFormat('en-GB', {
  day: '2-digit',
  month: 'short',
  year: 'numeric',
});

function toDate(value: string | Date): Date {
  return value instanceof Date ? value : new Date(value);
}

export function formatDateTime(value?: string | Date | null): string {
  if (!value) return '—';
  const date = toDate(value);
  return Number.isNaN(date.getTime()) ? '—' : dateTimeFormatter.format(date);
}

export function formatDate(value?: string | Date | null): string {
  if (!value) return '—';
  const date = toDate(value);
  return Number.isNaN(date.getTime()) ? '—' : dateFormatter.format(date);
}

/** "just now", "5 min ago", "3 h ago", "2 days ago", otherwise an absolute date. */
export function formatRelative(value?: string | Date | null): string {
  if (!value) return '—';
  const date = toDate(value);
  if (Number.isNaN(date.getTime())) return '—';
  const seconds = Math.round((Date.now() - date.getTime()) / 1000);
  if (seconds < 45) return 'just now';
  const minutes = Math.round(seconds / 60);
  if (minutes < 60) return `${minutes} min ago`;
  const hours = Math.round(minutes / 60);
  if (hours < 24) return `${hours} h ago`;
  const days = Math.round(hours / 24);
  if (days < 7) return `${days} ${days === 1 ? 'day' : 'days'} ago`;
  return formatDate(date);
}

/** Formats a duration expressed in hours for dashboards. */
export function formatHours(hours?: number | null): string {
  if (hours === null || hours === undefined || Number.isNaN(hours)) return '—';
  if (hours < 1) return `${Math.max(1, Math.round(hours * 60))} min`;
  if (hours < 24) return `${hours.toFixed(1)} h`;
  const days = hours / 24;
  return `${days.toFixed(days < 10 ? 1 : 0)} days`;
}

export function formatFileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export function formatNumber(value: number): string {
  return new Intl.NumberFormat('en-US').format(value);
}

export function formatPercent(ratio: number, fractionDigits = 0): string {
  const percent = Math.max(0, Math.min(1, ratio)) * 100;
  return `${percent.toFixed(fractionDigits)}%`;
}

export function initials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return '?';
  if (parts.length === 1) return parts[0]!.slice(0, 2).toUpperCase();
  return `${parts[0]![0]}${parts[parts.length - 1]![0]}`.toUpperCase();
}

/** Converts a yyyy-MM-dd value from a date input into the start/end instant of that day in UTC. */
export function startOfDayParam(value: string): string | undefined {
  return value ? `${value}T00:00:00.000Z` : undefined;
}

export function endOfDayParam(value: string): string | undefined {
  return value ? `${value}T23:59:59.999Z` : undefined;
}

/** Today's date as yyyy-MM-dd in local time (for date input defaults). */
export function todayInputValue(offsetDays = 0): string {
  const date = new Date();
  date.setDate(date.getDate() + offsetDays);
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

// ---------------------------------------------------------------------------
// Domain presentation metadata
// ---------------------------------------------------------------------------

export interface StatusMeta {
  label: string;
  description: string;
  badge: string;
  dot: string;
  hex: string;
}

export const STATUS_META: Record<IssueStatus, StatusMeta> = {
  Submitted: {
    label: 'Submitted',
    description: 'Reported and waiting to be reviewed by the responsible team.',
    badge: 'bg-slate-100 text-slate-700 border-slate-200',
    dot: 'bg-slate-500',
    hex: '#64748b',
  },
  UnderReview: {
    label: 'Under review',
    description: 'A manager is checking the report and deciding whether to approve it.',
    badge: 'bg-amber-50 text-amber-800 border-amber-200',
    dot: 'bg-amber-500',
    hex: '#f59e0b',
  },
  Approved: {
    label: 'Approved',
    description: 'Approved for repair and waiting to be assigned to a staff member.',
    badge: 'bg-sky-50 text-sky-800 border-sky-200',
    dot: 'bg-sky-500',
    hex: '#0ea5e9',
  },
  Assigned: {
    label: 'Assigned',
    description: 'Allocated to a department and staff member.',
    badge: 'bg-indigo-50 text-indigo-800 border-indigo-200',
    dot: 'bg-indigo-500',
    hex: '#6366f1',
  },
  InProgress: {
    label: 'In progress',
    description: 'The assigned team is actively working on the fix.',
    badge: 'bg-blue-50 text-blue-800 border-blue-200',
    dot: 'bg-blue-500',
    hex: '#3b82f6',
  },
  Resolved: {
    label: 'Resolved',
    description: 'Work is complete. Waiting for the reporter to confirm the fix.',
    badge: 'bg-emerald-50 text-emerald-800 border-emerald-200',
    dot: 'bg-emerald-500',
    hex: '#10b981',
  },
  Rejected: {
    label: 'Rejected',
    description: 'The report was not accepted. This state is final.',
    badge: 'bg-rose-50 text-rose-800 border-rose-200',
    dot: 'bg-rose-500',
    hex: '#f43f5e',
  },
  Reopened: {
    label: 'Reopened',
    description: 'The reporter reported that the problem is not fixed yet.',
    badge: 'bg-orange-50 text-orange-800 border-orange-200',
    dot: 'bg-orange-500',
    hex: '#f97316',
  },
};

export const STATUS_ORDER: IssueStatus[] = [
  'Submitted',
  'UnderReview',
  'Approved',
  'Assigned',
  'InProgress',
  'Resolved',
  'Reopened',
  'Rejected',
];

export interface PriorityMeta {
  label: string;
  badge: string;
  dot: string;
  hex: string;
}

export const PRIORITY_META: Record<IssuePriority, PriorityMeta> = {
  Low: { label: 'Low', badge: 'bg-slate-100 text-slate-700 border-slate-200', dot: 'bg-slate-400', hex: '#94a3b8' },
  Medium: { label: 'Medium', badge: 'bg-sky-50 text-sky-700 border-sky-200', dot: 'bg-sky-500', hex: '#0ea5e9' },
  High: { label: 'High', badge: 'bg-amber-50 text-amber-800 border-amber-200', dot: 'bg-amber-500', hex: '#f59e0b' },
  Critical: { label: 'Critical', badge: 'bg-red-50 text-red-800 border-red-200', dot: 'bg-red-600', hex: '#dc2626' },
};

export const PRIORITIES: IssuePriority[] = ['Low', 'Medium', 'High', 'Critical'];

export const ROLE_LABELS: Record<Role, string> = {
  Citizen: 'Citizen',
  Staff: 'Staff',
  DepartmentManager: 'Department Manager',
  Admin: 'Administrator',
};

export const ROLE_META: Record<Role, { badge: string }> = {
  Citizen: { badge: 'bg-slate-100 text-slate-700 border-slate-200' },
  Staff: { badge: 'bg-teal-50 text-teal-800 border-teal-200' },
  DepartmentManager: { badge: 'bg-violet-50 text-violet-800 border-violet-200' },
  Admin: { badge: 'bg-indigo-50 text-indigo-900 border-indigo-200' },
};

export const ROLES: Role[] = ['Citizen', 'Staff', 'DepartmentManager', 'Admin'];

export const NOTIFICATION_LABELS: Record<NotificationType, string> = {
  IssueSubmitted: 'New report',
  IssueStatusChanged: 'Status update',
  IssueAssigned: 'Assignment',
  IssueComment: 'New comment',
  IssueResolved: 'Resolved',
  IssueReopened: 'Reopened',
  InternalNote: 'Internal note',
};

/** Formats an audit action such as "issue.status_changed" as "Issue · status changed". */
export function formatAuditAction(action: string): string {
  const [entity, ...rest] = action.split('.');
  const label = rest.join('.').replaceAll('_', ' ');
  return label ? `${entity} · ${label}` : action;
}

export const MONTH_NAMES = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

export function monthLabel(year: number, month: number): string {
  return `${MONTH_NAMES[Math.min(11, Math.max(0, month - 1))]} ${String(year).slice(-2)}`;
}

/** Role home route: all roles start at the shared dashboard, which renders the role-specific view. */
export function roleHome(_role: Role): string {
  return '/dashboard';
}
