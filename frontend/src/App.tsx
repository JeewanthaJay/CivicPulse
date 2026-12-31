import { lazy, Suspense, useEffect } from 'react';
import { BrowserRouter, Route, Routes, useLocation } from 'react-router-dom';
import { Toaster } from 'sonner';
import { AppShell } from '@/components/layout/AppShell';
import { AnonymousOnly, RequireAuth, RequireRole } from '@/components/layout/RouteGuards';
import { FullPageLoader } from '@/components/layout/RouteGuards';
import { PublicLayout } from '@/components/layout/PublicLayout';
import { AuthProvider } from '@/contexts/AuthContext';
import { NotificationProvider } from '@/contexts/NotificationContext';
import { LandingPage } from '@/pages/public/LandingPage';

// Route-level code splitting keeps the first visit (landing/auth) fast; each workspace loads on demand.
const AboutPage = lazy(() => import('@/pages/public/AboutPage').then((module) => ({ default: module.AboutPage })));
const ForgotPasswordPage = lazy(() => import('@/pages/public/ForgotPasswordPage').then((module) => ({ default: module.ForgotPasswordPage })));
const LoginPage = lazy(() => import('@/pages/public/LoginPage').then((module) => ({ default: module.LoginPage })));
const RegisterPage = lazy(() => import('@/pages/public/RegisterPage').then((module) => ({ default: module.RegisterPage })));
const ResetPasswordPage = lazy(() => import('@/pages/public/ResetPasswordPage').then((module) => ({ default: module.ResetPasswordPage })));
const ForbiddenPage = lazy(() => import('@/pages/ForbiddenPage').then((module) => ({ default: module.ForbiddenPage })));
const NotFoundPage = lazy(() => import('@/pages/NotFoundPage').then((module) => ({ default: module.NotFoundPage })));

const DashboardPage = lazy(() => import('@/pages/dashboard/DashboardPage').then((module) => ({ default: module.DashboardPage })));
const CommunityMapPage = lazy(() => import('@/pages/CommunityMapPage').then((module) => ({ default: module.CommunityMapPage })));
const NotificationsPage = lazy(() => import('@/pages/NotificationsPage').then((module) => ({ default: module.NotificationsPage })));
const ProfilePage = lazy(() => import('@/pages/ProfilePage').then((module) => ({ default: module.ProfilePage })));
const IssueDetailPage = lazy(() => import('@/pages/IssueDetailPage').then((module) => ({ default: module.IssueDetailPage })));
const IssuesPage = lazy(() => import('@/pages/IssuesPage').then((module) => ({ default: module.IssuesPage })));
const MyReportsPage = lazy(() => import('@/pages/MyReportsPage').then((module) => ({ default: module.MyReportsPage })));
const ReportIssuePage = lazy(() => import('@/pages/citizen/ReportIssuePage').then((module) => ({ default: module.ReportIssuePage })));
const AssignmentsPage = lazy(() => import('@/pages/AssignmentsPage').then((module) => ({ default: module.AssignmentsPage })));
const StaffPage = lazy(() => import('@/pages/StaffPage').then((module) => ({ default: module.StaffPage })));
const AnalyticsPage = lazy(() => import('@/pages/AnalyticsPage').then((module) => ({ default: module.AnalyticsPage })));
const UsersPage = lazy(() => import('@/pages/admin/UsersPage').then((module) => ({ default: module.UsersPage })));
const DepartmentsPage = lazy(() => import('@/pages/admin/DepartmentsPage').then((module) => ({ default: module.DepartmentsPage })));
const CategoriesPage = lazy(() => import('@/pages/admin/CategoriesPage').then((module) => ({ default: module.CategoriesPage })));
const AuditLogsPage = lazy(() => import('@/pages/admin/AuditLogsPage').then((module) => ({ default: module.AuditLogsPage })));
const SettingsPage = lazy(() => import('@/pages/admin/SettingsPage').then((module) => ({ default: module.SettingsPage })));

/** Resets scroll position on navigation, while leaving in-page hash anchors (e.g. /#features) to the browser. */
function ScrollToTop() {
  const { pathname, hash } = useLocation();

  useEffect(() => {
    if (!hash) window.scrollTo({ top: 0, left: 0, behavior: 'instant' });
  }, [pathname, hash]);

  return null;
}

const STAFF_ROLES = ['Staff', 'DepartmentManager', 'Admin'] as const;
const MANAGER_ROLES = ['DepartmentManager', 'Admin'] as const;

export function App() {
  return (
    <BrowserRouter>
      <ScrollToTop />
      <AuthProvider>
        <NotificationProvider>
          <Suspense fallback={<FullPageLoader />}>
            <Routes>
              {/* Public marketing and authentication pages */}
              <Route element={<PublicLayout />}>
                <Route index element={<LandingPage />} />
                <Route path="about" element={<AboutPage />} />

                <Route element={<AnonymousOnly />}>
                  <Route path="login" element={<LoginPage />} />
                  <Route path="register" element={<RegisterPage />} />
                  <Route path="forgot-password" element={<ForgotPasswordPage />} />
                  <Route path="reset-password" element={<ResetPasswordPage />} />
                </Route>

                <Route path="forbidden" element={<ForbiddenPage />} />
                <Route path="*" element={<NotFoundPage />} />
              </Route>

              {/* Signed-in application shell */}
              <Route element={<RequireAuth />}>
                <Route element={<AppShell />}>
                  <Route path="dashboard" element={<DashboardPage />} />

                  {/* Community features available to every signed-in role */}
                  <Route path="map" element={<CommunityMapPage />} />
                  <Route path="notifications" element={<NotificationsPage />} />
                  <Route path="profile" element={<ProfilePage />} />
                  <Route path="issues/:id" element={<IssueDetailPage />} />

                  {/* Citizen reporting */}
                  <Route element={<RequireRole roles={['Citizen']} />}>
                    <Route path="issues/new" element={<ReportIssuePage />} />
                    <Route path="my-reports" element={<MyReportsPage />} />
                  </Route>

                  {/* Staff, manager and admin issue workspace */}
                  <Route element={<RequireRole roles={[...STAFF_ROLES]} />}>
                    <Route path="issues" element={<IssuesPage />} />
                  </Route>
                  <Route element={<RequireRole roles={[...MANAGER_ROLES]} />}>
                    <Route path="assignments" element={<AssignmentsPage />} />
                  </Route>
                  <Route element={<RequireRole roles={['DepartmentManager']} />}>
                    <Route path="staff" element={<StaffPage />} />
                    <Route path="analytics" element={<AnalyticsPage />} />
                  </Route>

                  {/* Administration */}
                  <Route element={<RequireRole roles={['Admin']} />}>
                    <Route path="admin/users" element={<UsersPage />} />
                    <Route path="admin/departments" element={<DepartmentsPage />} />
                    <Route path="admin/categories" element={<CategoriesPage />} />
                    <Route path="admin/audit-logs" element={<AuditLogsPage />} />
                    <Route path="admin/settings" element={<SettingsPage />} />
                  </Route>
                </Route>
              </Route>
            </Routes>
          </Suspense>

          <Toaster position="top-right" richColors closeButton toastOptions={{ duration: 4500 }} />
        </NotificationProvider>
      </AuthProvider>
    </BrowserRouter>
  );
}
