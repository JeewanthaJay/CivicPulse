import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { ExternalLink, MapPin, RefreshCw, X } from 'lucide-react';
import { PriorityBadge, StatusBadge } from '@/components/common/IssueBadges';
import { PageHeader } from '@/components/common/PageHeader';
import { EmptyState, ErrorState } from '@/components/common/States';
import { PointsMap } from '@/components/map/IssueMap';
import { Alert, Skeleton } from '@/components/ui/feedback';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Label, Select, Input } from '@/components/ui/input';
import { useLoad } from '@/hooks/useLoad';
import { issuesApi, lookupsApi, type IssueMapParams } from '@/lib/endpoints';
import type { IssueMapPoint, IssueStatus } from '@/lib/types';
import { endOfDayParam, formatDate, formatNumber, startOfDayParam, STATUS_META, STATUS_ORDER, cn } from '@/lib/utils';

/** Rendering thousands of DOM markers makes the map sluggish; older points stay reachable through filters. */
const MAX_MARKERS = 1000;
const SIDE_LIST_LIMIT = 60;

function isStatus(value: string): value is IssueStatus {
  return value in STATUS_META;
}

export function CommunityMapPage() {
  const [searchParams, setSearchParams] = useSearchParams();

  const category = searchParams.get('category') ?? '';
  const rawStatus = searchParams.get('status') ?? '';
  const status: IssueStatus | '' = isStatus(rawStatus) ? rawStatus : '';
  const from = searchParams.get('from') ?? '';
  const to = searchParams.get('to') ?? '';

  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [focus, setFocus] = useState<{ latitude: number; longitude: number; zoom?: number } | null>(null);

  const categoriesState = useLoad(lookupsApi.categories);
  const categories = useMemo(() => categoriesState.data ?? [], [categoriesState.data]);

  const params = useMemo<IssueMapParams>(
    () => ({
      categoryId: category || undefined,
      status: status || undefined,
      from: startOfDayParam(from),
      to: endOfDayParam(to),
    }),
    [category, status, from, to],
  );
  const paramsKey = JSON.stringify(params);

  const { data, loading, error, reload } = useLoad(() => issuesApi.map(params), { refreshOnNotification: true, depsKey: paramsKey });

  // A new filter combination is a new result set: clear the previous selection and view.
  useEffect(() => {
    setSelectedId(null);
    setFocus(null);
  }, [paramsKey]);

  const updateParams = (changes: Record<string, string | null>) => {
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        for (const [key, value] of Object.entries(changes)) {
          if (value === null || value === '') next.delete(key);
          else next.set(key, value);
        }
        return next;
      },
      { replace: true },
    );
  };

  const handleRetry = useCallback(() => reload(), [reload]);

  const sortedPoints = useMemo(
    () => [...(data?.points ?? [])].sort((a, b) => b.createdAt.localeCompare(a.createdAt)),
    [data?.points],
  );
  const visiblePoints = useMemo(() => sortedPoints.slice(0, MAX_MARKERS), [sortedPoints]);
  const sidePoints = useMemo(() => sortedPoints.slice(0, SIDE_LIST_LIMIT), [sortedPoints]);
  const selectedPoint = useMemo(() => sortedPoints.find((point) => point.id === selectedId) ?? null, [sortedPoints, selectedId]);
  const presentStatuses = useMemo(() => STATUS_ORDER.filter((value) => visiblePoints.some((point) => point.status === value)), [visiblePoints]);

  // Fitting only happens while nothing is selected, so realtime refreshes never yank the map away from a report
  // the user is inspecting.
  const dataKey = data ? `${paramsKey}|${data.totalCount}|${data.points.length}|${visiblePoints[0]?.id ?? ''}` : '';

  const selectPoint = (point: IssueMapPoint) => {
    setSelectedId(point.id);
    setFocus({ latitude: point.latitude, longitude: point.longitude, zoom: 16 });
  };

  const clearSelection = () => {
    setSelectedId(null);
    setFocus(null);
  };

  const hasFilters = Boolean(category || status || from || to);

  return (
    <div>
      <PageHeader
        title="Community map"
        description="Explore reports from across the community. Locations are rounded to protect residents' privacy, and rejected reports are not shown."
        actions={
          <Button variant="outline" onClick={reload} disabled={loading}>
            <RefreshCw className={loading ? 'animate-spin' : undefined} /> Refresh
          </Button>
        }
      />

      <Card className="mb-5 p-4">
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5" role="search" aria-label="Filter map reports">
          <div className="space-y-1.5">
            <Label htmlFor="map-category">Category</Label>
            <Select id="map-category" value={category} onChange={(event) => updateParams({ category: event.target.value || null })}>
              <option value="">All categories</option>
              {categories.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.name}
                </option>
              ))}
            </Select>
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="map-status">Status</Label>
            <Select id="map-status" value={status} onChange={(event) => updateParams({ status: event.target.value || null })}>
              <option value="">All statuses</option>
              {STATUS_ORDER.map((value) => (
                <option key={value} value={value}>
                  {STATUS_META[value].label}
                </option>
              ))}
            </Select>
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="map-from">Reported from</Label>
            <Input id="map-from" type="date" value={from} max={to || undefined} onChange={(event) => updateParams({ from: event.target.value || null })} />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="map-to">Reported to</Label>
            <Input id="map-to" type="date" value={to} min={from || undefined} onChange={(event) => updateParams({ to: event.target.value || null })} />
          </div>
          <div className="flex items-end">
            {hasFilters ? (
              <Button variant="ghost" className="w-full sm:w-auto" onClick={() => setSearchParams({}, { replace: true })}>
                <X /> Clear filters
              </Button>
            ) : (
              <p className="pb-2 text-xs text-muted-foreground">
                {data ? `${formatNumber(data.totalCount)} located ${data.totalCount === 1 ? 'report' : 'reports'}` : 'Loading reports…'}
              </p>
            )}
          </div>
        </div>
      </Card>

      {error && !data ? (
        <ErrorState message={error} onRetry={handleRetry} />
      ) : loading && !data ? (
        <div className="grid gap-5 xl:grid-cols-[minmax(0,1fr)_360px]">
          <Skeleton className="h-[420px] w-full rounded-xl md:h-[560px]" />
          <Skeleton className="h-[420px] w-full rounded-xl md:h-[560px]" />
        </div>
      ) : data ? (
        <div className="space-y-4">
          {error ? <Alert variant="warning">Some information may be out of date: {error}</Alert> : null}
          {sortedPoints.length > MAX_MARKERS ? (
            <Alert variant="info" title={`Showing the ${formatNumber(MAX_MARKERS)} most recent reports`}>
              {formatNumber(sortedPoints.length)} reports match the current filters. Narrow the filters to see older reports on the map.
            </Alert>
          ) : null}

          <div className="grid gap-5 xl:grid-cols-[minmax(0,1fr)_360px]">
            <PointsMap
              points={visiblePoints}
              selectedId={selectedId}
              onSelect={setSelectedId}
              focus={focus}
              fitKey={selectedId ? '' : dataKey}
              className="h-[420px] md:h-[560px]"
            >
              {presentStatuses.length > 0 ? (
                <div className="pointer-events-none absolute bottom-3 left-3 z-[500] max-w-[70%] rounded-lg border bg-card/95 px-3 py-2 shadow-card backdrop-blur">
                  <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
                    {presentStatuses.map((value) => (
                      <span key={value} className="inline-flex items-center gap-1.5 text-[11px] font-medium text-foreground">
                        <span className="size-2.5 rounded-full" style={{ backgroundColor: STATUS_META[value].hex }} aria-hidden="true" />
                        {STATUS_META[value].label}
                      </span>
                    ))}
                  </div>
                  <p className="mt-1 text-[10px] text-muted-foreground">Larger markers indicate higher priority.</p>
                </div>
              ) : null}
            </PointsMap>

            <div className="flex max-h-[560px] min-h-[280px] flex-col gap-3">
              {selectedPoint ? (
                <div className="rounded-xl border border-primary/25 bg-primary/[0.035] p-4 shadow-card">
                  <div className="flex items-start justify-between gap-2">
                    <span className="font-mono text-xs font-semibold text-primary">{selectedPoint.referenceNumber}</span>
                    <button
                      type="button"
                      onClick={clearSelection}
                      className="grid size-6 shrink-0 place-items-center rounded-md text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
                      aria-label="Clear selection"
                    >
                      <X className="size-3.5" />
                    </button>
                  </div>
                  <h3 className="mt-1 text-sm font-semibold leading-snug text-foreground">{selectedPoint.title}</h3>
                  <div className="mt-2.5 flex flex-wrap items-center gap-1.5">
                    <StatusBadge status={selectedPoint.status} />
                    <PriorityBadge priority={selectedPoint.priority} />
                  </div>
                  <p className="mt-2 text-xs text-muted-foreground">
                    {selectedPoint.categoryName} · Reported {formatDate(selectedPoint.createdAt)}
                  </p>
                  <Button asChild size="sm" className="mt-3 w-full">
                    <Link to={`/issues/${selectedPoint.id}`}>
                      Open issue details <ExternalLink />
                    </Link>
                  </Button>
                </div>
              ) : null}

              <div className="flex min-h-0 flex-1 flex-col rounded-xl border bg-card shadow-card">
                <div className="flex items-center justify-between border-b px-4 py-3">
                  <p className="text-sm font-semibold text-foreground">Reports</p>
                  <span className="text-xs text-muted-foreground">{formatNumber(sortedPoints.length)} on map</span>
                </div>
                {sidePoints.length === 0 ? (
                  <EmptyState
                    icon={MapPin}
                    title="No reports to show"
                    description={hasFilters ? 'No located reports match these filters. Try widening them.' : 'Located reports will appear here as residents submit them.'}
                    className="m-4 border-0"
                  />
                ) : (
                  <ul className="scroll-slim min-h-0 flex-1 space-y-1.5 overflow-y-auto p-2.5">
                    {sidePoints.map((point) => {
                      const active = point.id === selectedId;
                      return (
                        <li key={point.id}>
                          <button
                            type="button"
                            onClick={() => selectPoint(point)}
                            aria-pressed={active}
                            className={cn(
                              'w-full rounded-lg border p-2.5 text-left transition-colors outline-none focus-visible:ring-2 focus-visible:ring-ring/60',
                              active ? 'border-primary/40 bg-primary/[0.05]' : 'border-transparent hover:bg-muted/60',
                            )}
                          >
                            <div className="flex items-center justify-between gap-2">
                              <span className="font-mono text-[11px] font-semibold text-primary">{point.referenceNumber}</span>
                              <span className="inline-flex items-center gap-1 text-[11px] font-medium text-muted-foreground">
                                <span className="size-2 rounded-full" style={{ backgroundColor: STATUS_META[point.status].hex }} aria-hidden="true" />
                                {STATUS_META[point.status].label}
                              </span>
                            </div>
                            <p className="mt-0.5 line-clamp-2 text-sm font-medium leading-snug text-foreground">{point.title}</p>
                            <p className="mt-0.5 text-[11px] text-muted-foreground">
                              {point.categoryName} · {formatDate(point.createdAt)}
                            </p>
                          </button>
                        </li>
                      );
                    })}
                  </ul>
                )}
                {sortedPoints.length > SIDE_LIST_LIMIT ? (
                  <p className="border-t px-4 py-2.5 text-[11px] text-muted-foreground">
                    Listing the {SIDE_LIST_LIMIT} most recent reports. Select a marker on the map to inspect it.
                  </p>
                ) : null}
              </div>
            </div>
          </div>
        </div>
      ) : null}
    </div>
  );
}
