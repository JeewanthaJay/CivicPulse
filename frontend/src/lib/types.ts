// Types mirror the JSON contracts exposed by the CivicPulse API (camelCase, string enums).

export type Role = 'Citizen' | 'Staff' | 'DepartmentManager' | 'Admin';

export type IssueStatus =
  | 'Submitted'
  | 'UnderReview'
  | 'Approved'
  | 'Assigned'
  | 'InProgress'
  | 'Resolved'
  | 'Rejected'
  | 'Reopened';

export type IssuePriority = 'Low' | 'Medium' | 'High' | 'Critical';

export type NotificationType =
  | 'IssueSubmitted'
  | 'IssueStatusChanged'
  | 'IssueAssigned'
  | 'IssueComment'
  | 'IssueResolved'
  | 'IssueReopened'
  | 'InternalNote';

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

export interface UserProfile {
  id: string;
  firstName: string;
  lastName: string;
  fullName: string;
  email: string;
  phoneNumber?: string | null;
  role: Role;
  departmentId?: string | null;
  departmentName?: string | null;
  isActive: boolean;
  createdAt: string;
}

export interface AuthResponse {
  accessToken: string;
  expiresAtUtc: string;
  user: UserProfile;
}

export interface Department {
  id: string;
  name: string;
  code: string;
  description: string;
  contactEmail: string;
  contactPhone: string;
  isActive: boolean;
  staffCount: number;
}

export interface Category {
  id: string;
  name: string;
  description: string;
  isActive: boolean;
}

export interface AdminCategory extends Category {
  issueCount: number;
}

export interface SystemSetting {
  key: string;
  value: string;
  description: string;
  valueType: 'int' | 'double' | string;
  updatedAt: string;
}

export interface AuditLog {
  id: string;
  userId?: string | null;
  userName: string;
  action: string;
  entityType: string;
  entityId?: string | null;
  details: string;
  ipAddress?: string | null;
  createdAt: string;
}

export interface IssueImage {
  id: string;
  url: string;
  originalFileName: string;
  contentType: string;
  sizeBytes: number;
  createdAt: string;
}

export interface IssuePermissions {
  canEdit: boolean;
  canChangeStatus: boolean;
  canAssign: boolean;
  canComment: boolean;
  canUploadImages: boolean;
  canConfirmResolution: boolean;
  canReopen: boolean;
  canViewInternalNotes: boolean;
  canViewDuplicates: boolean;
  isReporter: boolean;
  isAssignedStaff: boolean;
}

export interface IssueSummary {
  id: string;
  referenceNumber: string;
  title: string;
  categoryId: string;
  categoryName: string;
  priority: IssuePriority;
  status: IssueStatus;
  address: string;
  createdAt: string;
  updatedAt: string;
  resolvedAt?: string | null;
  isResolutionConfirmed: boolean;
  reporterName: string;
  assignedToName?: string | null;
  departmentName?: string | null;
  imageCount: number;
  commentCount: number;
}

export interface IssueDetail {
  id: string;
  referenceNumber: string;
  title: string;
  description: string;
  categoryId: string;
  categoryName: string;
  priority: IssuePriority;
  status: IssueStatus;
  latitude: number;
  longitude: number;
  address: string;
  reporterId: string;
  reporterName: string;
  departmentId?: string | null;
  departmentName?: string | null;
  assignedToId?: string | null;
  assignedToName?: string | null;
  createdAt: string;
  updatedAt: string;
  resolvedAt?: string | null;
  resolutionConfirmedAt?: string | null;
  rejectedAt?: string | null;
  images: IssueImage[];
  permissions: IssuePermissions;
  allowedTransitions: IssueStatus[];
}

export interface IssueHistory {
  id: string;
  fromStatus?: IssueStatus | null;
  toStatus: IssueStatus;
  changedById: string;
  changedByName: string;
  changedAt: string;
  remarks?: string | null;
}

export interface IssueComment {
  id: string;
  authorId: string;
  authorName: string;
  authorRole: string;
  body: string;
  isInternal: boolean;
  createdAt: string;
}

export interface DuplicateCandidate {
  issueId: string;
  referenceNumber: string;
  title: string;
  status: IssueStatus;
  createdAt: string;
  distanceMeters: number;
  similarityScore: number;
  address: string;
}

export interface CreateIssueResult {
  issue: IssueDetail;
  possibleDuplicates: DuplicateCandidate[];
}

export interface IssueMapPoint {
  id: string;
  referenceNumber: string;
  title: string;
  categoryId: string;
  categoryName: string;
  status: IssueStatus;
  priority: IssuePriority;
  latitude: number;
  longitude: number;
  createdAt: string;
}

export interface MapDensityCell {
  latitude: number;
  longitude: number;
  count: number;
}

export interface IssueMap {
  points: IssueMapPoint[];
  densityCells: MapDensityCell[];
  totalCount: number;
}

export interface Assignment {
  id: string;
  issueId: string;
  issueReference: string;
  issueTitle: string;
  issueStatus: IssueStatus;
  departmentId: string;
  departmentName: string;
  assignedToId: string;
  assignedToName: string;
  assignedById: string;
  assignedByName: string;
  remarks: string;
  assignedAt: string;
  updatedAt: string;
  endedAt?: string | null;
  isActive: boolean;
}

export interface AssignmentCandidate {
  id: string;
  fullName: string;
  email: string;
  departmentId?: string | null;
  departmentName?: string | null;
  isActive: boolean;
  activeAssignments: number;
}

export interface Notification {
  id: string;
  type: NotificationType;
  title: string;
  message: string;
  issueId?: string | null;
  isRead: boolean;
  createdAt: string;
  readAt?: string | null;
}

export interface NotificationPage {
  items: Notification[];
  totalCount: number;
  unreadCount: number;
  hasMore: boolean;
}

export interface StatusCount {
  status: IssueStatus;
  count: number;
}

export interface CategoryCount {
  categoryId: string;
  categoryName: string;
  count: number;
}

export interface DepartmentCount {
  departmentId?: string | null;
  departmentName: string;
  count: number;
}

export interface MonthlyTrend {
  year: number;
  month: number;
  reported: number;
  resolved: number;
}

export interface GeoCell {
  latitude: number;
  longitude: number;
  count: number;
}

export interface CitizenDashboard {
  totalReports: number;
  openReports: number;
  resolvedReports: number;
  rejectedReports: number;
  pendingConfirmation: number;
  statusBreakdown: StatusCount[];
  recentReports: IssueSummary[];
  recentNotifications: Notification[];
}

export interface StaffDashboard {
  activeAssignments: number;
  inProgress: number;
  resolvedByMe: number;
  totalAssignments: number;
  averageResolutionHours?: number | null;
  statusBreakdown: StatusCount[];
  recentAssigned: IssueSummary[];
}

export interface StaffWorkload {
  staffId: string;
  fullName: string;
  email: string;
  activeCount: number;
  resolvedCount: number;
}

export interface ManagerDashboard {
  departmentId?: string | null;
  departmentName?: string | null;
  assignedIssues: number;
  completedIssues: number;
  outstandingIssues: number;
  unassignedTriageCount: number;
  reopenedCount: number;
  averageResolutionHours?: number | null;
  staffWorkload: StaffWorkload[];
  issuesByCategory: CategoryCount[];
  monthlyTrend: MonthlyTrend[];
  recentIssues: IssueSummary[];
}

export interface AdminDashboard {
  totalIssues: number;
  pendingIssues: number;
  resolvedIssues: number;
  rejectedIssues: number;
  resolutionRate: number;
  averageResolutionHours?: number | null;
  totalUsers: number;
  totalDepartments: number;
  totalCategories: number;
  statusBreakdown: StatusCount[];
  issuesByCategory: CategoryCount[];
  issuesByDepartment: DepartmentCount[];
  monthlyTrend: MonthlyTrend[];
  topAreas: GeoCell[];
  recentIssues: IssueSummary[];
}

export interface AdminUser {
  id: string;
  firstName: string;
  lastName: string;
  fullName: string;
  email: string;
  phoneNumber?: string | null;
  role: Role;
  departmentId?: string | null;
  departmentName?: string | null;
  isActive: boolean;
  createdAt: string;
}
