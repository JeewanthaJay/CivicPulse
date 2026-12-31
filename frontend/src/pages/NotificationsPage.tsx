import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Bell, CheckCheck } from 'lucide-react';
import { toast } from 'sonner';
import { NotificationRow } from '@/components/common/NotificationRow';
import { PageHeader } from '@/components/common/PageHeader';
import { EmptyState, ErrorState, ListSkeleton } from '@/components/common/States';
import { Button } from '@/components/ui/button';
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { NOTIFICATION_RECEIVED_EVENT, NOTIFICATIONS_CHANGED_EVENT, useNotifications } from '@/contexts/NotificationContext';
import { errorMessage } from '@/lib/api';
import { notificationsApi } from '@/lib/endpoints';
import type { Notification } from '@/lib/types';
import { cn } from '@/lib/utils';

const PAGE_SIZE = 20;

export function NotificationsPage() {
  const navigate = useNavigate();
  const { unreadCount, markRead, markAllRead } = useNotifications();

  const [unreadOnly, setUnreadOnly] = useState(false);
  const [pagesLoaded, setPagesLoaded] = useState(1);
  const pagesLoadedRef = useRef(1);
  pagesLoadedRef.current = pagesLoaded;

  const [items, setItems] = useState<Notification[]>([]);
  const [meta, setMeta] = useState({ totalCount: 0, hasMore: false });
  const [loading, setLoading] = useState(true);
  const [loadingMore, setLoadingMore] = useState(false);
  const [markingAll, setMarkingAll] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [reloadToken, setReloadToken] = useState(0);

  // Loads pages 1..N so a refresh keeps everything the user has already expanded.
  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);
    const pageCount = Math.max(1, pagesLoadedRef.current);

    (async () => {
      try {
        const results = await Promise.all(
          Array.from({ length: pageCount }, (_, index) => notificationsApi.list({ unreadOnly, page: index + 1, pageSize: PAGE_SIZE })),
        );
        if (cancelled) return;
        const last = results[results.length - 1];
        setItems(results.flatMap((result) => result.items));
        setMeta({ totalCount: last?.totalCount ?? 0, hasMore: last?.hasMore ?? false });
      } catch (caught) {
        if (!cancelled) setError(errorMessage(caught, 'Unable to load your notifications right now.'));
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [unreadOnly, reloadToken]);

  // Refresh when notifications are marked read here or in another tab, and when a realtime notification arrives.
  useEffect(() => {
    const bump = () => setReloadToken((token) => token + 1);
    window.addEventListener(NOTIFICATIONS_CHANGED_EVENT, bump);
    window.addEventListener(NOTIFICATION_RECEIVED_EVENT, bump);
    return () => {
      window.removeEventListener(NOTIFICATIONS_CHANGED_EVENT, bump);
      window.removeEventListener(NOTIFICATION_RECEIVED_EVENT, bump);
    };
  }, []);

  const handleTabChange = (value: string) => {
    const nextUnreadOnly = value === 'unread';
    if (nextUnreadOnly === unreadOnly) return;
    pagesLoadedRef.current = 1;
    setPagesLoaded(1);
    setUnreadOnly(nextUnreadOnly);
    setItems([]);
    setMeta({ totalCount: 0, hasMore: false });
  };

  const retry = () => setReloadToken((token) => token + 1);

  const loadMore = async () => {
    setLoadingMore(true);
    try {
      const nextPage = pagesLoadedRef.current + 1;
      const result = await notificationsApi.list({ unreadOnly, page: nextPage, pageSize: PAGE_SIZE });
      setItems((previous) => {
        const known = new Set(previous.map((item) => item.id));
        return [...previous, ...result.items.filter((item) => !known.has(item.id))];
      });
      setMeta({ totalCount: result.totalCount, hasMore: result.hasMore });
      pagesLoadedRef.current = nextPage;
      setPagesLoaded(nextPage);
    } catch (caught) {
      toast.error(errorMessage(caught, 'Unable to load more notifications.'));
    } finally {
      setLoadingMore(false);
    }
  };

  const openNotification = async (notification: Notification) => {
    if (!notification.isRead) {
      try {
        await markRead(notification.id);
      } catch (caught) {
        toast.error(errorMessage(caught, 'Unable to mark the notification as read.'));
      }
    }
    if (notification.issueId) {
      navigate(`/issues/${notification.issueId}`);
    }
  };

  const handleMarkAll = async () => {
    setMarkingAll(true);
    try {
      await markAllRead();
      toast.success('All notifications marked as read.');
    } catch (caught) {
      toast.error(errorMessage(caught, 'Unable to mark all notifications as read.'));
    } finally {
      setMarkingAll(false);
    }
  };

  return (
    <div className="mx-auto max-w-4xl">
      <PageHeader
        title="Notifications"
        description="Status changes, assignments and comments on the issues you are involved with."
        actions={
          <Button variant="outline" onClick={() => void handleMarkAll()} loading={markingAll} disabled={unreadCount === 0}>
            {!markingAll ? <CheckCheck /> : null}
            Mark all as read
          </Button>
        }
      />

      <Tabs value={unreadOnly ? 'unread' : 'all'} onValueChange={handleTabChange}>
        <TabsList>
          <TabsTrigger value="all">All notifications</TabsTrigger>
          <TabsTrigger value="unread">
            Unread
            {unreadCount > 0 ? (
              <span className="ml-0.5 inline-flex min-w-5 items-center justify-center rounded-full bg-primary px-1.5 text-[11px] font-bold leading-5 text-primary-foreground">
                {unreadCount > 99 ? '99+' : unreadCount}
              </span>
            ) : null}
          </TabsTrigger>
        </TabsList>
      </Tabs>

      <div className="mt-4">
        {error && items.length === 0 ? (
          <ErrorState message={error} onRetry={retry} />
        ) : loading && items.length === 0 ? (
          <ListSkeleton rows={5} />
        ) : items.length === 0 ? (
          <EmptyState
            icon={unreadOnly ? CheckCheck : Bell}
            title={unreadOnly ? "You're all caught up" : 'No notifications yet'}
            description={
              unreadOnly
                ? 'There are no unread notifications. Switch to "All notifications" to see what you have already read.'
                : 'Updates about your reports, assignments and comments will appear here.'
            }
          />
        ) : (
          <>
            {error ? <p className="mb-3 text-xs font-medium text-destructive">{error}</p> : null}
            <div className={cn('space-y-2 transition-opacity', loading && 'opacity-60')} aria-busy={loading}>
              {items.map((notification) => (
                <NotificationRow key={notification.id} notification={notification} onActivate={() => void openNotification(notification)} />
              ))}
            </div>
            <div className="mt-5 flex flex-col items-center gap-3">
              {meta.hasMore ? (
                <>
                  <p className="text-xs text-muted-foreground">
                    Showing {items.length} of {meta.totalCount}
                  </p>
                  <Button variant="outline" onClick={() => void loadMore()} loading={loadingMore}>
                    Load older notifications
                  </Button>
                </>
              ) : (
                <p className="text-xs text-muted-foreground">
                  Showing all {meta.totalCount} {meta.totalCount === 1 ? 'notification' : 'notifications'}
                </p>
              )}
            </div>
          </>
        )}
      </div>
    </div>
  );
}
