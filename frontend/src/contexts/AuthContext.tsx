import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from 'react';
import { toast } from 'sonner';
import { authApi, refreshSession, SESSION_EXPIRED_EVENT, setAccessToken } from '@/lib/api';
import type { Role, UserProfile } from '@/lib/types';

export type AuthStatus = 'loading' | 'authenticated' | 'anonymous';

export interface RegisterInput {
  firstName: string;
  lastName: string;
  email: string;
  password: string;
  phoneNumber?: string;
}

interface AuthContextValue {
  user: UserProfile | null;
  status: AuthStatus;
  login: (email: string, password: string) => Promise<UserProfile>;
  register: (input: RegisterInput) => Promise<UserProfile>;
  logout: () => Promise<void>;
  updateUser: (user: UserProfile) => void;
  refreshUser: () => Promise<void>;
  hasRole: (...roles: Role[]) => boolean;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserProfile | null>(null);
  const [status, setStatus] = useState<AuthStatus>('loading');

  // Restore the session on first load using the HttpOnly refresh cookie (access tokens are memory-only).
  useEffect(() => {
    let cancelled = false;

    (async () => {
      const restored = await refreshSession();
      if (cancelled) return;
      if (restored) {
        setUser(restored.user);
        setStatus('authenticated');
      } else {
        setUser(null);
        setStatus('anonymous');
      }
    })();

    return () => {
      cancelled = true;
    };
  }, []);

  // The API layer fires this event when a request is rejected with 401 and the refresh cookie is no longer valid.
  useEffect(() => {
    const handleExpired = () => {
      setUser((current) => {
        if (current) {
          toast.error('Your session has expired', { description: 'Please sign in again to continue.' });
        }
        return null;
      });
      setStatus('anonymous');
      setAccessToken(null);
    };

    window.addEventListener(SESSION_EXPIRED_EVENT, handleExpired);
    return () => window.removeEventListener(SESSION_EXPIRED_EVENT, handleExpired);
  }, []);

  const login = useCallback(async (email: string, password: string) => {
    const response = await authApi.login(email.trim(), password);
    setAccessToken(response.accessToken);
    setUser(response.user);
    setStatus('authenticated');
    return response.user;
  }, []);

  const register = useCallback(async (input: RegisterInput) => {
    const response = await authApi.register({
      ...input,
      email: input.email.trim(),
      phoneNumber: input.phoneNumber?.trim() ? input.phoneNumber.trim() : undefined,
    });
    setAccessToken(response.accessToken);
    setUser(response.user);
    setStatus('authenticated');
    return response.user;
  }, []);

  const logout = useCallback(async () => {
    await authApi.logout();
    setUser(null);
    setStatus('anonymous');
  }, []);

  const updateUser = useCallback((next: UserProfile) => {
    setUser(next);
  }, []);

  const refreshUser = useCallback(async () => {
    try {
      const profile = await authApi.me();
      setUser(profile);
    } catch {
      // A failed profile refresh is handled by the API layer (401 -> refresh -> session expired event).
    }
  }, []);

  const hasRole = useCallback(
    (...roles: Role[]) => (user ? roles.includes(user.role) : false),
    [user],
  );

  const value = useMemo<AuthContextValue>(
    () => ({ user, status, login, register, logout, updateUser, refreshUser, hasRole }),
    [user, status, login, register, logout, updateUser, refreshUser, hasRole],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error('useAuth must be used inside <AuthProvider>.');
  }
  return context;
}
