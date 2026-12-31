import { Skeleton } from '@/components/ui/feedback';

/** Placeholder layout shown while a dashboard loads for the first time. */
export function DashboardSkeleton({ stats = 4 }: { stats?: number }) {
  return (
    <div className="space-y-5" role="status" aria-label="Loading dashboard">
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        {Array.from({ length: stats }).map((_, index) => (
          <div key={index} className="rounded-xl border bg-card p-5 shadow-card">
            <div className="flex items-start justify-between">
              <div className="flex-1 space-y-2.5">
                <Skeleton className="h-3 w-24" />
                <Skeleton className="h-7 w-16" />
              </div>
              <Skeleton className="size-10 rounded-xl" />
            </div>
            <Skeleton className="mt-4 h-3 w-40" />
          </div>
        ))}
      </div>
      <div className="grid gap-5 xl:grid-cols-3">
        <div className="rounded-xl border bg-card p-5 shadow-card xl:col-span-2">
          <Skeleton className="h-4 w-36" />
          <Skeleton className="mt-4 h-64 w-full" />
        </div>
        <div className="rounded-xl border bg-card p-5 shadow-card">
          <Skeleton className="h-4 w-32" />
          <div className="mt-5 flex items-center gap-5">
            <Skeleton className="size-40 rounded-full" />
            <div className="flex-1 space-y-2.5">
              {Array.from({ length: 6 }).map((_, index) => (
                <Skeleton key={index} className="h-3 w-full" />
              ))}
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}
