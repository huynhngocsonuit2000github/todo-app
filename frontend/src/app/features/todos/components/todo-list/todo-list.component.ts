import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';

import { SubtaskChecklistComponent } from '../subtask-checklist/subtask-checklist.component';
import {
  TodoDeadlineStatus,
  TodoItemDto,
  TodoPriority,
  computeTodoDeadlineStatus,
} from '../../../../core/models/todo.models';

@Component({
  selector: 'app-todo-list',
  standalone: true,
  imports: [DatePipe, SubtaskChecklistComponent],
  templateUrl: './todo-list.component.html',
  styleUrl: './todo-list.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodoListComponent {
  readonly items = input<readonly TodoItemDto[]>([]);
  readonly loading = input<boolean>(false);
  readonly pendingIds = input<readonly number[]>([]);
  readonly editingId = input<number | null>(null);
  readonly emptyTitle = input<string>('No todos yet');
  readonly emptyDescription = input<string>(
    'Tasks will appear here once created or when filters match existing items.'
  );

  readonly toggleCompletion = output<TodoItemDto>();
  readonly deleteTodo = output<TodoItemDto>();
  readonly editTodo = output<TodoItemDto>();

  readonly confirmingDeleteId = signal<number | null>(null);
  readonly expandedSubtaskTodoIds = signal<ReadonlySet<number>>(new Set());

  isSubtasksExpanded(id: number): boolean {
    return this.expandedSubtaskTodoIds().has(id);
  }

  toggleSubtasks(id: number): void {
    this.expandedSubtaskTodoIds.update((current) => {
      const next = new Set(current);
      if (next.has(id)) {
        next.delete(id);
      } else {
        next.add(id);
      }
      return next;
    });
  }

  isPending(id: number): boolean {
    return this.pendingIds().includes(id);
  }

  onToggleCompletion(item: TodoItemDto): void {
    this.toggleCompletion.emit(item);
  }

  onEditTodo(item: TodoItemDto): void {
    this.editTodo.emit(item);
  }

  requestDelete(id: number): void {
    this.confirmingDeleteId.set(id);
  }

  cancelDelete(): void {
    this.confirmingDeleteId.set(null);
  }

  confirmDelete(item: TodoItemDto): void {
    this.confirmingDeleteId.set(null);
    this.deleteTodo.emit(item);
  }

  getWorkflowStatusLabel(item: TodoItemDto): string {
    switch (item.status) {
      case 'inProgress':
        return 'In Progress';
      case 'done':
        return 'Done';
      case 'todo':
        return 'To Do';
      default:
        return item.isCompleted ? 'Done' : 'To Do';
    }
  }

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

  getPriorityLabel(priority: TodoPriority): string {
    switch (priority) {
      case 'high':
        return 'High';
      case 'medium':
        return 'Medium';
      case 'low':
        return 'Low';
    }
  }
}
