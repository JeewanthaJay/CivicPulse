import { IssueBrowser } from '@/components/issues/IssueBrowser';

/** Shared issue list for staff (assigned to me), department managers (own department + triage) and admins (all). */
export function IssuesPage() {
  return <IssueBrowser variant="all" />;
}
