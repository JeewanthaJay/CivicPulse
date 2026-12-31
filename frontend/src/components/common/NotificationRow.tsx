import type { LucideIcon } from 'lucide-react';
import { CheckCircle2, MessageSquare, PlusCircle, RefreshCw, ShieldCheck, Wrench } from 'lucide-react';
import type { Notification, NotificationType } from '@/lib/types';
import { cn, formatRelative, NOTIFICATION_LABELS } from '@/lib/utils';

const TYPE_STYLES: Record<NotificationType, { icon: LucideIcon; className: string }> = {
  IssueSubmitted: { icon: PlusCircle, className: 'bg-sky-50 text-sky-600' },
  IssueStatusChanged: { icon: RefreshCw, className: 'bg-indigo-50 text-indigo-600' },
  IssueAssigned: { icon: Wrench, className: 'bg-violet-50 text-violet-600' },
  IssueComment: { icon: MessageSquare, className: 'bg-teal-50 text-teal-600' },
  IssueResolved: { icon: CheckCircle2, className: 'bg-emerald-50 text-emerald-600' },
  IssueReopened: { icon: RefreshCw, className: 'bg-orange-50 text-orange-600' },
  InternalNote: { icon: ShieldCheck, className: 'bg-amber-50 text-amber-700' },
};

export function NotificationIcon({ type, className }: { type: NotificationType; className?: string }) {
  const style = TYPE_STYLES[type] ?? TYPE_STYLES.IssueStatusChanged;
  const Icon = style.icon;
  return (
    <span className={cn('grid size-9 shrink-0 place-items-center rounded-xl', style.className, className)} aria-hidden="true">
      <Icon className="size-4" />
    </span>
  );
}

/**
 * One notification row. Renders as a button when `onActivate` is supplied (clicking marks it read and opens
 * the related issue).
 */
export function NotificationRow({ notification, onActivate }: { notification: Notification; onActivate?: () => void }) {
  const unread = !notification.isRead;
  const content = (
    <>
      <NotificationIcon type={notification.type} />
      <span className="min-w-0 flex-1 text-left">
        <span className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
          <span className={cn('text-sm leading-snug', unread ? 'font-semibold text-foreground' : 'font-medium text-foreground/90')}>
            {notification.title}
          </span>
          <span className="rounded-full bg-muted px-2 py-0.5 text-[10px] font-medium tracking-wide text-muted-foreground uppercase">
            {NOTIFICATION_LABELS[notification.type] ?? notification.type}
          </span>
        </span>
        <span className="mt-0.5 block text-sm leading-relaxed text-muted-foreground">{notification.message}</span>
        <span className="mt-1 block text-xs text-muted-foreground/80">{formatRelative(notification.createdAt)}</span>
      </span>
      {unread ? <span className="mt-1.5 size-2 shrink-0 rounded-full bg-primary" aria-label="Unread" /> : null}
    </>
  );

  const base = cn(
    'flex w-full items-start gap-3 rounded-xl border p-3.5 text-left transition-colors',
    unread ? 'border-primary/20 bg-primary/[0.035]' : 'border-transparent bg-card hover:bg-muted/50',
  );

  if (onActivate) {
    return (
      <button
        type="button"
        onClick={onActivate}
        className={cn(base, 'outline-none hover:border-primary/35 focus-visible:ring-2 focus-visible:ring-ring/60')}
      >
        {content}
      </button>
    );
  }

  return <div className={base}>{content}</div>;
}
