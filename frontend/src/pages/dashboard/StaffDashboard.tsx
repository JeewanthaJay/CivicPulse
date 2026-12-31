import { Link } from 'react-router-dom';
import { Activity, CheckCircle2, ClipboardList, Timer } from 'lucide-react';
import { StatusDonut } from '@/components/common/Charts';
import { IssueListItem } from '@/components/common/IssueListItem';
import { PageHeader } from '@/components/common/PageHeader';
import { ErrorState } from '@/components/common/States';
import { StatCard } from '@/components/common/StatCard';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useAuth } from '@/contexts/AuthContext';
import { useLoad } from '@/hooks/useLoad';
import { dashboardApi } from '@/lib/endpoints';
import { formatHours } from '@/lib/utils';
import { DashboardSkeleton } from './DashboardParts';

export function StaffDashboard() {
  const { user } = useAuth();
  const { data, loading, error, reload } = useLoad(dashboardApi.staff, { refreshOnNotification: true });

  return (
    <div>
      <PageHeader
        title={`Welcome, ${user?.firstName ?? 'there'}`}
        description={user?.departmentName ? `Your assigned work in ${user.departmentName}.` : 'Your assigned work at a glance.'}
        actions={
          <Button asChild>
            <Link to="/issues">
              <ClipboardList /> View assigned issues
            </Link>
          </Button>
        }
      />

      {error ? <ErrorState message={error} onRetry={reload} className="mb-5" /> : null}

      {loading && !data ? (
        <DashboardSkeleton />
      ) : data ? (
        <div className="space-y-5">
          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <StatCard
              label="Active assignments"
              value={data.activeAssignments}
              icon={ClipboardList}
              tone="primary"
              hint="Assigned, in progress or reopened"
            />
            <StatCard label="In progress" value={data.inProgress} icon={Activity} tone="info" hint="Work you have started" />
            <StatCard label="Resolved by you" value={data.resolvedByMe} icon={CheckCircle2} tone="success" hint="Issues you have marked resolved" />
            <StatCard
              label="Avg. resolution time"
              value={formatHours(data.averageResolutionHours)}
              icon={Timer}
              tone="violet"
              hint="From report to resolution for your completed work"
            />
          </div>

          <div className="grid gap-5 xl:grid-cols-3">
            <Card className="xl:col-span-2">
              <CardHeader className="flex-row items-center justify-between gap-3">
                <div>
                  <CardTitle>Recently assigned to you</CardTitle>
                  <CardDescription>Open an issue to start work, add notes or mark it resolved.</CardDescription>
                </div>
                <Button asChild variant="ghost" size="sm">
                  <Link to="/issues">View all</Link>
                </Button>
              </CardHeader>
              <CardContent>
                {data.recentAssigned.length === 0 ? (
                  <div className="rounded-xl border border-dashed px-6 py-10 text-center">
                    <p className="text-sm font-medium text-foreground">Nothing is assigned to you right now</p>
                    <p className="mx-auto mt-1 max-w-sm text-sm text-muted-foreground">
                      When a department manager assigns you an issue, it appears here and you receive a notification.
                    </p>
                  </div>
                ) : (
                  <div className="space-y-3">
                    {data.recentAssigned.map((issue) => (
                      <IssueListItem key={issue.id} issue={issue} />
                    ))}
                  </div>
                )}
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle>Your issues by status</CardTitle>
                <CardDescription>Every issue assigned to you, grouped by workflow status.</CardDescription>
              </CardHeader>
              <CardContent>
                <StatusDonut data={data.statusBreakdown} />
              </CardContent>
            </Card>
          </div>

          <p className="text-xs text-muted-foreground">
            Total assignments to date: <span className="font-semibold text-foreground">{data.totalAssignments}</span>
          </p>
        </div>
      ) : null}
    </div>
  );
}
