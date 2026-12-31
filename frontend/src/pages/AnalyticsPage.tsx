import { useCallback, useMemo } from 'react';
import { CheckCircle2, ClipboardList, Hourglass, RefreshCw, Timer } from 'lucide-react';
import { BarList, TrendChart } from '@/components/common/Charts';
import { PageHeader } from '@/components/common/PageHeader';
import { ErrorState } from '@/components/common/States';
import { StatCard } from '@/components/common/StatCard';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useLoad } from '@/hooks/useLoad';
import { dashboardApi } from '@/lib/endpoints';
import { formatHours, formatNumber, formatPercent } from '@/lib/utils';
import { DashboardSkeleton } from './dashboard/DashboardParts';

/**
 * Department analytics for managers. Every number and chart is calculated live by the API from the department's
 * issues — nothing on this page is hardcoded or sampled.
 */
export function AnalyticsPage() {
  const { data, loading, error, reload } = useLoad(dashboardApi.manager, { refreshOnNotification: true });
  const refresh = useCallback(() => reload(), [reload]);

  const workload = useMemo(
    () => (data ? [...data.staffWorkload].sort((a, b) => b.activeCount - a.activeCount || b.resolvedCount - a.resolvedCount || a.fullName.localeCompare(b.fullName)) : []),
    [data],
  );

  const trendTotals = useMemo(() => {
    const trend = data?.monthlyTrend ?? [];
    return {
      reported: trend.reduce((sum, entry) => sum + entry.reported, 0),
      resolved: trend.reduce((sum, entry) => sum + entry.resolved, 0),
    };
  }, [data]);

  const resolutionShare = data && data.assignedIssues > 0 ? Math.min(1, Math.max(0, data.completedIssues / data.assignedIssues)) : 0;

  return (
    <div>
      <PageHeader
        title="Department analytics"
        description={
          data?.departmentName
            ? `Live performance metrics for ${data.departmentName}: resolution rate, turnaround time, demand by category and team workload.`
            : 'Live performance metrics for your department: resolution rate, turnaround time, demand by category and team workload.'
        }
        actions={
          <Button variant="outline" onClick={reload} disabled={loading}>
            <RefreshCw className={loading ? 'animate-spin' : undefined} /> Refresh
          </Button>
        }
      />

      {error && !data ? (
        <ErrorState message={error} onRetry={refresh} />
      ) : loading && !data ? (
        <DashboardSkeleton />
      ) : data ? (
        <div className="space-y-5">
          {error ? <p className="text-sm font-medium text-destructive">{error}</p> : null}

          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <StatCard label="Reports in department" value={formatNumber(data.assignedIssues)} icon={ClipboardList} tone="primary" hint="Every report allocated to your department" />
            <StatCard
              label="Resolved"
              value={formatNumber(data.completedIssues)}
              icon={CheckCircle2}
              tone="success"
              hint={`${formatPercent(resolutionShare, 1)} of reports in your department are marked resolved`}
            />
            <StatCard label="Outstanding" value={formatNumber(data.outstandingIssues)} icon={Hourglass} tone="warning" hint="Still open — not resolved or rejected" />
            <StatCard
              label="Avg. resolution time"
              value={formatHours(data.averageResolutionHours)}
              icon={Timer}
              tone="violet"
              hint="From report to resolution for resolved issues"
            />
          </div>

          <div className="grid gap-5 xl:grid-cols-3">
            <Card className="xl:col-span-2">
              <CardHeader>
                <CardTitle>Reported vs resolved</CardTitle>
                <CardDescription>Monthly volume for your department over the last 12 months.</CardDescription>
              </CardHeader>
              <CardContent>
                <TrendChart data={data.monthlyTrend} />
                <div className="mt-4 grid gap-3 border-t pt-4 sm:grid-cols-2">
                  <div className="rounded-lg bg-muted/40 px-3 py-2.5">
                    <p className="text-xs font-medium tracking-wide text-muted-foreground uppercase">Reported in the last 12 months</p>
                    <p className="mt-1 text-xl font-bold text-foreground tabular-nums">{formatNumber(trendTotals.reported)}</p>
                  </div>
                  <div className="rounded-lg bg-muted/40 px-3 py-2.5">
                    <p className="text-xs font-medium tracking-wide text-muted-foreground uppercase">Resolved in the last 12 months</p>
                    <p className="mt-1 text-xl font-bold text-foreground tabular-nums">{formatNumber(trendTotals.resolved)}</p>
                  </div>
                </div>
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle>Resolution overview</CardTitle>
                <CardDescription>How work in your department currently stands.</CardDescription>
              </CardHeader>
              <CardContent className="space-y-5">
                <div>
                  <p className="text-4xl font-bold tracking-tight text-foreground tabular-nums">{formatPercent(resolutionShare, 0)}</p>
                  <p className="mt-1 text-sm text-muted-foreground">of reports in your department are marked resolved</p>
                  <div
                    className="mt-3 h-2.5 w-full overflow-hidden rounded-full bg-muted"
                    role="progressbar"
                    aria-label="Share of reports marked resolved"
                    aria-valuenow={Math.round(resolutionShare * 100)}
                    aria-valuemin={0}
                    aria-valuemax={100}
                  >
                    <div className="h-full rounded-full bg-emerald-500 transition-[width] duration-500" style={{ width: `${Math.max(resolutionShare > 0 ? 3 : 0, resolutionShare * 100)}%` }} />
                  </div>
                </div>

                <dl className="divide-y text-sm">
                  <div className="flex items-center justify-between gap-3 py-2.5">
                    <dt className="text-muted-foreground">Resolved</dt>
                    <dd className="font-semibold text-foreground tabular-nums">{formatNumber(data.completedIssues)}</dd>
                  </div>
                  <div className="flex items-center justify-between gap-3 py-2.5">
                    <dt className="text-muted-foreground">Outstanding</dt>
                    <dd className="font-semibold text-foreground tabular-nums">{formatNumber(data.outstandingIssues)}</dd>
                  </div>
                  <div className="flex items-center justify-between gap-3 py-2.5">
                    <dt className="text-muted-foreground">
                      Reopened <span className="text-xs">(included in outstanding)</span>
                    </dt>
                    <dd className="font-semibold text-foreground tabular-nums">{formatNumber(data.reopenedCount)}</dd>
                  </div>
                  <div className="flex items-center justify-between gap-3 py-2.5">
                    <dt className="text-muted-foreground">Unassigned reports awaiting triage</dt>
                    <dd className="font-semibold text-foreground tabular-nums">{formatNumber(data.unassignedTriageCount)}</dd>
                  </div>
                </dl>
              </CardContent>
            </Card>
          </div>

          <div className="grid gap-5 xl:grid-cols-2">
            <Card>
              <CardHeader>
                <CardTitle>Issues by category</CardTitle>
                <CardDescription>Which kinds of problems your department handles most.</CardDescription>
              </CardHeader>
              <CardContent>
                <BarList
                  items={data.issuesByCategory.map((entry) => ({ label: entry.categoryName, value: entry.count }))}
                  emptyLabel="No categorised issues in your department yet."
                />
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle>Staff workload</CardTitle>
                <CardDescription>Active issues per staff member, with resolved totals alongside.</CardDescription>
              </CardHeader>
              <CardContent>
                {workload.length === 0 ? (
                  <p className="py-8 text-center text-sm text-muted-foreground">No staff members are assigned to your department yet.</p>
                ) : workload.some((member) => member.activeCount > 0) ? (
                  <BarList
                    items={workload.map((member) => ({
                      label: member.fullName,
                      value: member.activeCount,
                      hint: `${member.resolvedCount} resolved`,
                      color: member.activeCount > 0 ? '#3b5bdb' : '#cbd5e1',
                    }))}
                  />
                ) : (
                  <div className="space-y-3">
                    <p className="rounded-lg bg-muted/50 px-3 py-2.5 text-sm text-muted-foreground">
                      No active assignments right now — nobody on your team has an open issue.
                    </p>
                    <ul className="divide-y text-sm">
                      {workload.map((member) => (
                        <li key={member.staffId} className="flex items-center justify-between gap-3 py-2.5">
                          <span className="min-w-0">
                            <span className="block truncate font-medium text-foreground">{member.fullName}</span>
                            <span className="block truncate text-xs text-muted-foreground">{member.email}</span>
                          </span>
                          <span className="shrink-0 text-xs text-muted-foreground">
                            <span className="font-semibold text-foreground tabular-nums">{member.resolvedCount}</span> resolved
                          </span>
                        </li>
                      ))}
                    </ul>
                  </div>
                )}
              </CardContent>
            </Card>
          </div>
        </div>
      ) : null}
    </div>
  );
}
