import { useEffect, useRef } from 'react';
import { NOTIFICATION_RECEIVED_EVENT } from '@/contexts/NotificationContext';
import type { Notification } from '@/lib/types';

/**
 * Re-runs `callback` (debounced) whenever a realtime notification arrives, so dashboards, lists and the open
 * issue stay in sync without polling.
 *
 * @param issueId `undefined` refreshes on any notification, a string refreshes only for that issue, and
 *                `null` disables realtime refreshing entirely.
 */
export function useRealtimeRefresh(callback: () => void, issueId?: string | null): void {
  const callbackRef = useRef(callback);
  callbackRef.current = callback;
  const issueIdRef = useRef<string | null | undefined>(issueId);
  issueIdRef.current = issueId;

  useEffect(() => {
    let timer: ReturnType<typeof setTimeout> | undefined;

    const handle = (event: Event) => {
      if (issueIdRef.current === null) return;
      const notification = (event as CustomEvent<Notification>).detail;
      if (!notification) return;
      if (typeof issueIdRef.current === 'string' && notification.issueId !== issueIdRef.current) return;

      if (timer) clearTimeout(timer);
      timer = setTimeout(() => {
        callbackRef.current();
      }, 350);
    };

    window.addEventListener(NOTIFICATION_RECEIVED_EVENT, handle);
    return () => {
      window.removeEventListener(NOTIFICATION_RECEIVED_EVENT, handle);
      if (timer) clearTimeout(timer);
    };
  }, []);
}
