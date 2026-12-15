import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  computed,
  effect,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subscription } from 'rxjs';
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
import { WorkspaceStateService } from '../../../../core/services/workspace-state.service';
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
  private readonly workspaceState = inject(WorkspaceStateService);
  private readonly destroyRef = inject(DestroyRef);

  private readonly todoForm = viewChild(TodoFormComponent);
  private loadTodosSub: Subscription | null = null;
  private loadStatsSub: Subscription | null = null;
  private loadCategoriesSub: Subscription | null = null;
  private loadTagsSub: Subscription | null = null;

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

  constructor() {
    let lastGeneration = this.workspaceState.sessionGeneration();
    effect(() => {
      const currentGeneration = this.workspaceState.sessionGeneration();
      if (currentGeneration === lastGeneration) {
        return;
      }

      lastGeneration = currentGeneration;
      this.resetWorkspaceViewState();
      if (this.workspaceState.activeUserId() !== null) {
        this.loadTodos();
        this.loadStatistics();
        this.loadCategoriesAndTags();
      }
    });
  }

  ngOnInit(): void {
    this.destroyRef.onDestroy(() => {
      this.cancelPendingLoads();
    });
    this.loadTodos();
    this.loadStatistics();
    this.loadCategoriesAndTags();
  }

  private cancelPendingLoads(): void {
    this.loadTodosSub?.unsubscribe();
    this.loadStatsSub?.unsubscribe();
    this.loadCategoriesSub?.unsubscribe();
    this.loadTagsSub?.unsubscribe();
  }

  private resetWorkspaceViewState(): void {
    this.cancelPendingLoads();
    this.query.set(DEFAULT_TODO_QUERY);
    this.items.set([]);
    this.totalCount.set(0);
    this.loading.set(false);
    this.pendingIds.set([]);
    this.errorMessage.set(null);
    this.actionErrorMessage.set(null);
    this.saving.set(false);
    this.editingTodo.set(null);
    this.statusMessage.set(null);
    this.statistics.set(null);
    this.statisticsLoading.set(false);
    this.statisticsError.set(null);
    this.categories.set([]);
    this.tags.set([]);
    this.clearFormErrors();
    this.todoForm()?.resetForm();
  }

  private loadCategoriesAndTags(): void {
    const requestGen = this.workspaceState.sessionGeneration();
    this.loadCategoriesSub?.unsubscribe();
    this.loadCategoriesSub = this.todoApi
      .listCategories()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (cats) => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.categories.set(cats);
        },
        error: () => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.actionErrorMessage.set('Failed to load categories.');
        },
      });

    this.loadTagsSub?.unsubscribe();
    this.loadTagsSub = this.todoApi
      .listTags()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (tags) => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.tags.set(tags);
        },
        error: () => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.actionErrorMessage.set('Failed to load tags.');
        },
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
    this.loadTodosSub?.unsubscribe();
    const requestGen = this.workspaceState.sessionGeneration();
    this.loading.set(true);
    this.errorMessage.set(null);
    const current = this.query();

    this.loadTodosSub = this.todoApi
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
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.items.set(response.items);
          this.totalCount.set(response.totalCount);
          this.loading.set(false);
        },
        error: (err: unknown) => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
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
    this.loadStatsSub?.unsubscribe();
    const requestGen = this.workspaceState.sessionGeneration();
    this.statisticsLoading.set(true);
    this.statisticsError.set(null);

    this.loadStatsSub = this.todoApi
      .getStatistics()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (stats) => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.statistics.set(stats);
          this.statisticsLoading.set(false);
        },
        error: (err: unknown) => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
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
