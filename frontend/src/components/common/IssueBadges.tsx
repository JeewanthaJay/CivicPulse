import { Badge } from '@/components/ui/badge';
import type { IssuePriority, IssueStatus, Role } from '@/lib/types';
import { cn, PRIORITY_META, ROLE_LABELS, ROLE_META, STATUS_META } from '@/lib/utils';

export function StatusBadge({ status, className }: { status: IssueStatus; className?: string }) {
  const meta = STATUS_META[status];
  return (
    <span
      className={cn(
        'inline-flex w-fit shrink-0 items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-xs font-medium whitespace-nowrap',
        meta.badge,
        className,
      )}
    >
      <span className={cn('size-1.5 rounded-full', meta.dot)} aria-hidden="true" />
      {meta.label}
    </span>
  );
}

export function PriorityBadge({ priority, className }: { priority: IssuePriority; className?: string }) {
  const meta = PRIORITY_META[priority];
  return (
    <span
      className={cn(
        'inline-flex w-fit shrink-0 items-center gap-1 rounded-full border px-2 py-0.5 text-[11px] font-semibold whitespace-nowrap',
        meta.badge,
        className,
      )}
      title={`${meta.label} priority`}
    >
      <span className={cn('size-1.5 rounded-full', meta.dot)} aria-hidden="true" />
      {meta.label}
    </span>
  );
}

export function RoleBadge({ role, className }: { role: Role | string; className?: string }) {
  const known = role in ROLE_META ? (role as Role) : undefined;
  return (
    <Badge className={cn('rounded-full font-medium', known ? ROLE_META[known].badge : 'border-border bg-muted', className)}>
      {known ? ROLE_LABELS[known] : role}
    </Badge>
  );
}

export function ActiveBadge({ active }: { active: boolean }) {
  return (
    <Badge className={cn('rounded-full border', active ? 'border-emerald-200 bg-emerald-50 text-emerald-800' : 'border-slate-200 bg-slate-100 text-slate-600')}>
      <span className={cn('size-1.5 rounded-full', active ? 'bg-emerald-500' : 'bg-slate-400')} aria-hidden="true" />
      {active ? 'Active' : 'Inactive'}
    </Badge>
  );
}
