import { api, buildQuery } from './api';
import type {
  AdminCategory,
  AdminDashboard,
  AdminUser,
  Assignment,
  AssignmentCandidate,
  AuditLog,
  Category,
  CitizenDashboard,
  CreateIssueResult,
  Department,
  DuplicateCandidate,
  IssueComment,
  IssueDetail,
  IssueHistory,
  IssueMap,
  IssuePriority,
  IssueStatus,
  IssueSummary,
  ManagerDashboard,
  NotificationPage,
  PagedResult,
  Role,
  StaffDashboard,
  SystemSetting,
} from './types';

// ---------------------------------------------------------------------------
// Issues
// ---------------------------------------------------------------------------

export type IssueListParams = {
  page?: number;
  pageSize?: number;
  status?: IssueStatus | '';
  categoryId?: string;
  priority?: IssuePriority | '';
  departmentId?: string;
  assignedToId?: string;
  search?: string;
  from?: string;
  to?: string;
  sortBy?: string;
  sortDirection?: 'asc' | 'desc' | '';
};

export type IssueMapParams = {
  categoryId?: string;
  status?: IssueStatus | '';
  from?: string;
  to?: string;
};

export type CreateIssuePayload = {
  title: string;
  description: string;
  categoryId: string;
  priority: IssuePriority;
  latitude: number;
  longitude: number;
  address: string;
};

export type CheckDuplicatesPayload = {
  categoryId: string;
  latitude: number;
  longitude: number;
  title: string;
  description: string;
};

export const issuesApi = {
  list: (params: IssueListParams) => api.get<PagedResult<IssueSummary>>(`/issues${buildQuery({ ...params, pageSize: params.pageSize ?? 10 })}`),
  get: (id: string) => api.get<IssueDetail>(`/issues/${id}`),
  create: (payload: CreateIssuePayload) => api.post<CreateIssueResult>('/issues', payload),
  update: (id: string, payload: { title: string; description: string; categoryId: string; priority: IssuePriority }) =>
    api.put<IssueDetail>(`/issues/${id}`, payload),
  uploadImages: (id: string, files: File[]) => {
    const form = new FormData();
    for (const file of files) form.append('files', file);
    return api.post<IssueDetail>(`/issues/${id}/images`, form);
  },
  history: (id: string) => api.get<IssueHistory[]>(`/issues/${id}/history`),
  comments: (id: string) => api.get<IssueComment[]>(`/issues/${id}/comments`),
  addComment: (id: string, body: string, isInternal: boolean) =>
    api.post<IssueComment>(`/issues/${id}/comments`, { body, isInternal }),
  changeStatus: (id: string, newStatus: IssueStatus, remarks?: string) =>
    api.post<IssueDetail>(`/issues/${id}/status`, { newStatus, remarks: remarks?.trim() ? remarks.trim() : null }),
  confirmResolution: (id: string) => api.post<IssueDetail>(`/issues/${id}/confirm-resolution`),
  duplicates: (id: string) => api.get<DuplicateCandidate[]>(`/issues/${id}/duplicates`),
  map: (params: IssueMapParams) => api.get<IssueMap>(`/issues/map${buildQuery({ ...params })}`),
  checkDuplicates: (payload: CheckDuplicatesPayload) => api.post<DuplicateCandidate[]>('/issues/check-duplicates', payload),
};

// ---------------------------------------------------------------------------
// Assignments
// ---------------------------------------------------------------------------

export type AssignmentListParams = {
  page?: number;
  pageSize?: number;
  issueId?: string;
  departmentId?: string;
  assignedToId?: string;
  activeOnly?: boolean;
};

export type CreateAssignmentPayload = {
  issueId: string;
  departmentId: string;
  assignedToId: string;
  remarks?: string | null;
};

export type UpdateAssignmentPayload = {
  departmentId: string;
  assignedToId: string;
  remarks?: string | null;
};

export const assignmentsApi = {
  list: (params: AssignmentListParams) => api.get<PagedResult<Assignment>>(`/assignments${buildQuery({ ...params, pageSize: params.pageSize ?? 10 })}`),
  staff: (departmentId?: string) => api.get<AssignmentCandidate[]>(`/assignments/staff${buildQuery({ departmentId })}`),
  create: (payload: CreateAssignmentPayload) => api.post<Assignment>('/assignments', payload),
  update: (id: string, payload: UpdateAssignmentPayload) => api.put<Assignment>(`/assignments/${id}`, payload),
};

// ---------------------------------------------------------------------------
// Dashboards
// ---------------------------------------------------------------------------

export const dashboardApi = {
  citizen: () => api.get<CitizenDashboard>('/dashboard/citizen'),
  staff: () => api.get<StaffDashboard>('/dashboard/staff'),
  manager: () => api.get<ManagerDashboard>('/dashboard/manager'),
  admin: () => api.get<AdminDashboard>('/dashboard/admin'),
};

// ---------------------------------------------------------------------------
// Lookups (active categories and departments for authenticated forms)
// ---------------------------------------------------------------------------

export const lookupsApi = {
  categories: () => api.get<Category[]>('/categories'),
  departments: () => api.get<Department[]>('/departments'),
};

// ---------------------------------------------------------------------------
// Notifications
// ---------------------------------------------------------------------------

export const notificationsApi = {
  list: (params: { unreadOnly?: boolean; page?: number; pageSize?: number }) =>
    api.get<NotificationPage>(`/notifications${buildQuery({ unreadOnly: params.unreadOnly || undefined, page: params.page ?? 1, pageSize: params.pageSize ?? 20 })}`),
};

// ---------------------------------------------------------------------------
// Administration
// ---------------------------------------------------------------------------

export type AdminUserListParams = {
  page?: number;
  pageSize?: number;
  search?: string;
  role?: Role | '';
  departmentId?: string;
  isActive?: boolean;
  sortBy?: 'createdAt' | 'name' | 'email' | 'role' | '';
  sortDirection?: 'asc' | 'desc' | '';
};

export type AuditLogListParams = {
  page?: number;
  pageSize?: number;
  search?: string;
  action?: string;
  entityType?: string;
  from?: string;
  to?: string;
};

export type DepartmentPayload = {
  name: string;
  code: string;
  description?: string | null;
  contactEmail?: string | null;
  contactPhone?: string | null;
};

export type CategoryPayload = {
  name: string;
  description?: string | null;
};

export type CreateUserPayload = {
  firstName: string;
  lastName: string;
  email: string;
  password: string;
  role: Role;
  departmentId?: string | null;
  phoneNumber?: string | null;
};

export type UpdateUserPayload = {
  firstName: string;
  lastName: string;
  role: Role;
  departmentId?: string | null;
  isActive: boolean;
  phoneNumber?: string | null;
};

export const adminApi = {
  users: (params: AdminUserListParams) => api.get<PagedResult<AdminUser>>(`/admin/users${buildQuery({ ...params, pageSize: params.pageSize ?? 10 })}`),
  createUser: (payload: CreateUserPayload) => api.post<AdminUser>('/admin/users', payload),
  updateUser: (id: string, payload: UpdateUserPayload) => api.put<AdminUser>(`/admin/users/${id}`, payload),

  departments: () => api.get<Department[]>('/admin/departments'),
  createDepartment: (payload: DepartmentPayload & { code: string }) => api.post<Department>('/admin/departments', payload),
  updateDepartment: (id: string, payload: DepartmentPayload & { code: string; isActive: boolean }) =>
    api.put<Department>(`/admin/departments/${id}`, payload),

  categories: () => api.get<AdminCategory[]>('/admin/categories'),
  createCategory: (payload: CategoryPayload) => api.post<AdminCategory>('/admin/categories', payload),
  updateCategory: (id: string, payload: CategoryPayload & { isActive: boolean }) => api.put<AdminCategory>(`/admin/categories/${id}`, payload),

  settings: () => api.get<SystemSetting[]>('/admin/settings'),
  updateSettings: (values: { key: string; value: string }[]) => api.put<SystemSetting[]>('/admin/settings', { values }),

  auditLogs: (params: AuditLogListParams) => api.get<PagedResult<AuditLog>>(`/admin/audit-logs${buildQuery({ ...params, pageSize: params.pageSize ?? 15 })}`),
  auditActions: () => api.get<string[]>('/admin/audit-logs/actions'),
};
