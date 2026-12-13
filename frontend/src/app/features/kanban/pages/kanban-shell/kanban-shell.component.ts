import { CommonModule } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import {
  TodoItem,
  TodoStatus,
  mapTodoDtoToModel,
} from '../../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';

export interface KanbanColumn {
  readonly status: TodoStatus;
  readonly label: string;
}

export const KANBAN_COLUMNS: readonly KanbanColumn[] = [
  { status: 'todo', label: 'To Do' },
  { status: 'inProgress', label: 'In Progress' },
  { status: 'done', label: 'Done' },
];

@Component({
  selector: 'app-kanban-shell',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './kanban-shell.component.html',
  styleUrl: './kanban-shell.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class KanbanShellComponent implements OnInit {
  private readonly todoApi = inject(TODO_API_SERVICE);

  readonly columns = KANBAN_COLUMNS;
  readonly todos = signal<readonly TodoItem[]>([]);
  readonly isLoading = signal<boolean>(true);
  readonly errorMessage = signal<string | null>(null);
  readonly draggedTodoId = signal<number | null>(null);
  readonly dragOverStatus = signal<TodoStatus | null>(null);
  readonly updatingIds = signal<ReadonlySet<number>>(new Set());

  readonly todoItems = computed(() =>
    this.todos().filter((item) => item.status === 'todo')
  );

  readonly inProgressItems = computed(() =>
    this.todos().filter((item) => item.status === 'inProgress')
  );

  readonly doneItems = computed(() =>
    this.todos().filter((item) => item.status === 'done')
  );

  ngOnInit(): void {
    void this.loadTodos();
  }

  async loadTodos(): Promise<void> {
    this.isLoading.set(true);
    this.errorMessage.set(null);

    try {
      const response = await firstValueFrom(this.todoApi.listTodos({}));
      const items = response.items.map((dto) => mapTodoDtoToModel(dto));
      this.todos.set(items);
    } catch (error: unknown) {
      this.errorMessage.set(
        error instanceof Error ? error.message : 'Unable to load Kanban board.'
      );
    } finally {
      this.isLoading.set(false);
    }
  }

  itemsForColumn(status: TodoStatus): readonly TodoItem[] {
    switch (status) {
      case 'todo':
        return this.todoItems();
      case 'inProgress':
        return this.inProgressItems();
      case 'done':
        return this.doneItems();
    }
  }

  onDragStart(event: DragEvent, todoId: number): void {
    this.draggedTodoId.set(todoId);
    if (event.dataTransfer) {
      event.dataTransfer.effectAllowed = 'move';
      event.dataTransfer.setData('text/plain', String(todoId));
    }
  }

  onDragEnd(): void {
    this.draggedTodoId.set(null);
    this.dragOverStatus.set(null);
  }

  onDragOver(event: DragEvent, status: TodoStatus): void {
    event.preventDefault();
    if (event.dataTransfer) {
      event.dataTransfer.dropEffect = 'move';
    }
    this.dragOverStatus.set(status);
  }

  onDragLeave(status: TodoStatus): void {
    if (this.dragOverStatus() === status) {
      this.dragOverStatus.set(null);
    }
  }

  async onDrop(event: DragEvent, targetStatus: TodoStatus): Promise<void> {
    event.preventDefault();
    this.dragOverStatus.set(null);

    const rawId = event.dataTransfer?.getData('text/plain');
    const todoId = this.draggedTodoId() ?? (rawId ? Number(rawId) : null);
    this.draggedTodoId.set(null);

    if (todoId === null || Number.isNaN(todoId)) {
      return;
    }

    await this.moveTodoToStatus(todoId, targetStatus);
  }

  async onStatusSelectChange(todoId: number, event: Event): Promise<void> {
    const select = event.target as HTMLSelectElement;
    const nextStatus = select.value as TodoStatus;
    await this.moveTodoToStatus(todoId, nextStatus);
  }

  async moveTodoToStatus(todoId: number, targetStatus: TodoStatus): Promise<void> {
    if (this.updatingIds().has(todoId)) {
      return;
    }

    const previousTodos = this.todos();
    const existing = previousTodos.find((item) => item.id === todoId);
    if (!existing || existing.status === targetStatus) {
      return;
    }

    this.errorMessage.set(null);
    this.updatingIds.update((set) => {
      const next = new Set(set);
      next.add(todoId);
      return next;
    });

    // Optimistic update
    this.todos.set(
      previousTodos.map((item) =>
        item.id === todoId
          ? {
              ...item,
              status: targetStatus,
              isCompleted: targetStatus === 'done',
            }
          : item
      )
    );

    try {
      const updatedDto = await firstValueFrom(
        this.todoApi.updateTodoStatus(todoId, { status: targetStatus })
      );
      const updatedModel = mapTodoDtoToModel(updatedDto);
      this.todos.update((items) =>
        items.map((item) => (item.id === todoId ? updatedModel : item))
      );
    } catch (error: unknown) {
      // Rollback only the failed item on API failure
      this.todos.update((items) =>
        items.map((item) => (item.id === todoId ? existing : item))
      );
      this.errorMessage.set(
        error instanceof Error
          ? error.message
          : 'Failed to update task status. Changes were reverted.'
      );
    } finally {
      this.updatingIds.update((set) => {
        const next = new Set(set);
        next.delete(todoId);
        return next;
      });
    }
  }

  formatDeadline(deadline: Date | null): string {
    if (!deadline) {
      return 'No deadline';
    }
    return deadline.toLocaleDateString(undefined, {
      month: 'short',
      day: 'numeric',
      year: 'numeric',
    });
  }
}
