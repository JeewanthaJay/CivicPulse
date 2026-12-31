import {
  BarChart3,
  Bell,
  Building2,
  ClipboardList,
  LayoutDashboard,
  Map,
  PlusCircle,
  ScrollText,
  Settings,
  Tags,
  UserRound,
  Users,
  type LucideIcon,
} from 'lucide-react';
import type { Role } from '@/lib/types';

export interface NavItem {
  label: string;
  to: string;
  icon: LucideIcon;
  end?: boolean;
  badge?: 'notifications';
}

export interface NavSection {
  label: string;
  items: NavItem[];
}

export function getNavSections(role: Role): NavSection[] {
  const community: NavItem[] = [
    { label: 'Community map', to: '/map', icon: Map },
    { label: 'Notifications', to: '/notifications', icon: Bell, badge: 'notifications' },
    { label: 'Profile', to: '/profile', icon: UserRound },
  ];

  switch (role) {
    case 'Citizen':
      return [
        { label: 'Overview', items: [{ label: 'Dashboard', to: '/dashboard', icon: LayoutDashboard, end: true }] },
        {
          label: 'Reporting',
          items: [
            { label: 'Report an issue', to: '/issues/new', icon: PlusCircle },
            { label: 'My reports', to: '/my-reports', icon: ClipboardList },
          ],
        },
        { label: 'Community', items: community },
      ];
    case 'Staff':
      return [
        { label: 'Overview', items: [{ label: 'Dashboard', to: '/dashboard', icon: LayoutDashboard, end: true }] },
        { label: 'My work', items: [{ label: 'Assigned issues', to: '/issues', icon: ClipboardList }] },
        { label: 'Community', items: community },
      ];
    case 'DepartmentManager':
      return [
        { label: 'Overview', items: [{ label: 'Dashboard', to: '/dashboard', icon: LayoutDashboard, end: true }] },
        {
          label: 'Department',
          items: [
            { label: 'Issues', to: '/issues', icon: ClipboardList },
            { label: 'Assignments', to: '/assignments', icon: Users },
            { label: 'Staff', to: '/staff', icon: UserRound },
            { label: 'Analytics', to: '/analytics', icon: BarChart3 },
          ],
        },
        { label: 'Community', items: community },
      ];
    case 'Admin':
      return [
        { label: 'Overview', items: [{ label: 'Dashboard', to: '/dashboard', icon: LayoutDashboard, end: true }] },
        {
          label: 'Operations',
          items: [
            { label: 'All issues', to: '/issues', icon: ClipboardList },
            { label: 'Users', to: '/admin/users', icon: Users },
            { label: 'Departments', to: '/admin/departments', icon: Building2 },
            { label: 'Categories', to: '/admin/categories', icon: Tags },
          ],
        },
        {
          label: 'System',
          items: [
            { label: 'Audit logs', to: '/admin/audit-logs', icon: ScrollText },
            { label: 'Settings', to: '/admin/settings', icon: Settings },
          ],
        },
        { label: 'Community', items: community },
      ];
  }
}

/** Best nav label for the current path, used as the top bar title. */
export function findNavTitle(role: Role, pathname: string): string | undefined {
  const candidates = getNavSections(role)
    .flatMap((section) => section.items)
    .filter((item) => pathname === item.to || pathname.startsWith(`${item.to}/`))
    .sort((a, b) => b.to.length - a.to.length);
  return candidates[0]?.label;
}
