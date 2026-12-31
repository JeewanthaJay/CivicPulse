import { Link } from 'react-router-dom';
import { Clock, Image as ImageIcon, MapPin, MessageSquare, UserRound, Wrench } from 'lucide-react';
import { PriorityBadge, StatusBadge } from '@/components/common/IssueBadges';
import type { IssueSummary } from '@/lib/types';
import { formatRelative } from '@/lib/utils';

export function IssueListItem({
  issue,
  showReporter = false,
  href,
}: {
  issue: IssueSummary;
  showReporter?: boolean;
  href?: string;
}) {
  return (
    <Link
      to={href ?? `/issues/${issue.id}`}
      className="group block rounded-xl border bg-card p-4 shadow-card transition-all outline-none hover:-translate-y-0.5 hover:border-primary/35 hover:shadow-elevated focus-visible:ring-2 focus-visible:ring-ring/60"
    >
      <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-2">
        <div className="min-w-0 flex-1 basis-64">
          <div className="flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-muted-foreground">
            <span className="font-mono font-semibold tracking-tight text-primary">{issue.referenceNumber}</span>
            <span aria-hidden="true">·</span>
            <span>{issue.categoryName}</span>
            {issue.isResolutionConfirmed ? (
              <>
                <span aria-hidden="true">·</span>
                <span className="font-medium text-emerald-700">Resolution confirmed</span>
              </>
            ) : null}
          </div>
          <h3 className="mt-1 line-clamp-2 text-[15px] font-semibold leading-snug text-foreground transition-colors group-hover:text-primary">
            {issue.title}
          </h3>
        </div>
        <div className="flex shrink-0 flex-wrap items-center gap-1.5">
          <PriorityBadge priority={issue.priority} />
          <StatusBadge status={issue.status} />
        </div>
      </div>

      <div className="mt-3 flex flex-wrap items-center gap-x-4 gap-y-1.5 text-xs text-muted-foreground">
        <span className="inline-flex min-w-0 items-center gap-1.5">
          <MapPin className="size-3.5 shrink-0" aria-hidden="true" />
          <span className="truncate">{issue.address}</span>
        </span>
        {showReporter ? (
          <span className="inline-flex items-center gap-1.5">
            <UserRound className="size-3.5" aria-hidden="true" /> {issue.reporterName}
          </span>
        ) : null}
        {issue.assignedToName ? (
          <span className="inline-flex items-center gap-1.5">
            <Wrench className="size-3.5" aria-hidden="true" /> {issue.assignedToName}
            {issue.departmentName ? <span className="text-muted-foreground/70">· {issue.departmentName}</span> : null}
          </span>
        ) : null}
        <span className="inline-flex items-center gap-1.5">
          <Clock className="size-3.5" aria-hidden="true" /> {formatRelative(issue.createdAt)}
        </span>
        <span className="ml-auto inline-flex items-center gap-3">
          {issue.commentCount > 0 ? (
            <span className="inline-flex items-center gap-1" title={`${issue.commentCount} comments`}>
              <MessageSquare className="size-3.5" aria-hidden="true" /> {issue.commentCount}
            </span>
          ) : null}
          {issue.imageCount > 0 ? (
            <span className="inline-flex items-center gap-1" title={`${issue.imageCount} images`}>
              <ImageIcon className="size-3.5" aria-hidden="true" /> {issue.imageCount}
            </span>
          ) : null}
        </span>
      </div>
    </Link>
  );
}
