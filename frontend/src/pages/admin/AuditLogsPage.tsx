import { useEffect, useMemo, useState, type FormEvent } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { ExternalLink, RefreshCw, ScrollText, Search, X } from 'lucide-react';
import { PageHeader } from '@/components/common/PageHeader';
import { Pagination } from '@/components/common/Pagination';
import { EmptyState, ErrorState, ListSkeleton } from '@/components/common/States';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Input, Label, Select } from '@/components/ui/input';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow, TableWrap } from '@/components/ui/table';
import { useLoad } from '@/hooks/useLoad';
import { useRealtimeRefresh } from '@/hooks/useRealtimeRefresh';
import { errorMessage } from '@/lib/api';
import { adminApi, type AuditLogListParams } from '@/lib/endpoints';
import type { AuditLog, PagedResult } from '@/lib/types';
import { cn, endOfDayParam, formatAuditAction, formatDateTime, startOfDayParam } from '@/lib/utils';

const PAGE_SIZE = 15;

const ENTITY_TYPES = [
  { value: 'Issue', label: 'Issue' },
  { value: 'User', label: 'User' },
  { value: 'Department', label: 'Department' },
  { value: 'IssueCategory', label: 'Category' },
  { value: 'SystemSetting', label: 'Setting' },
] as const;

const ENTITY_LABELS: Record<string, string> = {
  Issue: 'Issue',
  User: 'User',
  Department: 'Department',
  IssueCategory: 'Category',
  SystemSetting: 'Setting',
};

const GUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export function AuditLogsPage() {
  const [searchParams, setSearchParams] = useSearchParams();

  const page = Math.max(1, Number.parseInt(searchParams.get('page') ?? '1', 10) || 1);
  const q = (searchParams.get('q') ?? '').trim();
  const action = searchParams.get('action') ?? '';
  const rawEntityType = searchParams.get('entityType') ?? '';
  const entityType = ENTITY_TYPES.some((entry) => entry.value === rawEntityType) ? rawEntityType : '';
  const from = searchParams.get('from') ?? '';
  const to = searchParams.get('to') ?? '';

  const [searchText, setSearchText] = useState(q);
  useEffect(() => {
    setSearchText(q);
  }, [q]);

  const [data, setData] = useState<PagedResult<AuditLog> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reloadToken, setReloadToken] = useState(0);

  const actionsState = useLoad(adminApi.auditActions, { refreshOnNotification: false });
  const actionOptions = useMemo(() => actionsState.data ?? [], [actionsState.data]);

  const params = useMemo<AuditLogListParams>(
    () => ({
      page,
      pageSize: PAGE_SIZE,
      search: q || undefined,
      action: action || undefined,
      entityType: entityType || undefined,
      from: startOfDayParam(from),
      to: endOfDayParam(to),
    }),
    [page, q, action, entityType, from, to],
  );
  const requestKey = JSON.stringify(params);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);
    const current = JSON.parse(requestKey) as AuditLogListParams;
    adminApi
      .auditLogs(current)
      .then((result) => {
        if (!cancelled) setData(result);
      })
      .catch((caught: unknown) => {
        if (!cancelled) setError(errorMessage(caught, 'Unable to load audit logs right now.'));
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [requestKey, reloadToken]);

  // New audit entries are written by other people's actions, so refresh when any realtime notification arrives.
  useRealtimeRefresh(() => setReloadToken((token) => token + 1));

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

  const handleSearchSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    updateParams({ q: searchText.trim() || null });
  };

  const hasFilters = Boolean(q || action || entityType || from || to);
  const clearFilters = () => setSearchParams({}, { replace: true });

  const renderEntity = (log: AuditLog) => {
    const label = ENTITY_LABELS[log.entityType] ?? log.entityType;
    const id = log.entityId;
    return (
      <div className="flex flex-col items-start gap-1">
        <Badge variant="outline" className="rounded-md font-medium">
          {label}
        </Badge>
        {id && log.entityType === 'Issue' && GUID_PATTERN.test(id) ? (
          <Link to={`/issues/${id}`} className="inline-flex items-center gap-1 text-[11px] font-semibold text-primary hover:underline">
            View issue <ExternalLink className="size-3" />
          </Link>
        ) : id ? (
          <span className="font-mono text-[10px] text-muted-foreground" title={id}>
            {id.slice(0, 8)}…
          </span>
        ) : null}
      </div>
    );
  };

  return (
    <div>
      <PageHeader
        title="Audit logs"
        description="An append-only record of security-relevant and workflow actions, newest first. Use the filters to trace who changed what and when."
        actions={
          <Button variant="outline" onClick={() => setReloadToken((token) => token + 1)} disabled={loading}>
            <RefreshCw className={loading ? 'animate-spin' : undefined} /> Refresh
          </Button>
        }
      />

      <Card className="mb-5 p-4">
        <form onSubmit={handleSearchSubmit} className="grid gap-3 md:grid-cols-2 xl:grid-cols-12" role="search" aria-label="Filter audit logs">
          <div className="space-y-1.5 md:col-span-2 xl:col-span-4">
            <Label htmlFor="audit-search">Search</Label>
            <div className="flex gap-2">
              <div className="relative flex-1">
                <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden="true" />
                <Input
                  id="audit-search"
                  type="search"
                  placeholder="User, action, entity or details"
                  value={searchText}
                  onChange={(event) => setSearchText(event.target.value)}
                  className="pl-9"
                />
              </div>
              <Button type="submit" variant="secondary" aria-label="Search audit logs">
                Search
              </Button>
            </div>
          </div>

          <div className="space-y-1.5 xl:col-span-3">
            <Label htmlFor="audit-action">Action</Label>
            <Select id="audit-action" value={action} onChange={(event) => updateParams({ action: event.target.value || null })}>
              <option value="">All actions</option>
              {action && !actionOptions.includes(action) ? <option value={action}>{formatAuditAction(action)}</option> : null}
              {actionOptions.map((value) => (
                <option key={value} value={value}>
                  {formatAuditAction(value)}
                </option>
              ))}
            </Select>
          </div>

          <div className="space-y-1.5 xl:col-span-2">
            <Label htmlFor="audit-entity">Entity type</Label>
            <Select id="audit-entity" value={entityType} onChange={(event) => updateParams({ entityType: event.target.value || null })}>
              <option value="">All entities</option>
              {ENTITY_TYPES.map((entry) => (
                <option key={entry.value} value={entry.value}>
                  {entry.label}
                </option>
              ))}
            </Select>
          </div>

          <div className="space-y-1.5 xl:col-span-1">
            <Label htmlFor="audit-from">From</Label>
            <Input id="audit-from" type="date" value={from} max={to || undefined} onChange={(event) => updateParams({ from: event.target.value || null })} />
          </div>

          <div className="space-y-1.5 xl:col-span-2">
            <Label htmlFor="audit-to">To</Label>
            <Input id="audit-to" type="date" value={to} min={from || undefined} onChange={(event) => updateParams({ to: event.target.value || null })} />
          </div>

          {hasFilters ? (
            <div className="flex items-end md:col-span-2 xl:col-span-12">
              <Button type="button" variant="ghost" size="sm" onClick={clearFilters}>
                <X /> Clear filters
              </Button>
            </div>
          ) : null}
        </form>
      </Card>

      {loading && !data ? (
        <ListSkeleton rows={7} />
      ) : error && !data ? (
        <ErrorState message={error} onRetry={() => setReloadToken((token) => token + 1)} />
      ) : data && data.items.length === 0 ? (
        <EmptyState
          icon={hasFilters ? Search : ScrollText}
          title={hasFilters ? 'No audit entries match these filters' : 'No audit entries yet'}
          description={
            hasFilters
              ? 'Try a wider date range, a different action or clear the filters.'
              : 'Sign-ins, issue workflow changes and administrative actions will be recorded here.'
          }
          action={
            hasFilters ? (
              <Button variant="outline" onClick={clearFilters}>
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
              <Table className="min-w-[1040px]">
                <TableHeader>
                  <TableRow>
                    <TableHead>Time</TableHead>
                    <TableHead>User</TableHead>
                    <TableHead>Action</TableHead>
                    <TableHead>Entity</TableHead>
                    <TableHead>Details</TableHead>
                    <TableHead>IP address</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {data.items.map((log) => (
                    <TableRow key={log.id} className="align-top">
                      <TableCell className="whitespace-nowrap text-xs text-muted-foreground">{formatDateTime(log.createdAt)}</TableCell>
                      <TableCell className="max-w-[180px]">
                        <span className="block truncate text-sm font-medium text-foreground" title={log.userName}>
                          {log.userName}
                        </span>
                      </TableCell>
                      <TableCell>
                        <span className="block text-sm font-medium text-foreground">{formatAuditAction(log.action)}</span>
                        <span className="block font-mono text-[10px] text-muted-foreground">{log.action}</span>
                      </TableCell>
                      <TableCell>{renderEntity(log)}</TableCell>
                      <TableCell className="max-w-[380px]">
                        <span className="block text-xs leading-relaxed break-words whitespace-pre-line text-foreground/90">{log.details}</span>
                      </TableCell>
                      <TableCell className="font-mono text-[11px] whitespace-nowrap text-muted-foreground">{log.ipAddress ?? '—'}</TableCell>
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
            itemLabel="log entries"
            onPageChange={(nextPage) => updateParams({ page: nextPage <= 1 ? null : String(nextPage) })}
          />
        </>
      ) : null}
    </div>
  );
}
