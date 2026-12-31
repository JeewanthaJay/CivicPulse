import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Link } from 'react-router-dom';
import { ClipboardList, PlusCircle, RefreshCw, Search, X } from 'lucide-react';
import { IssueListItem } from '@/components/common/IssueListItem';
import { PageHeader } from '@/components/common/PageHeader';
import { Pagination } from '@/components/common/Pagination';
import { EmptyState, ErrorState, ListSkeleton } from '@/components/common/States';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Input, Label, Select } from '@/components/ui/input';
import { useAuth } from '@/contexts/AuthContext';
import { useRealtimeRefresh } from '@/hooks/useRealtimeRefresh';
import { errorMessage } from '@/lib/api';
import { issuesApi, lookupsApi, type IssueListParams } from '@/lib/endpoints';
import type { Category, Department, IssuePriority, IssueStatus, IssueSummary, PagedResult } from '@/lib/types';
import { endOfDayParam, PRIORITIES, PRIORITY_META, startOfDayParam, STATUS_META, STATUS_ORDER } from '@/lib/utils';

const PAGE_SIZE = 10;

const SORT_OPTIONS = [
  { value: 'newest', label: 'Newest first', sortBy: 'createdAt', sortDirection: 'desc' },
  { value: 'oldest', label: 'Oldest first', sortBy: 'createdAt', sortDirection: 'asc' },
  { value: 'updated', label: 'Recently updated', sortBy: 'updatedAt', sortDirection: 'desc' },
  { value: 'priority-desc', label: 'Priority: high to low', sortBy: 'priority', sortDirection: 'desc' },
  { value: 'priority-asc', label: 'Priority: low to high', sortBy: 'priority', sortDirection: 'asc' },
  { value: 'status', label: 'Workflow status', sortBy: 'status', sortDirection: 'asc' },
  { value: 'title', label: 'Title (A–Z)', sortBy: 'title', sortDirection: 'asc' },
] as const;

type SortValue = (typeof SORT_OPTIONS)[number]['value'];

const SORT_VALUES = new Set<string>(SORT_OPTIONS.map((option) => option.value));

function isStatus(value: string): value is IssueStatus {
  return value in STATUS_META;
}

function isPriority(value: string): value is IssuePriority {
  return value in PRIORITY_META;
}

/**
 * Filterable, paginated issue list shared by the role-specific "Issues" page and the citizen "My reports"
 * page. Filters live in the URL so views can be linked and survive a page refresh.
 */
export function IssueBrowser({ variant }: { variant: 'all' | 'my-reports' }) {
  const { user } = useAuth();
  const [searchParams, setSearchParams] = useSearchParams();

  const role = user?.role ?? 'Citizen';
  const page = Math.max(1, Number.parseInt(searchParams.get('page') ?? '1', 10) || 1);
  const q = (searchParams.get('q') ?? '').trim();
  const rawStatus = searchParams.get('status') ?? '';
  const status: IssueStatus | '' = isStatus(rawStatus) ? rawStatus : '';
  const rawPriority = searchParams.get('priority') ?? '';
  const priority: IssuePriority | '' = isPriority(rawPriority) ? rawPriority : '';
  const category = searchParams.get('category') ?? '';
  const department = searchParams.get('department') ?? '';
  const from = searchParams.get('from') ?? '';
  const to = searchParams.get('to') ?? '';
  const rawSort = searchParams.get('sort') ?? 'newest';
  const sort: SortValue = SORT_VALUES.has(rawSort) ? (rawSort as SortValue) : 'newest';

  const [searchText, setSearchText] = useState(q);
  const [categories, setCategories] = useState<Category[]>([]);
  const [departments, setDepartments] = useState<Department[]>([]);
  const [data, setData] = useState<PagedResult<IssueSummary> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reloadToken, setReloadToken] = useState(0);

  // Keep the search box in sync when the query is changed from elsewhere (back button, "clear filters").
  useEffect(() => {
    setSearchText(q);
  }, [q]);

  useEffect(() => {
    let cancelled = false;
    lookupsApi
      .categories()
      .then((result) => {
        if (!cancelled) setCategories(result);
      })
      .catch(() => undefined);
    if (role === 'Admin') {
      lookupsApi
        .departments()
        .then((result) => {
          if (!cancelled) setDepartments(result);
        })
        .catch(() => undefined);
    }
    return () => {
      cancelled = true;
    };
  }, [role]);

  const apiParams = useMemo<IssueListParams>(() => {
    const option = SORT_OPTIONS.find((candidate) => candidate.value === sort) ?? SORT_OPTIONS[0];
    return {
      page,
      pageSize: PAGE_SIZE,
      search: q || undefined,
      status: status || undefined,
      priority: priority || undefined,
      categoryId: category || undefined,
      departmentId: role === 'Admin' && department ? department : undefined,
      from: startOfDayParam(from),
      to: endOfDayParam(to),
      sortBy: option.sortBy,
      sortDirection: option.sortDirection,
    };
  }, [page, q, status, priority, category, department, from, to, sort, role]);

  const requestKey = JSON.stringify(apiParams);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);

    const params = JSON.parse(requestKey) as IssueListParams;
    issuesApi
      .list(params)
      .then((result) => {
        if (!cancelled) setData(result);
      })
      .catch((caught: unknown) => {
        if (!cancelled) setError(errorMessage(caught, 'Unable to load issues right now.'));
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
        const nextPage = next.get('page');
        if (nextPage === '1') next.delete('page');
        return next;
      },
      { replace: true },
    );
  };

  const handleSearchSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    updateParams({ q: searchText.trim() || null });
  };

  const hasFilters = Boolean(q || status || priority || category || department || from || to || sort !== 'newest');
  const clearFilters = () => setSearchParams({}, { replace: true });

  const copy =
    variant === 'my-reports'
      ? {
          title: 'My reports',
          description: 'Every issue you have reported, with its latest status. Select a report to follow its progress.',
        }
      : role === 'Admin'
        ? { title: 'All issues', description: 'Every report across all departments. Use the filters to find what needs attention.' }
        : role === 'DepartmentManager'
          ? { title: 'Department issues', description: 'Reports in your department and new reports waiting to be triaged and assigned.' }
          : { title: 'Assigned to me', description: 'Issues currently assigned to you. Open one to start work or mark it resolved.' };

  const emptyState = () => {
    if (hasFilters) {
      return (
        <EmptyState
          icon={Search}
          title="No issues match these filters"
          description="Try a different search term or clear the filters to see more results."
          action={
            <Button variant="outline" onClick={clearFilters}>
              <X /> Clear filters
            </Button>
          }
        />
      );
    }

    if (variant === 'my-reports') {
      return (
        <EmptyState
          icon={ClipboardList}
          title="You haven't reported any issues yet"
          description="Spotted a pothole, a broken street light or overflowing bins? Report it and follow it to resolution."
          action={
            <Button asChild>
              <Link to="/issues/new">
                <PlusCircle /> Report an issue
              </Link>
            </Button>
          }
        />
      );
    }

    if (role === 'Staff') {
      return (
        <EmptyState
          icon={ClipboardList}
          title="Nothing assigned to you yet"
          description="When a manager assigns an issue to you, it will appear here and you will receive a notification."
        />
      );
    }

    if (role === 'DepartmentManager') {
      return (
        <EmptyState
          icon={ClipboardList}
          title="No issues in your department yet"
          description="New citizen reports waiting for triage will show up here as soon as they are submitted."
        />
      );
    }

    return (
      <EmptyState icon={ClipboardList} title="No issues have been reported yet" description="Reports submitted by residents will appear here." />
    );
  };

  if (!user) return null;

  return (
    <div>
      <PageHeader
        title={copy.title}
        description={copy.description}
        actions={
          variant === 'my-reports' ? (
            <Button asChild>
              <Link to="/issues/new">
                <PlusCircle /> Report an issue
              </Link>
            </Button>
          ) : undefined
        }
      />

      <Card className="mb-5 p-4">
        <form onSubmit={handleSearchSubmit} className="grid gap-3 md:grid-cols-2 xl:grid-cols-12" role="search" aria-label="Filter issues">
          <div className="space-y-1.5 md:col-span-2 xl:col-span-4">
            <Label htmlFor="issue-search">Search</Label>
            <div className="flex gap-2">
              <div className="relative flex-1">
                <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden="true" />
                <Input
                  id="issue-search"
                  type="search"
                  placeholder="Reference, title or address"
                  value={searchText}
                  onChange={(event) => setSearchText(event.target.value)}
                  className="pl-9"
                />
              </div>
              <Button type="submit" variant="secondary" aria-label="Search issues">
                Search
              </Button>
            </div>
          </div>

          <div className="space-y-1.5 xl:col-span-2">
            <Label htmlFor="issue-status">Status</Label>
            <Select id="issue-status" value={status} onChange={(event) => updateParams({ status: event.target.value || null })}>
              <option value="">All statuses</option>
              {STATUS_ORDER.map((value) => (
                <option key={value} value={value}>
                  {STATUS_META[value].label}
                </option>
              ))}
            </Select>
          </div>

          <div className="space-y-1.5 xl:col-span-2">
            <Label htmlFor="issue-priority">Priority</Label>
            <Select id="issue-priority" value={priority} onChange={(event) => updateParams({ priority: event.target.value || null })}>
              <option value="">All priorities</option>
              {PRIORITIES.map((value) => (
                <option key={value} value={value}>
                  {PRIORITY_META[value].label}
                </option>
              ))}
            </Select>
          </div>

          <div className="space-y-1.5 xl:col-span-2">
            <Label htmlFor="issue-category">Category</Label>
            <Select id="issue-category" value={category} onChange={(event) => updateParams({ category: event.target.value || null })}>
              <option value="">All categories</option>
              {categories.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.name}
                </option>
              ))}
            </Select>
          </div>

          <div className="space-y-1.5 xl:col-span-2">
            <Label htmlFor="issue-sort">Sort by</Label>
            <Select id="issue-sort" value={sort} onChange={(event) => updateParams({ sort: event.target.value === 'newest' ? null : event.target.value })}>
              {SORT_OPTIONS.map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </Select>
          </div>

          <div className="space-y-1.5 md:col-span-1 xl:col-span-2">
            <Label htmlFor="issue-from">Reported from</Label>
            <Input id="issue-from" type="date" value={from} max={to || undefined} onChange={(event) => updateParams({ from: event.target.value || null })} />
          </div>

          <div className="space-y-1.5 md:col-span-1 xl:col-span-2">
            <Label htmlFor="issue-to">Reported to</Label>
            <Input id="issue-to" type="date" value={to} min={from || undefined} onChange={(event) => updateParams({ to: event.target.value || null })} />
          </div>

          {role === 'Admin' ? (
            <div className="space-y-1.5 md:col-span-1 xl:col-span-3">
              <Label htmlFor="issue-department">Department</Label>
              <Select id="issue-department" value={department} onChange={(event) => updateParams({ department: event.target.value || null })}>
                <option value="">All departments</option>
                {departments.map((item) => (
                  <option key={item.id} value={item.id}>
                    {item.name}
                  </option>
                ))}
              </Select>
            </div>
          ) : null}

          <div className="flex items-end justify-between gap-2 md:col-span-2 xl:col-span-9 xl:justify-end">
            {hasFilters ? (
              <Button type="button" variant="ghost" size="sm" onClick={clearFilters}>
                <X /> Clear filters
              </Button>
            ) : (
              <span />
            )}
            <Button type="button" variant="outline" size="sm" onClick={reload} disabled={loading}>
              <RefreshCw className={loading ? 'animate-spin' : undefined} /> Refresh
            </Button>
          </div>
        </form>
      </Card>

      {loading && !data ? (
        <ListSkeleton rows={5} />
      ) : error ? (
        <ErrorState message={error} onRetry={reload} />
      ) : data && data.items.length === 0 ? (
        emptyState()
      ) : data ? (
        <>
          <div className={loading ? 'space-y-3 opacity-60 transition-opacity' : 'space-y-3 transition-opacity'} aria-busy={loading}>
            {data.items.map((issue) => (
              <IssueListItem key={issue.id} issue={issue} showReporter={role !== 'Citizen'} />
            ))}
          </div>
          <Pagination
            page={data.page}
            totalPages={data.totalPages}
            totalCount={data.totalCount}
            pageSize={data.pageSize}
            itemLabel="issues"
            onPageChange={(nextPage) => updateParams({ page: nextPage <= 1 ? null : String(nextPage) })}
          />
        </>
      ) : null}
    </div>
  );
}
