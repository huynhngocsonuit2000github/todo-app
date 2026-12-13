import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';

import {
  TodoDeadlineStatus,
  TodoItemDto,
  computeTodoDeadlineStatus,
} from '../../../../core/models/todo.models';

@Component({
  selector: 'app-todo-list',
  standalone: true,
  imports: [DatePipe],
  templateUrl: './todo-list.component.html',
  styleUrl: './todo-list.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodoListComponent {
  readonly items = input<readonly TodoItemDto[]>([]);
  readonly loading = input<boolean>(false);
  readonly emptyTitle = input<string>('No todos yet');
  readonly emptyDescription = input<string>(
    'Tasks will appear here once created or when filters match existing items.'
  );

  getDeadlineStatus(item: TodoItemDto): TodoDeadlineStatus {
    return computeTodoDeadlineStatus(item.deadline, item.isCompleted);
  }

  getDeadlineLabel(status: TodoDeadlineStatus): string {
    switch (status) {
      case 'overdue':
        return 'Overdue';
      case 'dueToday':
        return 'Due today';
      case 'upcoming':
        return 'Upcoming';
      case 'completed':
        return 'Completed';
      case 'none':
        return 'No deadline';
    }
  }
}
