import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { CalendarClock, RefreshCw, UserCheck, Users, X } from 'lucide-react';
import { StatusBadge } from '@/components/common/IssueBadges';
import { PageHeader } from '@/components/common/PageHeader';
import { Pagination } from '@/components/common/Pagination';
import { EmptyState, ErrorState, ListSkeleton } from '@/components/common/States';
import { AssignmentDialog, type AssignmentDialogTarget } from '@/components/issues/AssignmentDialog';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Toggle } from '@/components/ui/feedback';
import { Label, Select } from '@/components/ui/input';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow, TableWrap } from '@/components/ui/table';
import { useAuth } from '@/contexts/AuthContext';
import { useLoad } from '@/hooks/useLoad';
import { useRealtimeRefresh } from '@/hooks/useRealtimeRefresh';
import { errorMessage } from '@/lib/api';
import { adminApi, assignmentsApi, type AssignmentListParams } from '@/lib/endpoints';
import type { Assignment, Department, PagedResult } from '@/lib/types';
import { cn, formatDate, formatDateTime, formatRelative } from '@/lib/utils';

const PAGE_SIZE = 10;

export function AssignmentsPage() {
  const { user } = useAuth();
  const isAdmin = user?.role === 'Admin';
  const [searchParams, setSearchParams] = useSearchParams();

  const page = Math.max(1, Number.parseInt(searchParams.get('page') ?? '1', 10) || 1);
  const departmentFilter = searchParams.get('department') ?? '';
  const showClosed = searchParams.get('closed') === '1';
  const activeOnly = !showClosed;

  const [data, setData] = useState<PagedResult<Assignment> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reloadToken, setReloadToken] = useState(0);
  const [dialogTarget, setDialogTarget] = useState<AssignmentDialogTarget | null>(null);

  // All departments (including inactive ones) so historical assignments can still be filtered by department.
  const departmentsState = useLoad<Department[]>(
    () => (isAdmin ? adminApi.departments() : Promise.resolve([])),
    { refreshOnNotification: false, depsKey: user?.role ?? '' },
  );
  const departments = useMemo(() => departmentsState.data ?? [], [departmentsState.data]);

  const params = useMemo<AssignmentListParams>(
    () => ({
      page,
      pageSize: PAGE_SIZE,
      activeOnly,
      departmentId: isAdmin && departmentFilter ? departmentFilter : undefined,
    }),
    [page, activeOnly, isAdmin, departmentFilter],
  );
  const requestKey = JSON.stringify(params);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);
    const current = JSON.parse(requestKey) as AssignmentListParams;
    assignmentsApi
      .list(current)
      .then((result) => {
        if (!cancelled) setData(result);
      })
      .catch((caught: unknown) => {
        if (!cancelled) setError(errorMessage(caught, 'Unable to load assignments right now.'));
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [requestKey, reloadToken]);

  const reload = useCallback(() => setReloadToken((token) => token + 1), []);
  useRealtimeRefresh(reload);

  const updateParams = (changes: Record<string, string | null>) => {
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        for (const [key, value] of Object.entries(changes)) {
          if (value === null || value === '') next.delete(key);
          else next.set(key, value);
        }
        if (!('page' in changes)) next.delete('page');
        return next;
      },
      { replace: true },
    );
  };

  const hasFilters = Boolean(departmentFilter || showClosed);

  return (
    <div>
      <PageHeader
        title={isAdmin ? 'All assignments' : 'Assignments'}
        description={
          isAdmin
            ? 'Every assignment across all departments, with active work first. Reassign any open issue to balance workload.'
            : 'Active and past assignments for your department. Open an assignment to change who is handling the work.'
        }
        actions={
          <Button variant="outline" onClick={reload} disabled={loading}>
            <RefreshCw className={loading ? 'animate-spin' : undefined} /> Refresh
          </Button>
        }
      />

      <Card className="mb-5 flex flex-col gap-3 p-4 sm:flex-row sm:items-end sm:justify-between">
        <div className="flex flex-wrap items-end gap-4">
          <div className="flex items-center gap-3">
            <Toggle
              id="assignments-closed-toggle"
              checked={showClosed}
              onCheckedChange={(checked) => updateParams({ closed: checked ? '1' : null })}
              aria-label="Include closed assignments"
            />
            <div>
              <Label htmlFor="assignments-closed-toggle" className="cursor-pointer">
                Include closed assignments
              </Label>
              <p className="mt-0.5 text-xs text-muted-foreground">
                {showClosed ? 'Showing active and closed assignments.' : 'Showing active assignments only.'}
              </p>
            </div>
          </div>

          {isAdmin ? (
            <div className="w-full space-y-1.5 sm:w-64">
              <Label htmlFor="assignments-department">Department</Label>
              <Select
                id="assignments-department"
                value={departmentFilter}
                onChange={(event) => updateParams({ department: event.target.value || null })}
              >
                <option value="">All departments</option>
                {departments.map((department) => (
                  <option key={department.id} value={department.id}>
                    {department.name}
                    {department.isActive ? '' : ' (inactive)'}
                  </option>
                ))}
              </Select>
            </div>
          ) : null}
        </div>

        {hasFilters ? (
          <Button variant="ghost" size="sm" onClick={() => setSearchParams({}, { replace: true })}>
            <X /> Clear filters
          </Button>
        ) : null}
      </Card>

      {loading && !data ? (
        <ListSkeleton rows={6} />
      ) : error && !data ? (
        <ErrorState message={error} onRetry={reload} />
      ) : data && data.items.length === 0 ? (
        <EmptyState
          icon={showClosed ? CalendarClock : UserCheck}
          title={showClosed ? 'No assignments found' : 'No active assignments'}
          description={
            hasFilters
              ? 'No assignments match the current filters. Try clearing them or including closed assignments.'
              : isAdmin
                ? 'Approved issues that have been assigned to staff will appear here.'
                : 'Approve a report and assign it to a staff member to see it here.'
          }
          action={
            hasFilters ? (
              <Button variant="outline" onClick={() => setSearchParams({}, { replace: true })}>
                <X /> Clear filters
              </Button>
            ) : undefined
          }
        />
      ) : data ? (
        <>
          {error ? <p className="mb-3 text-sm font-medium text-destructive">{error}</p> : null}
          <Card className={cn('overflow-hidden transition-opacity', loading && 'opacity-60')} aria-busy={loading}>
            <TableWrap>
              <Table className="min-w-[980px]">
                <TableHeader>
                  <TableRow>
                    <TableHead>Issue</TableHead>
                    <TableHead>Department</TableHead>
                    <TableHead>Assigned to</TableHead>
                    <TableHead>Assigned by</TableHead>
                    <TableHead>Status</TableHead>
                    <TableHead>Assigned</TableHead>
                    <TableHead>Remarks</TableHead>
                    <TableHead className="text-right">Action</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {data.items.map((assignment) => (
                    <TableRow key={assignment.id} className={cn(!assignment.isActive && 'bg-muted/20 opacity-80')}>
                      <TableCell className="max-w-[280px]">
                        <Link to={`/issues/${assignment.issueId}`} className="group block outline-none">
                          <span className="font-mono text-[11px] font-semibold text-primary group-hover:underline">{assignment.issueReference}</span>
                          <span className="mt-0.5 block truncate text-sm font-medium text-foreground group-hover:text-primary" title={assignment.issueTitle}>
                            {assignment.issueTitle}
                          </span>
                        </Link>
                      </TableCell>
                      <TableCell className="whitespace-nowrap text-sm text-foreground">{assignment.departmentName}</TableCell>
                      <TableCell className="whitespace-nowrap">
                        <span className="inline-flex items-center gap-2 text-sm font-medium text-foreground">
                          <span className="grid size-7 place-items-center rounded-full bg-primary/10 text-primary">
                            <Users className="size-3.5" aria-hidden="true" />
                          </span>
                          {assignment.assignedToName}
                        </span>
                      </TableCell>
                      <TableCell className="whitespace-nowrap text-sm text-muted-foreground">{assignment.assignedByName}</TableCell>
                      <TableCell>
                        <StatusBadge status={assignment.issueStatus} />
                      </TableCell>
                      <TableCell className="whitespace-nowrap text-sm text-muted-foreground">
                        <span title={formatDateTime(assignment.assignedAt)}>{formatRelative(assignment.assignedAt)}</span>
                      </TableCell>
                      <TableCell className="max-w-[220px]">
                        {assignment.remarks ? (
                          <span className="line-clamp-2 text-xs leading-relaxed text-muted-foreground" title={assignment.remarks}>
                            {assignment.remarks}
                          </span>
                        ) : (
                          <span className="text-xs text-muted-foreground/60">—</span>
                        )}
                      </TableCell>
                      <TableCell className="text-right whitespace-nowrap">
                        {assignment.isActive ? (
                          <Button
                            variant="outline"
                            size="sm"
                            onClick={() => setDialogTarget({ mode: 'update', assignment })}
                          >
                            Reassign
                          </Button>
                        ) : (
                          <span className="text-xs text-muted-foreground">Closed {formatDate(assignment.endedAt)}</span>
                        )}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </TableWrap>
          </Card>

          <Pagination
            page={data.page}
            totalPages={data.totalPages}
            totalCount={data.totalCount}
            pageSize={data.pageSize}
            itemLabel="assignments"
            onPageChange={(nextPage) => updateParams({ page: nextPage <= 1 ? null : String(nextPage) })}
          />
        </>
      ) : null}

      {dialogTarget ? (
        <AssignmentDialog
          open
          target={dialogTarget}
          onOpenChange={(next) => {
            if (!next) setDialogTarget(null);
          }}
          onSaved={() => {
            setDialogTarget(null);
            reload();
          }}
        />
      ) : null}
    </div>
  );
}
