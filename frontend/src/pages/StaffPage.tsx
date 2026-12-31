import { useCallback, useMemo } from 'react';
import { CheckCircle2, ClipboardList, RefreshCw, Users } from 'lucide-react';
import { ActiveBadge } from '@/components/common/IssueBadges';
import { PageHeader } from '@/components/common/PageHeader';
import { EmptyState, ErrorState, ListSkeleton } from '@/components/common/States';
import { StatCard } from '@/components/common/StatCard';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow, TableWrap } from '@/components/ui/table';
import { useLoad } from '@/hooks/useLoad';
import { dashboardApi, assignmentsApi } from '@/lib/endpoints';
import { cn, initials } from '@/lib/utils';

interface StaffRow {
  id: string;
  fullName: string;
  email: string;
  departmentName: string | null;
  isActive: boolean;
  activeAssignments: number;
  resolvedCount: number;
}

/**
 * Department staff directory for managers. The staff list (email, account status, live workload) comes from the
 * assignment candidates endpoint; resolved counts come from the department dashboard so the numbers always match.
 */
export function StaffPage() {
  const { data, loading, error, reload } = useLoad(
    async () => {
      const [dashboard, candidates] = await Promise.all([dashboardApi.manager(), assignmentsApi.staff()]);
      return { dashboard, candidates };
    },
    { refreshOnNotification: true },
  );

  const rows = useMemo<StaffRow[]>(() => {
    if (!data) return [];
    const resolvedById = new Map(data.dashboard.staffWorkload.map((member) => [member.staffId, member.resolvedCount]));
    return data.candidates
      .map((candidate) => ({
        id: candidate.id,
        fullName: candidate.fullName,
        email: candidate.email,
        departmentName: candidate.departmentName ?? null,
        isActive: candidate.isActive,
        activeAssignments: candidate.activeAssignments,
        resolvedCount: resolvedById.get(candidate.id) ?? 0,
      }))
      .sort(
        (a, b) =>
          Number(b.isActive) - Number(a.isActive) ||
          b.activeAssignments - a.activeAssignments ||
          a.fullName.localeCompare(b.fullName),
      );
  }, [data]);

  const refresh = useCallback(() => reload(), [reload]);

  const activeStaff = rows.filter((row) => row.isActive).length;
  const totalActiveAssignments = rows.reduce((sum, row) => sum + row.activeAssignments, 0);
  const totalResolved = rows.reduce((sum, row) => sum + row.resolvedCount, 0);

  return (
    <div>
      <PageHeader
        title="Staff"
        description={
          data?.dashboard.departmentName
            ? `Your team in ${data.dashboard.departmentName}: current workload, resolved work and account status.`
            : 'Your department team: current workload, resolved work and account status.'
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
        <>
          <div className="mb-5 grid gap-4 sm:grid-cols-3">
            {Array.from({ length: 3 }).map((_, index) => (
              <div key={index} className="h-[118px] rounded-xl border bg-card shadow-card" />
            ))}
          </div>
          <ListSkeleton rows={5} />
        </>
      ) : data ? (
        <>
          {error ? <p className="mb-3 text-sm font-medium text-destructive">{error}</p> : null}

          <div className="mb-5 grid gap-4 sm:grid-cols-3">
            <StatCard
              label="Team members"
              value={activeStaff}
              icon={Users}
              tone="primary"
              hint={
                activeStaff === rows.length
                  ? `${rows.length} ${rows.length === 1 ? 'person' : 'people'} in your department`
                  : `${rows.length - activeStaff} inactive ${rows.length - activeStaff === 1 ? 'account' : 'accounts'} not shown in the active count`
              }
            />
            <StatCard
              label="Active assignments"
              value={totalActiveAssignments}
              icon={ClipboardList}
              tone="info"
              hint="Issues assigned, in progress or reopened across your team"
            />
            <StatCard
              label="Resolved issues"
              value={totalResolved}
              icon={CheckCircle2}
              tone="success"
              hint="Issues currently marked resolved and attributed to your team"
            />
          </div>

          {rows.length === 0 ? (
            <EmptyState
              icon={Users}
              title="No staff members in your department yet"
              description="Staff accounts are created by an administrator. Once a staff member is assigned to your department, they will appear here."
            />
          ) : (
            <Card className={cn('overflow-hidden transition-opacity', loading && 'opacity-60')} aria-busy={loading}>
              <TableWrap>
                <Table className="min-w-[760px]">
                  <TableHeader>
                    <TableRow>
                      <TableHead>Staff member</TableHead>
                      <TableHead>Department</TableHead>
                      <TableHead className="text-right">Active assignments</TableHead>
                      <TableHead className="text-right">Resolved</TableHead>
                      <TableHead>Account</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {rows.map((member) => (
                      <TableRow key={member.id} className={cn(!member.isActive && 'bg-muted/20')}>
                        <TableCell>
                          <div className="flex items-center gap-3">
                            <span
                              className={cn(
                                'grid size-9 shrink-0 place-items-center rounded-full text-xs font-bold',
                                member.isActive ? 'bg-primary/10 text-primary' : 'bg-muted text-muted-foreground',
                              )}
                            >
                              {initials(member.fullName)}
                            </span>
                            <div className="min-w-0">
                              <p className="truncate text-sm font-semibold text-foreground">{member.fullName}</p>
                              <p className="truncate text-xs text-muted-foreground">{member.email}</p>
                            </div>
                          </div>
                        </TableCell>
                        <TableCell className="whitespace-nowrap text-sm text-muted-foreground">
                          {member.departmentName ?? data.dashboard.departmentName ?? '—'}
                        </TableCell>
                        <TableCell className="text-right">
                          <span
                            className={cn(
                              'inline-flex min-w-7 items-center justify-center rounded-full px-2 py-0.5 text-xs font-semibold tabular-nums',
                              member.activeAssignments > 0 ? 'bg-indigo-50 text-indigo-800' : 'bg-muted text-muted-foreground',
                            )}
                          >
                            {member.activeAssignments}
                          </span>
                        </TableCell>
                        <TableCell className="text-right text-sm font-semibold text-foreground tabular-nums">{member.resolvedCount}</TableCell>
                        <TableCell>
                          <ActiveBadge active={member.isActive} />
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </TableWrap>
            </Card>
          )}
        </>
      ) : null}
    </div>
  );
}
