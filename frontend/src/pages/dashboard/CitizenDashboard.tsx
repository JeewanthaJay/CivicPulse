import { Link, useNavigate } from 'react-router-dom';
import { CheckCircle2, CircleAlert, ClipboardList, Clock, Map, PlusCircle } from 'lucide-react';
import { StatusDonut } from '@/components/common/Charts';
import { IssueListItem } from '@/components/common/IssueListItem';
import { NotificationRow } from '@/components/common/NotificationRow';
import { PageHeader } from '@/components/common/PageHeader';
import { ErrorState } from '@/components/common/States';
import { StatCard } from '@/components/common/StatCard';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useAuth } from '@/contexts/AuthContext';
import { useLoad } from '@/hooks/useLoad';
import { dashboardApi } from '@/lib/endpoints';
import { DashboardSkeleton } from './DashboardParts';

export function CitizenDashboard() {
  const { user } = useAuth();
  const navigate = useNavigate();
  const { data, loading, error, reload } = useLoad(dashboardApi.citizen, { refreshOnNotification: true });

  return (
    <div>
      <PageHeader
        title={`Welcome back, ${user?.firstName ?? 'there'}`}
        description="Here is what is happening with the issues you have reported."
        actions={
          <>
            <Button asChild variant="outline">
              <Link to="/map">
                <Map /> Community map
              </Link>
            </Button>
            <Button asChild>
              <Link to="/issues/new">
                <PlusCircle /> Report an issue
              </Link>
            </Button>
          </>
        }
      />

      {error ? <ErrorState message={error} onRetry={reload} className="mb-5" /> : null}

      {loading && !data ? (
        <DashboardSkeleton />
      ) : data ? (
        <div className="space-y-5">
          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <StatCard
              label="Total reports"
              value={data.totalReports}
              icon={ClipboardList}
              tone="primary"
              hint={data.rejectedReports > 0 ? `${data.rejectedReports} rejected` : 'All the issues you have submitted'}
            />
            <StatCard label="Open reports" value={data.openReports} icon={Clock} tone="warning" hint="Still being reviewed or worked on" />
            <StatCard label="Resolved" value={data.resolvedReports} icon={CheckCircle2} tone="success" hint="Fixed by the responsible team" />
            <StatCard
              label="Needs your confirmation"
              value={data.pendingConfirmation}
              icon={CircleAlert}
              tone={data.pendingConfirmation > 0 ? 'danger' : 'neutral'}
              hint={data.pendingConfirmation > 0 ? 'Resolved issues waiting for you to confirm the fix' : 'Nothing is waiting for your confirmation'}
            />
          </div>

          <div className="grid gap-5 xl:grid-cols-3">
            <Card className="xl:col-span-2">
              <CardHeader className="flex-row items-center justify-between gap-3">
                <div>
                  <CardTitle>Your recent reports</CardTitle>
                  <CardDescription>The latest issues you have submitted and where they stand.</CardDescription>
                </div>
                <Button asChild variant="ghost" size="sm">
                  <Link to="/my-reports">View all</Link>
                </Button>
              </CardHeader>
              <CardContent>
                {data.recentReports.length === 0 ? (
                  <div className="rounded-xl border border-dashed px-6 py-10 text-center">
                    <p className="text-sm font-medium text-foreground">You haven&apos;t reported anything yet</p>
                    <p className="mx-auto mt-1 max-w-sm text-sm text-muted-foreground">
                      When you spot a problem in your neighbourhood, report it with a photo and an exact location.
                    </p>
                    <Button asChild className="mt-4">
                      <Link to="/issues/new">
                        <PlusCircle /> Report an issue
                      </Link>
                    </Button>
                  </div>
                ) : (
                  <div className="space-y-3">
                    {data.recentReports.map((issue) => (
                      <IssueListItem key={issue.id} issue={issue} />
                    ))}
                  </div>
                )}
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle>Your reports by status</CardTitle>
                <CardDescription>A live breakdown of every report you have made.</CardDescription>
              </CardHeader>
              <CardContent>
                <StatusDonut data={data.statusBreakdown} />
              </CardContent>
            </Card>
          </div>

          <div className="grid gap-5 xl:grid-cols-3">
            <Card className="xl:col-span-2">
              <CardHeader className="flex-row items-center justify-between gap-3">
                <div>
                  <CardTitle>Recent notifications</CardTitle>
                  <CardDescription>Updates about your reports.</CardDescription>
                </div>
                <Button asChild variant="ghost" size="sm">
                  <Link to="/notifications">View all</Link>
                </Button>
              </CardHeader>
              <CardContent>
                {data.recentNotifications.length === 0 ? (
                  <p className="rounded-xl border border-dashed px-6 py-8 text-center text-sm text-muted-foreground">
                    You have no notifications yet. Updates about your reports will appear here.
                  </p>
                ) : (
                  <div className="space-y-2">
                    {data.recentNotifications.map((notification) => (
                      <NotificationRow
                        key={notification.id}
                        notification={notification}
                        onActivate={() => navigate(notification.issueId ? `/issues/${notification.issueId}` : '/notifications')}
                      />
                    ))}
                  </div>
                )}
              </CardContent>
            </Card>

            <Card className="bg-sidebar text-sidebar-foreground">
              <CardHeader>
                <CardTitle className="text-sidebar-foreground">What happens after you report?</CardTitle>
                <CardDescription className="text-sidebar-muted">
                  Every report follows the same transparent path.
                </CardDescription>
              </CardHeader>
              <CardContent className="space-y-4 text-sm">
                <ol className="space-y-3">
                  {[
                    'A department manager reviews your report.',
                    'Once approved, it is assigned to a field crew.',
                    'You are notified at every step, in real time.',
                    'When it is marked resolved, confirm the fix — or reopen it.',
                  ].map((step, index) => (
                    <li key={step} className="flex gap-3">
                      <span className="grid size-6 shrink-0 place-items-center rounded-full bg-white/10 text-xs font-bold text-amber-300">
                        {index + 1}
                      </span>
                      <span className="leading-relaxed text-sidebar-muted">{step}</span>
                    </li>
                  ))}
                </ol>
                <Button asChild variant="secondary" className="w-full bg-white/10 text-white hover:bg-white/20">
                  <Link to="/map">Explore the community map</Link>
                </Button>
              </CardContent>
            </Card>
          </div>
        </div>
      ) : null}
    </div>
  );
}
