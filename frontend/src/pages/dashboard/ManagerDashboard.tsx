import { Link } from 'react-router-dom';
import { BarChart3, CheckCircle2, ClipboardList, Hourglass, Inbox, RefreshCw, Timer } from 'lucide-react';
import { BarList, TrendChart } from '@/components/common/Charts';
import { IssueListItem } from '@/components/common/IssueListItem';
import { PageHeader } from '@/components/common/PageHeader';
import { ErrorState } from '@/components/common/States';
import { StatCard } from '@/components/common/StatCard';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useLoad } from '@/hooks/useLoad';
import { dashboardApi } from '@/lib/endpoints';
import { formatHours, initials } from '@/lib/utils';
import { DashboardSkeleton } from './DashboardParts';

export function ManagerDashboard() {
  const { data, loading, error, reload } = useLoad(dashboardApi.manager, { refreshOnNotification: true });

  const workload = data ? [...data.staffWorkload].sort((a, b) => b.activeCount - a.activeCount || b.resolvedCount - a.resolvedCount) : [];

  return (
    <div>
      <PageHeader
        title={data?.departmentName ? `${data.departmentName} overview` : 'Department overview'}
        description="Triage incoming reports, balance work across your team and keep an eye on resolution times."
        actions={
          <>
            <Button asChild variant="outline">
              <Link to="/analytics">
                <BarChart3 /> Analytics
              </Link>
            </Button>
            <Button asChild>
              <Link to="/assignments">
                <ClipboardList /> Assignments
              </Link>
            </Button>
          </>
        }
      />

      {error ? <ErrorState message={error} onRetry={reload} className="mb-5" /> : null}

      {loading && !data ? (
        <DashboardSkeleton stats={6} />
      ) : data ? (
        <div className="space-y-5">
          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
            <StatCard label="Assigned issues" value={data.assignedIssues} icon={ClipboardList} tone="primary" hint="All reports allocated to your department" />
            <StatCard label="Resolved" value={data.completedIssues} icon={CheckCircle2} tone="success" hint="Marked as resolved by your department" />
            <StatCard label="Outstanding" value={data.outstandingIssues} icon={Hourglass} tone="warning" hint="Reports still open — not resolved or rejected" />
            <StatCard
              label="Awaiting triage"
              value={data.unassignedTriageCount}
              icon={Inbox}
              tone={data.unassignedTriageCount > 0 ? 'info' : 'neutral'}
              hint="Unassigned reports waiting for review or assignment"
            />
            <StatCard
              label="Reopened"
              value={data.reopenedCount}
              icon={RefreshCw}
              tone={data.reopenedCount > 0 ? 'danger' : 'neutral'}
              hint="Reports residents say are not fixed yet"
            />
            <StatCard
              label="Avg. resolution time"
              value={formatHours(data.averageResolutionHours)}
              icon={Timer}
              tone="violet"
              hint="From report to resolution for your department"
            />
          </div>

          <div className="grid gap-5 xl:grid-cols-3">
            <Card className="xl:col-span-2">
              <CardHeader>
                <CardTitle>Reported vs resolved</CardTitle>
                <CardDescription>Monthly trend for your department over the last 12 months.</CardDescription>
              </CardHeader>
              <CardContent>
                <TrendChart data={data.monthlyTrend} />
              </CardContent>
            </Card>

            <Card>
              <CardHeader className="flex-row items-center justify-between gap-3">
                <div>
                  <CardTitle>Staff workload</CardTitle>
                  <CardDescription>Active and resolved issues per staff member.</CardDescription>
                </div>
              </CardHeader>
              <CardContent>
                {workload.length === 0 ? (
                  <p className="rounded-xl border border-dashed px-4 py-8 text-center text-sm text-muted-foreground">
                    No staff members are assigned to your department yet.
                  </p>
                ) : (
                  <ul className="space-y-3">
                    {workload.map((member) => (
                      <li key={member.staffId} className="flex items-center gap-3">
                        <span className="grid size-9 shrink-0 place-items-center rounded-full bg-primary/10 text-xs font-bold text-primary">
                          {initials(member.fullName)}
                        </span>
                        <div className="min-w-0 flex-1">
                          <p className="truncate text-sm font-medium text-foreground">{member.fullName}</p>
                          <p className="truncate text-xs text-muted-foreground">{member.email}</p>
                        </div>
                        <div className="flex shrink-0 flex-col items-end gap-1">
                          <Badge variant={member.activeCount > 0 ? 'info' : 'muted'}>{member.activeCount} active</Badge>
                          <span className="text-[11px] text-muted-foreground">{member.resolvedCount} resolved</span>
                        </div>
                      </li>
                    ))}
                  </ul>
                )}
                <Button asChild variant="outline" size="sm" className="mt-4 w-full">
                  <Link to="/staff">View staff details</Link>
                </Button>
              </CardContent>
            </Card>
          </div>

          <div className="grid gap-5 xl:grid-cols-3">
            <Card className="xl:col-span-2">
              <CardHeader className="flex-row items-center justify-between gap-3">
                <div>
                  <CardTitle>Recent issues in your department</CardTitle>
                  <CardDescription>The newest reports and their current status.</CardDescription>
                </div>
                <Button asChild variant="ghost" size="sm">
                  <Link to="/issues">View all</Link>
                </Button>
              </CardHeader>
              <CardContent>
                {data.recentIssues.length === 0 ? (
                  <p className="rounded-xl border border-dashed px-6 py-10 text-center text-sm text-muted-foreground">
                    No reports have been submitted for your department yet.
                  </p>
                ) : (
                  <div className="space-y-3">
                    {data.recentIssues.map((issue) => (
                      <IssueListItem key={issue.id} issue={issue} showReporter />
                    ))}
                  </div>
                )}
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle>Issues by category</CardTitle>
                <CardDescription>Where reports in your department come from.</CardDescription>
              </CardHeader>
              <CardContent>
                <BarList
                  items={data.issuesByCategory.map((entry) => ({ label: entry.categoryName, value: entry.count }))}
                  emptyLabel="No categorised issues yet."
                />
              </CardContent>
            </Card>
          </div>
        </div>
      ) : null}
    </div>
  );
}
