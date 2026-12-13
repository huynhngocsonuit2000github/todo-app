import { DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

import {
  TodoApiError,
  TodoDeadlineStatus,
  TodoItem,
  mapTodoDtoToModel,
} from '../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../core/services/todo-api.token';
import { TODO_MOCK_CLOCK } from '../../../core/services/todo-mock.service';
import {
  TodoFormComponent,
  TodoFormSubmitEvent,
} from '../../components/todo-form/todo-form.component';

@Component({
  selector: 'app-todos-shell',
  standalone: true,
  imports: [DatePipe, TodoFormComponent],
  templateUrl: './todos-shell.component.html',
  styleUrl: './todos-shell.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodosShellComponent implements OnInit {
  private readonly todoApi = inject(TODO_API_SERVICE);
  private readonly mockClock = inject(TODO_MOCK_CLOCK, { optional: true });
  private readonly destroyRef = inject(DestroyRef);

  private readonly todoForm = viewChild(TodoFormComponent);

  readonly todos = signal<readonly TodoItem[]>([]);
  readonly loading = signal(false);
  readonly saving = signal(false);
  readonly editingTodo = signal<TodoItem | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly formError = signal<string | null>(null);
  readonly formFieldErrors = signal<Record<string, string[]> | null>(null);
  readonly statusMessage = signal<string | null>(null);

  readonly itemCountLabel = computed(() => {
    const count = this.todos().length;
    return count === 1 ? '1 item' : `${count} items`;
  });

  ngOnInit(): void {
    this.loadTodos();
  }

  loadTodos(): void {
    this.loading.set(true);
    this.loadError.set(null);

    this.todoApi
      .listTodos()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          const nowUtc = this.nowUtc();
          this.todos.set(
            response.items.map((dto) => mapTodoDtoToModel(dto, nowUtc))
          );
          this.loading.set(false);
        },
        error: (err: unknown) => {
          this.loadError.set(this.extractErrorMessage(err, 'Unable to load todos.'));
          this.loading.set(false);
        },
      });
  }

  startCreate(): void {
    this.editingTodo.set(null);
    this.clearFormErrors();
    this.todoForm()?.resetForm();
  }

  startEditing(todo: TodoItem): void {
    this.clearFormErrors();
    this.statusMessage.set(null);
    this.editingTodo.set({ ...todo });
  }

  onFormCancel(): void {
    this.editingTodo.set(null);
    this.clearFormErrors();
  }

  onFormSubmit(event: TodoFormSubmitEvent): void {
    this.saving.set(true);
    this.clearFormErrors();

    if (event.mode === 'create') {
      this.todoApi
        .createTodo(event.createRequest)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: (created) => {
            this.saving.set(false);
            this.statusMessage.set(`Created "${created.title}".`);
            this.todoForm()?.resetForm();
            this.loadTodos();
          },
          error: (err: unknown) => {
            this.handleSaveError(err, 'Unable to create todo.');
          },
        });
      return;
    }

    this.todoApi
      .updateTodo(event.todoId, event.updateRequest)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (updated) => {
          this.saving.set(false);
          this.editingTodo.set(null);
          this.statusMessage.set(`Updated "${updated.title}".`);
          this.loadTodos();
        },
        error: (err: unknown) => {
          this.handleSaveError(err, 'Unable to update todo.');
        },
      });
  }

  deadlineStatusLabel(status: TodoDeadlineStatus): string {
    switch (status) {
      case 'overdue':
        return 'Overdue';
      case 'dueToday':
        return 'Due today';
      case 'upcoming':
        return 'Upcoming';
      case 'completed':
        return 'Done';
      case 'none':
        return 'No deadline';
    }
  }

  private nowUtc(): Date {
    return this.mockClock ? this.mockClock() : new Date();
  }

  private clearFormErrors(): void {
    this.formError.set(null);
    this.formFieldErrors.set(null);
  }

  private handleSaveError(err: unknown, fallbackMessage: string): void {
    this.saving.set(false);
    if (err instanceof TodoApiError) {
      this.formError.set(err.message);
      this.formFieldErrors.set(err.validationErrors);
      return;
    }

    this.formError.set(this.extractErrorMessage(err, fallbackMessage));
    this.formFieldErrors.set(null);
  }

  private extractErrorMessage(err: unknown, fallbackMessage: string): string {
    if (err instanceof Error && err.message.trim().length > 0) {
      return err.message;
    }
    return fallbackMessage;
  }
}
