import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    redirectTo: 'todos',
  },
  {
    path: 'todos',
    title: 'Todos | TodoApp',
    loadComponent: () =>
      import('./features/todos/pages/todos-shell/todos-shell.component').then(
        (m) => m.TodosShellComponent
      ),
  },
  {
    path: 'calendar',
    title: 'Calendar | TodoApp',
    loadComponent: () =>
      import('./features/calendar/pages/calendar-shell/calendar-shell.component').then(
        (m) => m.CalendarShellComponent
      ),
  },
  {
    path: 'statistics',
    title: 'Statistics | TodoApp',
    loadComponent: () =>
      import('./features/statistics/pages/statistics-shell/statistics-shell.component').then(
        (m) => m.StatisticsShellComponent
      ),
  },
  {
    path: 'settings',
    title: 'Settings | TodoApp',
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
