import {
  Area,
  AreaChart,
  CartesianGrid,
  Cell,
  Pie,
  PieChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import type { MonthlyTrend, StatusCount } from '@/lib/types';
import { cn, monthLabel, STATUS_META, STATUS_ORDER } from '@/lib/utils';

const tooltipStyle = {
  borderRadius: 12,
  border: '1px solid var(--border)',
  background: 'var(--card)',
  color: 'var(--foreground)',
  fontSize: 12,
  boxShadow: 'var(--shadow-elevated)',
} as const;

/** Reported vs resolved issues per month (real data from the dashboard endpoints). */
export function TrendChart({ data, height = 260 }: { data: MonthlyTrend[]; height?: number }) {
  const chartData = data.map((entry) => ({
    name: monthLabel(entry.year, entry.month),
    Reported: entry.reported,
    Resolved: entry.resolved,
  }));

  if (chartData.length === 0) {
    return <p className="grid h-40 place-items-center text-sm text-muted-foreground">No trend data yet.</p>;
  }

  return (
    <div style={{ width: '100%', height }} role="img" aria-label="Monthly reported and resolved issues chart">
      <ResponsiveContainer width="100%" height="100%">
        <AreaChart data={chartData} margin={{ top: 8, right: 8, left: -18, bottom: 0 }}>
          <defs>
            <linearGradient id="reportedFill" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor="#3b5bdb" stopOpacity={0.28} />
              <stop offset="100%" stopColor="#3b5bdb" stopOpacity={0.02} />
            </linearGradient>
            <linearGradient id="resolvedFill" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor="#10b981" stopOpacity={0.28} />
              <stop offset="100%" stopColor="#10b981" stopOpacity={0.02} />
            </linearGradient>
          </defs>
          <CartesianGrid strokeDasharray="3 3" vertical={false} stroke="var(--border)" />
          <XAxis dataKey="name" tickLine={false} axisLine={false} tick={{ fontSize: 11, fill: 'var(--muted-foreground)' }} interval="preserveStartEnd" />
          <YAxis allowDecimals={false} tickLine={false} axisLine={false} tick={{ fontSize: 11, fill: 'var(--muted-foreground)' }} width={40} />
          <Tooltip contentStyle={tooltipStyle} cursor={{ stroke: 'var(--border)' }} />
          <Area type="monotone" dataKey="Reported" stroke="#3b5bdb" strokeWidth={2} fill="url(#reportedFill)" dot={false} activeDot={{ r: 3 }} />
          <Area type="monotone" dataKey="Resolved" stroke="#10b981" strokeWidth={2} fill="url(#resolvedFill)" dot={false} activeDot={{ r: 3 }} />
        </AreaChart>
      </ResponsiveContainer>
      <div className="mt-2 flex items-center justify-center gap-5 text-xs text-muted-foreground">
        <span className="inline-flex items-center gap-1.5">
          <span className="size-2.5 rounded-full bg-[#3b5bdb]" aria-hidden="true" /> Reported
        </span>
        <span className="inline-flex items-center gap-1.5">
          <span className="size-2.5 rounded-full bg-emerald-500" aria-hidden="true" /> Resolved
        </span>
      </div>
    </div>
  );
}

/** Donut of issues by workflow status. Zero-count statuses are omitted from the chart but kept in the legend. */
export function StatusDonut({ data }: { data: StatusCount[] }) {
  const counts = new Map(data.map((entry) => [entry.status, entry.count]));
  const total = data.reduce((sum, entry) => sum + entry.count, 0);
  const slices = STATUS_ORDER.filter((status) => (counts.get(status) ?? 0) > 0).map((status) => ({
    name: STATUS_META[status].label,
    value: counts.get(status) ?? 0,
    color: STATUS_META[status].hex,
  }));

  if (total === 0) {
    return <p className="grid h-48 place-items-center text-sm text-muted-foreground">No issues yet.</p>;
  }

  return (
    <div className="flex flex-col items-center gap-4 sm:flex-row sm:items-center">
      <div className="relative h-44 w-44 shrink-0" role="img" aria-label="Issues by status">
        <ResponsiveContainer width="100%" height="100%">
          <PieChart>
            <Pie data={slices} dataKey="value" nameKey="name" innerRadius={54} outerRadius={82} paddingAngle={2} strokeWidth={0}>
              {slices.map((slice) => (
                <Cell key={slice.name} fill={slice.color} />
              ))}
            </Pie>
            <Tooltip contentStyle={tooltipStyle} />
          </PieChart>
        </ResponsiveContainer>
        <div className="pointer-events-none absolute inset-0 grid place-items-center">
          <div className="text-center">
            <p className="text-2xl font-bold leading-none text-foreground tabular-nums">{total}</p>
            <p className="mt-1 text-[11px] font-medium tracking-wide text-muted-foreground uppercase">Issues</p>
          </div>
        </div>
      </div>
      <ul className="grid w-full flex-1 grid-cols-1 gap-x-4 gap-y-1.5 text-sm sm:grid-cols-2">
        {STATUS_ORDER.map((status) => {
          const count = counts.get(status) ?? 0;
          return (
            <li key={status} className={cn('flex items-center justify-between gap-2', count === 0 && 'opacity-45')}>
              <span className="inline-flex items-center gap-2 text-muted-foreground">
                <span className="size-2.5 rounded-full" style={{ backgroundColor: STATUS_META[status].hex }} aria-hidden="true" />
                {STATUS_META[status].label}
              </span>
              <span className="font-semibold text-foreground tabular-nums">{count}</span>
            </li>
          );
        })}
      </ul>
    </div>
  );
}

export interface BarListItem {
  label: string;
  value: number;
  color?: string;
  hint?: string;
}

/** Lightweight horizontal bar list for category / area breakdowns. */
export function BarList({ items, emptyLabel = 'No data yet.', valueSuffix = '' }: { items: BarListItem[]; emptyLabel?: string; valueSuffix?: string }) {
  if (items.length === 0 || items.every((item) => item.value === 0)) {
    return <p className="py-8 text-center text-sm text-muted-foreground">{emptyLabel}</p>;
  }

  const max = Math.max(...items.map((item) => item.value), 1);

  return (
    <ul className="space-y-3.5">
      {items.map((item) => (
        <li key={item.label}>
          <div className="mb-1.5 flex items-baseline justify-between gap-3 text-sm">
            <span className="truncate font-medium text-foreground" title={item.label}>
              {item.label}
              {item.hint ? <span className="ml-2 text-xs font-normal text-muted-foreground">{item.hint}</span> : null}
            </span>
            <span className="shrink-0 font-semibold text-foreground tabular-nums">
              {item.value}
              {valueSuffix}
            </span>
          </div>
          <div
            className="h-2 w-full overflow-hidden rounded-full bg-muted"
            role="progressbar"
            aria-label={item.label}
            aria-valuenow={item.value}
            aria-valuemin={0}
            aria-valuemax={max}
          >
            <div
              className="h-full rounded-full transition-[width] duration-500"
              style={{ width: `${Math.max(3, (item.value / max) * 100)}%`, backgroundColor: item.color ?? '#3b5bdb' }}
            />
          </div>
        </li>
      ))}
    </ul>
  );
}
