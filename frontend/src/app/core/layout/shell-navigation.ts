export interface ShellNavItem {
  label: string;
  route: string;
  description: string;
}

export const SHELL_NAV_ITEMS: readonly ShellNavItem[] = [
  {
    label: 'Todos',
    route: '/todos',
    description: 'Manage tasks, completion state, and deadlines',
  },
  {
    label: 'Projects',
    route: '/projects',
    description: 'Create and manage private project workspaces and members',
  },
  {
    label: 'Kanban',
    route: '/kanban',
    description: 'Move tasks across To Do, In Progress, and Done columns',
  },
  {
    label: 'Calendar',
    route: '/calendar',
    description: 'Schedule and inspect deadlines in week and month views',
  },
  {
    label: 'Statistics',
    route: '/statistics',
    description: 'View completion rates and deadline summaries',
  },
  {
    label: 'Settings',
    route: '/settings',
    description: 'Manage profile, security, categories, and tag colors',
  },
] as const;
