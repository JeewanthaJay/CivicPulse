import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import { useNavigate } from 'react-router-dom';
import {
  HubConnectionBuilder,
  LogLevel,
  type HubConnection,
} from '@microsoft/signalr';
import { toast } from 'sonner';
import { useAuth } from '@/contexts/AuthContext';
import { api, API_PREFIX, getAccessToken } from '@/lib/api';
import type { Notification, NotificationPage } from '@/lib/types';

/** Fired after a notification is read (here or on another tab) so lists can refresh. */
export const NOTIFICATIONS_CHANGED_EVENT = 'civicpulse:notifications-changed';
/** Fired when a realtime notification arrives, so open pages can refresh their data. */
export const NOTIFICATION_RECEIVED_EVENT = 'civicpulse:notification-received';

// VITE_SIGNALR_URL optionally points the realtime hub at a different origin than the REST API.
// This is useful when /api is reverse-proxied (so the refresh cookie stays first-party) but the
// proxy does not support WebSocket upgrades, so the hub connects directly to the backend instead.
const HUB_URL = import.meta.env.VITE_SIGNALR_URL?.replace(/\/+$/, '') || `${API_PREFIX.replace(/\/api\/v1$/, '')}/hubs/notifications`;

interface NotificationContextValue {
  unreadCount: number;
  connected: boolean;
  refreshUnread: () => Promise<void>;
  markRead: (id: string) => Promise<void>;
  markAllRead: () => Promise<void>;
}

const NotificationContext = createContext<NotificationContextValue | null>(null);

export function NotificationProvider({ children }: { children: ReactNode }) {
  const { user, status } = useAuth();
  const navigate = useNavigate();
  const [unreadCount, setUnreadCount] = useState(0);
  const [connected, setConnected] = useState(false);
  const navigateRef = useRef(navigate);
  navigateRef.current = navigate;

  const refreshUnread = useCallback(async () => {
    try {
      const page = await api.get<NotificationPage>('/notifications?page=1&pageSize=1');
      setUnreadCount(page.unreadCount);
    } catch {
      // Keep the last known badge count; the page-level error handling covers hard failures.
    }
  }, []);

  // Load the unread badge whenever a user signs in; clear it on sign out.
  const userId = user?.id ?? null;
  useEffect(() => {
    if (!userId) {
      setUnreadCount(0);
      return;
    }
    void refreshUnread();
  }, [userId, refreshUnread]);

  // Realtime notifications over SignalR. The connection authenticates with the in-memory access token.
  useEffect(() => {
    if (!userId || status !== 'authenticated') {
      setConnected(false);
      return;
    }

    let disposed = false;
    const connection: HubConnection = new HubConnectionBuilder()
      .withUrl(HUB_URL, {
        accessTokenFactory: () => getAccessToken() ?? '',
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.Warning)
      .build();

    connection.on('ReceiveNotification', (notification: Notification) => {
      if (disposed) return;
      if (!notification.isRead) {
        setUnreadCount((count) => count + 1);
      }

      window.dispatchEvent(new CustomEvent<Notification>(NOTIFICATION_RECEIVED_EVENT, { detail: notification }));

      toast(notification.title, {
        description: notification.message,
        action: notification.issueId
          ? {
              label: 'View issue',
              onClick: () => navigateRef.current(`/issues/${notification.issueId}`),
            }
          : undefined,
      });
    });

    connection.onreconnecting(() => {
      if (!disposed) setConnected(false);
    });
    connection.onreconnected(() => {
      if (!disposed) setConnected(true);
    });
    connection.onclose(() => {
      if (!disposed) setConnected(false);
    });

    connection
      .start()
      .then(() => {
        if (!disposed) setConnected(true);
      })
      .catch(() => {
        if (!disposed) setConnected(false);
      });

    return () => {
      disposed = true;
      setConnected(false);
      void connection.stop().catch(() => undefined);
    };
  }, [userId, status]);

  // Keep the badge in sync when another tab reads notifications.
  useEffect(() => {
    const handleChanged = () => void refreshUnread();
    window.addEventListener(NOTIFICATIONS_CHANGED_EVENT, handleChanged);
    return () => window.removeEventListener(NOTIFICATIONS_CHANGED_EVENT, handleChanged);
  }, [refreshUnread]);

  const markRead = useCallback(async (id: string) => {
    const updated = await api.put<Notification>(`/notifications/${id}/read`);
    if (!updated.isRead) return;
    await refreshUnread();
    window.dispatchEvent(new CustomEvent(NOTIFICATIONS_CHANGED_EVENT));
  }, [refreshUnread]);

  const markAllRead = useCallback(async () => {
    await api.put<void>('/notifications/read-all');
    setUnreadCount(0);
    window.dispatchEvent(new CustomEvent(NOTIFICATIONS_CHANGED_EVENT));
  }, []);

  const value = useMemo<NotificationContextValue>(
    () => ({ unreadCount, connected, refreshUnread, markRead, markAllRead }),
    [unreadCount, connected, refreshUnread, markRead, markAllRead],
  );

  return <NotificationContext.Provider value={value}>{children}</NotificationContext.Provider>;
}

export function useNotifications(): NotificationContextValue {
  const context = useContext(NotificationContext);
  if (!context) {
    throw new Error('useNotifications must be used inside <NotificationProvider>.');
  }
  return context;
}
