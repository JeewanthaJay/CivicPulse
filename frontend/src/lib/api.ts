import type { AuthResponse, UserProfile } from './types';

const API_BASE = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '');
export const API_PREFIX = `${API_BASE}/api/v1`;

/** Dispatched on window when an authenticated request fails and the refresh cookie can no longer restore the session. */
export const SESSION_EXPIRED_EVENT = 'civicpulse:session-expired';

// The access token intentionally lives only in memory. A page refresh restores the session through the
// HttpOnly refresh cookie, which keeps the long-lived credential out of reach of scripts.
let accessToken: string | null = null;
let refreshInFlight: Promise<AuthResponse | null> | null = null;

export function getAccessToken(): string | null {
  return accessToken;
}

export function setAccessToken(token: string | null): void {
  accessToken = token;
}

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

export class ApiError extends Error {
  readonly status: number;
  readonly title: string;
  readonly detail?: string;
  readonly errors?: Record<string, string[]>;
  readonly traceId?: string;

  constructor(status: number, problem: ProblemDetails | undefined, fallbackTitle: string) {
    const firstFieldError = problem?.errors ? Object.values(problem.errors).flat()[0] : undefined;
    const message =
      problem?.detail ||
      firstFieldError ||
      problem?.title ||
      fallbackTitle ||
      'Something went wrong. Please try again.';
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.title = problem?.title || fallbackTitle || 'Request failed';
    this.detail = problem?.detail;
    this.errors = problem?.errors;
    this.traceId = problem?.traceId;
  }

  /** First validation message associated with a form field, if any. */
  fieldError(field: string): string | undefined {
    if (!this.errors) return undefined;
    const key = Object.keys(this.errors).find((candidate) => candidate.toLowerCase() === field.toLowerCase());
    return key ? this.errors[key]?.[0] : undefined;
  }

  get isNetworkError(): boolean {
    return this.status === 0;
  }
}

export function isApiError(error: unknown): error is ApiError {
  return error instanceof ApiError;
}

/** Returns a human-friendly message for any thrown value. */
export function errorMessage(error: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (isApiError(error)) return error.message;
  if (error instanceof Error && error.message) return error.message;
  return fallback;
}

function isPublicAuthPath(path: string): boolean {
  return /^\/auth\/(login|register|refresh|logout|forgot-password|reset-password)(\?|$)/.test(path);
}

async function parseProblem(response: Response): Promise<ProblemDetails | undefined> {
  const contentType = response.headers.get('content-type') ?? '';
  if (!contentType.includes('json')) return undefined;
  try {
    return (await response.json()) as ProblemDetails;
  } catch {
    return undefined;
  }
}

/**
 * Exchanges the HttpOnly refresh cookie for a fresh access token. Concurrent callers share one request,
 * which also keeps the refresh endpoint well inside its rate limit.
 */
export function refreshSession(): Promise<AuthResponse | null> {
  if (!refreshInFlight) {
    const attempt = (async (): Promise<AuthResponse | null> => {
      try {
        const response = await fetch(`${API_PREFIX}/auth/refresh`, {
          method: 'POST',
          credentials: 'include',
          headers: { 'Content-Type': 'application/json' },
          body: '{}',
        });
        if (!response.ok) {
          accessToken = null;
          return null;
        }
        const data = (await response.json()) as AuthResponse;
        accessToken = data.accessToken;
        return data;
      } catch {
        accessToken = null;
        return null;
      }
    })();
    refreshInFlight = attempt;
    void attempt.finally(() => {
      if (refreshInFlight === attempt) refreshInFlight = null;
    });
  }
  return refreshInFlight;
}

export interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  body?: unknown;
  /** Attach the bearer token. Defaults to true. */
  auth?: boolean;
  /** Internal: prevents more than one refresh-and-retry cycle per request. */
  retried?: boolean;
  signal?: AbortSignal;
  headers?: Record<string, string>;
}

async function performRequest<T>(path: string, options: RequestOptions): Promise<T> {
  const { method = 'GET', body, auth = true, retried = false, signal, headers = {} } = options;
  const requestHeaders: Record<string, string> = { Accept: 'application/json', ...headers };
  let requestBody: BodyInit | undefined;

  if (body instanceof FormData) {
    requestBody = body;
  } else if (body !== undefined) {
    requestHeaders['Content-Type'] = 'application/json';
    requestBody = JSON.stringify(body);
  }

  const token = auth ? accessToken : null;
  if (token) {
    requestHeaders.Authorization = `Bearer ${token}`;
  }

  let response: Response;
  try {
    response = await fetch(`${API_PREFIX}${path}`, {
      method,
      headers: requestHeaders,
      body: requestBody,
      credentials: 'include',
      signal,
    });
  } catch (cause) {
    if (cause instanceof DOMException && cause.name === 'AbortError') throw cause;
    throw new ApiError(0, undefined, 'Unable to reach the CivicPulse server. Check your connection and try again.');
  }

  if (response.status === 401 && auth && !retried && !isPublicAuthPath(path)) {
    const hadSession = accessToken !== null;
    const refreshed = await refreshSession();
    if (refreshed) {
      return performRequest<T>(path, { ...options, retried: true });
    }
    if (hadSession) {
      window.dispatchEvent(new CustomEvent(SESSION_EXPIRED_EVENT));
    }
  }

  if (response.status === 204) {
    return undefined as T;
  }

  if (!response.ok) {
    const problem = await parseProblem(response);
    throw new ApiError(response.status, problem, response.statusText);
  }

  const contentType = response.headers.get('content-type') ?? '';
  if (!contentType.includes('json')) {
    return (await response.text()) as unknown as T;
  }

  return (await response.json()) as T;
}

export function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  return performRequest<T>(path, options);
}

export const api = {
  get: <T>(path: string, options?: Omit<RequestOptions, 'method' | 'body'>) =>
    performRequest<T>(path, { ...options, method: 'GET' }),
  post: <T>(path: string, body?: unknown, options?: Omit<RequestOptions, 'method' | 'body'>) =>
    performRequest<T>(path, { ...options, method: 'POST', body }),
  put: <T>(path: string, body?: unknown, options?: Omit<RequestOptions, 'method' | 'body'>) =>
    performRequest<T>(path, { ...options, method: 'PUT', body }),
  delete: <T>(path: string, options?: Omit<RequestOptions, 'method' | 'body'>) =>
    performRequest<T>(path, { ...options, method: 'DELETE' }),
};

/** Builds a query string, omitting empty, null and undefined values. */
export function buildQuery(params: Record<string, string | number | boolean | null | undefined>): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value === null || value === undefined) continue;
    if (typeof value === 'string' && value.trim() === '') continue;
    search.set(key, String(value));
  }
  const query = search.toString();
  return query ? `?${query}` : '';
}

export const authApi = {
  login: (email: string, password: string) =>
    api.post<AuthResponse>('/auth/login', { email, password }, { auth: false }),
  register: (payload: { firstName: string; lastName: string; email: string; password: string; phoneNumber?: string }) =>
    api.post<AuthResponse>('/auth/register', payload, { auth: false }),
  refresh: () => refreshSession(),
  logout: async (): Promise<void> => {
    try {
      await fetch(`${API_PREFIX}/auth/logout`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: '{}',
      });
    } catch {
      // Signing out locally must succeed even if the server is unreachable.
    } finally {
      accessToken = null;
    }
  },
  me: () => api.get<UserProfile>('/auth/me'),
  updateProfile: (payload: { firstName: string; lastName: string; phoneNumber?: string | null }) =>
    api.put<UserProfile>('/auth/profile', payload),
  changePassword: (payload: { currentPassword: string; newPassword: string }) =>
    api.post<{ message: string }>('/auth/change-password', payload),
  forgotPassword: (email: string) =>
    api.post<{ message: string; resetLink?: string | null }>('/auth/forgot-password', { email }, { auth: false }),
  resetPassword: (payload: { email: string; token: string; newPassword: string }) =>
    api.post<{ message: string }>('/auth/reset-password', payload, { auth: false }),
};
