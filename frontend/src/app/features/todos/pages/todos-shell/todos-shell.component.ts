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
  DEFAULT_TODO_QUERY,
  TodoApiError,
  mapTodoDtoToModel,
} from '../../../../core/models/todo.models';
import type {
  CategoryDto,
  NormalizedTodoQuery,
  TagDto,
  TodoDeadlineStatus,
  TodoItem,
  TodoItemDto,
  TodoQueryParameters,
  TodoStatisticsDto,
} from '../../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import { TODO_MOCK_CLOCK } from '../../../../core/services/todo-mock.service';
import { TodoStatisticsPanelComponent } from '../../../statistics/components/todo-statistics-panel/todo-statistics-panel.component';
import {
  TodoFormComponent,
  TodoFormSubmitEvent,
} from '../../components/todo-form/todo-form.component';
import { TodoListComponent } from '../../components/todo-list/todo-list.component';
import { TodoQueryBarComponent } from '../../components/todo-query-bar/todo-query-bar.component';

@Component({
  selector: 'app-todos-shell',
  standalone: true,
  imports: [
    TodoQueryBarComponent,
    TodoListComponent,
    TodoFormComponent,
    TodoStatisticsPanelComponent,
  ],
  templateUrl: './todos-shell.component.html',
  styleUrl: './todos-shell.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodosShellComponent implements OnInit {
  private readonly todoApi = inject(TODO_API_SERVICE);
  private readonly mockClock = inject(TODO_MOCK_CLOCK, { optional: true });
  private readonly destroyRef = inject(DestroyRef);

  private readonly todoForm = viewChild(TodoFormComponent);

  readonly query = signal<NormalizedTodoQuery>(DEFAULT_TODO_QUERY);
  readonly items = signal<readonly TodoItemDto[]>([]);
  readonly totalCount = signal<number>(0);
  readonly loading = signal<boolean>(true);
  readonly pendingIds = signal<readonly number[]>([]);
  readonly errorMessage = signal<string | null>(null);
  readonly actionErrorMessage = signal<string | null>(null);

  readonly saving = signal(false);
  readonly editingTodo = signal<TodoItem | null>(null);
  readonly formError = signal<string | null>(null);
  readonly formFieldErrors = signal<Record<string, string[]> | null>(null);
  readonly statusMessage = signal<string | null>(null);
  readonly statistics = signal<TodoStatisticsDto | null>(null);
  readonly statisticsLoading = signal<boolean>(true);
  readonly statisticsError = signal<string | null>(null);
  readonly categories = signal<readonly CategoryDto[]>([]);
  readonly tags = signal<readonly TagDto[]>([]);

  readonly itemCountLabel = computed(() => {
    const count = this.items().length;
    return count === 1 ? '1 item' : `${count} items`;
  });

  ngOnInit(): void {
    this.loadTodos();
    this.loadStatistics();
    this.loadCategoriesAndTags();
  }

  private loadCategoriesAndTags(): void {
    this.todoApi
      .listCategories()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (cats) => this.categories.set(cats),
        error: () => this.actionErrorMessage.set('Failed to load categories.'),
      });

    this.todoApi
      .listTags()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (tags) => this.tags.set(tags),
        error: () => this.actionErrorMessage.set('Failed to load tags.'),
      });
  }

  onToggleCompletion(item: TodoItemDto): void {
    this.actionErrorMessage.set(null);
    this.setPending(item.id, true);

    this.todoApi
      .updateTodoCompletion(item.id, { isCompleted: !item.isCompleted })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.setPending(item.id, false);
          this.loadTodos();
          this.loadStatistics();
        },
        error: () => {
          this.actionErrorMessage.set('Unable to update todo completion status.');
          this.setPending(item.id, false);
        },
      });
  }

  onDeleteTodo(item: TodoItemDto): void {
    this.actionErrorMessage.set(null);
    this.setPending(item.id, true);

    this.todoApi
      .deleteTodo(item.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          if (this.editingTodo()?.id === item.id) {
            this.editingTodo.set(null);
          }
          this.setPending(item.id, false);
          this.loadTodos();
          this.loadStatistics();
        },
        error: () => {
          this.actionErrorMessage.set('Unable to delete todo right now.');
          this.setPending(item.id, false);
        },
      });
  }

  private setPending(id: number, pending: boolean): void {
    this.pendingIds.update((ids) => {
      if (pending) {
        return ids.includes(id) ? ids : [...ids, id];
      }
      return ids.filter((entry) => entry !== id);
    });
  }

  onQueryChange(parameters: TodoQueryParameters): void {
    this.query.update((current) => ({
      ...current,
      search: parameters.search ?? current.search,
      status: parameters.status ?? current.status,
      priority: parameters.priority ?? current.priority,
      deadline: parameters.deadline ?? current.deadline,
      sortBy: parameters.sortBy ?? current.sortBy,
      sortDirection: parameters.sortDirection ?? current.sortDirection,
      ...(parameters.categoryId !== undefined
        ? { categoryId: parameters.categoryId }
        : {}),
      ...(parameters.tagId !== undefined ? { tagId: parameters.tagId } : {}),
    }));
    this.loadTodos();
  }

  onResetQuery(): void {
    this.query.set(DEFAULT_TODO_QUERY);
    this.loadTodos();
  }

  loadTodos(): void {
    this.loading.set(true);
    this.errorMessage.set(null);
    const current = this.query();

    this.todoApi
      .listTodos({
        search: current.search,
        status: current.status,
        priority: current.priority,
        deadline: current.deadline,
        sortBy: current.sortBy,
        sortDirection: current.sortDirection,
        ...(current.categoryId != null ? { categoryId: current.categoryId } : {}),
        ...(current.tagId != null ? { tagId: current.tagId } : {}),
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          this.items.set(response.items);
          this.totalCount.set(response.totalCount);
          this.loading.set(false);
        },
        error: (err: unknown) => {
          this.errorMessage.set(this.extractErrorMessage(err, 'Unable to load todos.'));
          this.loading.set(false);
        },
      });
  }

  startCreate(): void {
    this.editingTodo.set(null);
    this.clearFormErrors();
    this.todoForm()?.resetForm();
  }

  startEditing(todo: TodoItemDto): void {
    this.clearFormErrors();
    this.statusMessage.set(null);
    this.editingTodo.set(mapTodoDtoToModel(todo, this.nowUtc()));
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
            this.loadStatistics();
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
          this.loadStatistics();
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

  loadStatistics(): void {
    this.statisticsLoading.set(true);
    this.statisticsError.set(null);

    this.todoApi
      .getStatistics()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (stats) => {
          this.statistics.set(stats);
          this.statisticsLoading.set(false);
        },
        error: (err: unknown) => {
          this.statisticsError.set(
            this.extractErrorMessage(err, 'Unable to load todo statistics.')
          );
          this.statisticsLoading.set(false);
        },
      });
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
