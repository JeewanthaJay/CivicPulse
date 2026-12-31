import { useAuth } from '@/contexts/AuthContext';
import { AdminDashboard } from './AdminDashboard';
import { CitizenDashboard } from './CitizenDashboard';
import { ManagerDashboard } from './ManagerDashboard';
import { StaffDashboard } from './StaffDashboard';

/** Routes each signed-in user to the dashboard built for their role. */
export function DashboardPage() {
  const { user } = useAuth();

  switch (user?.role) {
    case 'Admin':
      return <AdminDashboard />;
    case 'DepartmentManager':
      return <ManagerDashboard />;
    case 'Staff':
      return <StaffDashboard />;
    case 'Citizen':
    default:
      return <CitizenDashboard />;
  }
}
