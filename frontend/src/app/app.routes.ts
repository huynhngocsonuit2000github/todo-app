import { Routes } from '@angular/router';

import { authGuard, guestGuard } from './core/guards/auth.guard';

export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    redirectTo: 'todos',
  },
  {
    path: 'login',
    title: 'Sign in | TodoApp',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/pages/login/login.component').then(
        (m) => m.LoginComponent
      ),
  },
  {
    path: 'register',
    title: 'Create account | TodoApp',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/pages/register/register.component').then(
        (m) => m.RegisterComponent
      ),
  },
  {
    path: 'todos',
    title: 'Todos | TodoApp',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/todos/pages/todos-shell/todos-shell.component').then(
        (m) => m.TodosShellComponent
      ),
  },
  {
    path: 'projects',
    title: 'Projects | TodoApp',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/projects/pages/projects-shell/projects-shell.component').then(
        (m) => m.ProjectsShellComponent
      ),
  },
  {
    path: 'projects/:projectId/issues',
    title: 'Project Issues | TodoApp',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/projects/pages/project-issues-shell/project-issues-shell.component').then(
        (m) => m.ProjectIssuesShellComponent
      ),
  },
  {
    path: 'projects/:projectId/backlog',
    title: 'Backlog & Sprints | TodoApp',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/projects/pages/project-backlog-shell/project-backlog-shell.component').then(
        (m) => m.ProjectBacklogShellComponent
      ),
  },
  {
    path: 'projects/:projectId/board',
    title: 'Project Board | TodoApp',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/projects/pages/project-board-shell/project-board-shell.component').then(
        (m) => m.ProjectBoardShellComponent
      ),
  },
  {
    path: 'projects/:projectId/reports',
    title: 'Project Dashboard & Reports | TodoApp',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/projects/pages/project-reports-shell/project-reports-shell.component').then(
        (m) => m.ProjectReportsShellComponent
      ),
  },
  {
    path: 'projects/:projectId/dashboard',
    title: 'Project Dashboard & Reports | TodoApp',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/projects/pages/project-reports-shell/project-reports-shell.component').then(
        (m) => m.ProjectReportsShellComponent
      ),
  },
  {
    path: 'kanban',
    title: 'Kanban | TodoApp',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/kanban/pages/kanban-shell/kanban-shell.component').then(
        (m) => m.KanbanShellComponent
      ),
  },
  {
    path: 'calendar',
    title: 'Calendar | TodoApp',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/calendar/pages/calendar-shell/calendar-shell.component').then(
        (m) => m.CalendarShellComponent
      ),
  },
  {
    path: 'statistics',
    title: 'Statistics | TodoApp',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/statistics/pages/statistics-shell/statistics-shell.component').then(
        (m) => m.StatisticsShellComponent
      ),
  },
  {
    path: 'settings',
    title: 'Settings | TodoApp',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/settings/pages/settings-shell/settings-shell.component').then(
        (m) => m.SettingsShellComponent
      ),
  },
  {
    path: '**',
    redirectTo: 'todos',
  },
];
