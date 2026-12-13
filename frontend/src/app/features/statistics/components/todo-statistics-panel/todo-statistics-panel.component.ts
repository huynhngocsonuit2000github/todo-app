import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

import type { TodoStatisticsDto } from '../../../../core/models/todo.models';

export interface StatMetricCard {
  readonly id: string;
  readonly label: string;
  readonly value: string;
  readonly tone: 'neutral' | 'accent' | 'success' | 'warning' | 'danger';
}

@Component({
  selector: 'app-todo-statistics-panel',
  standalone: true,
  templateUrl: './todo-statistics-panel.component.html',
  styleUrl: './todo-statistics-panel.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodoStatisticsPanelComponent {
  readonly statistics = input<TodoStatisticsDto | null>(null);
  readonly loading = input<boolean>(false);
  readonly errorMessage = input<string | null>(null);

  readonly cards = computed<readonly StatMetricCard[]>(() => {
    const stats = this.statistics();
    const total = stats?.totalCount ?? 0;
    const active = stats?.activeCount ?? 0;
    const completed = stats?.completedCount ?? 0;
    const overdue = stats?.overdueCount ?? 0;
    const dueToday = stats?.dueTodayCount ?? 0;
    const upcoming = stats?.upcomingCount ?? 0;
    const noDeadline = stats?.noDeadlineCount ?? 0;
    const completionRate = Math.round(stats?.completionRate ?? 0);

    return [
      { id: 'total', label: 'Total Todos', value: String(total), tone: 'neutral' },
      { id: 'active', label: 'Active', value: String(active), tone: 'accent' },
      { id: 'completed', label: 'Completed', value: String(completed), tone: 'success' },
      { id: 'overdue', label: 'Overdue', value: String(overdue), tone: 'danger' },
      { id: 'dueToday', label: 'Due Today', value: String(dueToday), tone: 'warning' },
      { id: 'upcoming', label: 'Upcoming', value: String(upcoming), tone: 'neutral' },
      { id: 'noDeadline', label: 'No Deadline', value: String(noDeadline), tone: 'neutral' },
      { id: 'completionRate', label: 'Completion Rate', value: `${completionRate}%`, tone: 'success' },
    ];
  });
}
