import { ChangeDetectionStrategy, Component } from '@angular/core';

interface StatPlaceholderCard {
  id: string;
  label: string;
  value: string;
  tone: 'neutral' | 'accent' | 'success' | 'warning' | 'danger';
}

@Component({
  selector: 'app-statistics-shell',
  standalone: true,
  templateUrl: './statistics-shell.component.html',
  styleUrl: './statistics-shell.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatisticsShellComponent {
  readonly cards: readonly StatPlaceholderCard[] = [
    { id: 'total', label: 'Total Todos', value: '0', tone: 'neutral' },
    { id: 'active', label: 'Active', value: '0', tone: 'accent' },
    { id: 'completed', label: 'Completed', value: '0', tone: 'success' },
    { id: 'overdue', label: 'Overdue', value: '0', tone: 'danger' },
    { id: 'dueToday', label: 'Due Today', value: '0', tone: 'warning' },
    { id: 'upcoming', label: 'Upcoming', value: '0', tone: 'neutral' },
    { id: 'noDeadline', label: 'No Deadline', value: '0', tone: 'neutral' },
    { id: 'completionRate', label: 'Completion Rate', value: '0%', tone: 'success' },
  ];
}
