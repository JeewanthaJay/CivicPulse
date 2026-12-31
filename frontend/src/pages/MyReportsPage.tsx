import { IssueBrowser } from '@/components/issues/IssueBrowser';

/** A citizen's own reports, with the same filtering and sorting as the staff-facing issue list. */
export function MyReportsPage() {
  return <IssueBrowser variant="my-reports" />;
}
