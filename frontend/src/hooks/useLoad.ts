import { useCallback, useEffect, useRef, useState } from 'react';
import { useRealtimeRefresh } from '@/hooks/useRealtimeRefresh';
import { errorMessage } from '@/lib/api';

export interface LoadState<T> {
  data: T | null;
  loading: boolean;
  error: string | null;
  /** Re-runs the loader, keeping the previous data visible until the new result arrives. */
  reload: () => void;
}

/**
 * Small data-loading helper for read-only page sections: runs `load` on mount, exposes loading/error state
 * and can optionally re-run whenever a realtime notification arrives.
 */
export function useLoad<T>(
  load: () => Promise<T>,
  options: { refreshOnNotification?: boolean; depsKey?: string } = {},
): LoadState<T> {
  const loadRef = useRef(load);
  loadRef.current = load;
  const depsKey = options.depsKey ?? '';

  const [data, setData] = useState<T | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [token, setToken] = useState(0);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);

    loadRef
      .current()
      .then((result) => {
        if (!cancelled) setData(result);
      })
      .catch((caught: unknown) => {
        if (!cancelled) setError(errorMessage(caught, 'Unable to load this information right now.'));
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });

    return () => {
      cancelled = true;
    };
  }, [token, depsKey]);

  const reload = useCallback(() => setToken((value) => value + 1), []);
  useRealtimeRefresh(reload, options.refreshOnNotification ? undefined : null);

  return { data, loading, error, reload };
}
