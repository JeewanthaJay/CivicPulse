import { Link } from 'react-router-dom';
import {
  Building2,
  CheckCircle2,
  ClipboardList,
  Clock,
  ScrollText,
  Tags,
  Timer,
  TrendingUp,
  Users,
  XCircle,
} from 'lucide-react';
import { BarList, StatusDonut, TrendChart } from '@/components/common/Charts';
import { IssueListItem } from '@/components/common/IssueListItem';
import { PageHeader } from '@/components/common/PageHeader';
import { ErrorState } from '@/components/common/States';
import { StatCard } from '@/components/common/StatCard';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useLoad } from '@/hooks/useLoad';
import { dashboardApi } from '@/lib/endpoints';
import { formatHours, formatPercent } from '@/lib/utils';
import { DashboardSkeleton } from './DashboardParts';

export function AdminDashboard() {
  const { data, loading, error, reload } = useLoad(dashboardApi.admin, { refreshOnNotification: true });

  return (
    <div>
      <PageHeader
        title="Administration overview"
        description="A live view of reports, resolution performance and the people and services behind CivicPulse."
        actions={
          <>
            <Button asChild variant="outline">
              <Link to="/admin/audit-logs">
                <ScrollText /> Audit logs
              </Link>
            </Button>
            <Button asChild>
              <Link to="/issues">
                <ClipboardList /> All issues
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
          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
            <StatCard label="Total issues" value={data.totalIssues} icon={ClipboardList} tone="primary" hint="All reports ever submitted" />
            <StatCard label="Pending issues" value={data.pendingIssues} icon={Clock} tone="warning" hint="Still in triage or being worked on" />
            <StatCard
              label="Resolved issues"
              value={data.resolvedIssues}
              icon={CheckCircle2}
              tone="success"
              hint={`${formatPercent(data.resolutionRate, 1)} of all reports resolved`}
            />
            <StatCard label="Rejected issues" value={data.rejectedIssues} icon={XCircle} tone="danger" hint="Reports not accepted for work" />
            <StatCard label="Resolution rate" value={formatPercent(data.resolutionRate, 1)} icon={TrendingUp} tone="info" hint="Resolved as a share of all reports" />
            <StatCard
              label="Avg. resolution time"
              value={formatHours(data.averageResolutionHours)}
              icon={Timer}
              tone="violet"
              hint="From report to resolution, all departments"
            />
            <StatCard label="Registered users" value={data.totalUsers} icon={Users} tone="info" hint="Citizens, staff, managers and admins" />
            <StatCard label="Departments" value={data.totalDepartments} icon={Building2} tone="neutral" hint="City departments on the platform" />
            <StatCard label="Categories" value={data.totalCategories} icon={Tags} tone="neutral" hint="Issue categories citizens can choose" />
          </div>

          <div className="grid gap-5 xl:grid-cols-3">
            <Card className="xl:col-span-2">
              <CardHeader>
                <CardTitle>Reported vs resolved</CardTitle>
                <CardDescription>Monthly volume across the whole city for the last 12 months.</CardDescription>
              </CardHeader>
              <CardContent>
                <TrendChart data={data.monthlyTrend} />
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle>Issues by status</CardTitle>
                <CardDescription>Where every report currently sits in the workflow.</CardDescription>
              </CardHeader>
              <CardContent>
                <StatusDonut data={data.statusBreakdown} />
              </CardContent>
            </Card>
          </div>

          <div className="grid gap-5 xl:grid-cols-3">
            <Card>
              <CardHeader>
                <CardTitle>Issues by category</CardTitle>
                <CardDescription>Which problems residents report most.</CardDescription>
              </CardHeader>
              <CardContent>
                <BarList items={data.issuesByCategory.map((entry) => ({ label: entry.categoryName, value: entry.count }))} emptyLabel="No categorised issues yet." />
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle>Issues by department</CardTitle>
                <CardDescription>Workload handled by each department.</CardDescription>
              </CardHeader>
              <CardContent>
                <BarList
                  items={data.issuesByDepartment.map((entry) => ({
                    label: entry.departmentName,
                    value: entry.count,
                    color: entry.departmentId ? '#0d9488' : '#94a3b8',
                  }))}
                  emptyLabel="No issues have been assigned to a department yet."
                />
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle>Top areas</CardTitle>
                <CardDescription>Issue hotspots grouped by approximate coordinates.</CardDescription>
              </CardHeader>
              <CardContent>
                <BarList
                  items={data.topAreas.map((cell) => ({
                    label: `${cell.latitude.toFixed(2)}°, ${cell.longitude.toFixed(2)}°`,
                    value: cell.count,
                    color: '#6366f1',
                  }))}
                  emptyLabel="Not enough located issues yet."
                />
              </CardContent>
            </Card>
          </div>

          <Card>
            <CardHeader className="flex-row items-center justify-between gap-3">
              <div>
                <CardTitle>Recent issues</CardTitle>
                <CardDescription>The latest reports city-wide.</CardDescription>
              </div>
              <Button asChild variant="ghost" size="sm">
                <Link to="/issues">View all</Link>
              </Button>
            </CardHeader>
            <CardContent>
              {data.recentIssues.length === 0 ? (
                <p className="rounded-xl border border-dashed px-6 py-10 text-center text-sm text-muted-foreground">
                  No issues have been reported yet.
                </p>
              ) : (
                <div className="grid gap-3 lg:grid-cols-2">
                  {data.recentIssues.map((issue) => (
                    <IssueListItem key={issue.id} issue={issue} showReporter />
                  ))}
                </div>
              )}
            </CardContent>
          </Card>
        </div>
      ) : null}
    </div>
  );
}
