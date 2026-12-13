import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TODO_VALIDATION_LIMITS } from '../../../../core/contracts/todo-contracts';
import { DEFAULT_TODO_QUERY } from '../../../../core/models/todo.models';
import type {
  NormalizedTodoQuery,
  TodoItemDto,
  TodoQueryParameters,
} from '../../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import { TodoListComponent } from '../../components/todo-list/todo-list.component';
import { TodoQueryBarComponent } from '../../components/todo-query-bar/todo-query-bar.component';

interface WorkspaceSlotSummary {
  label: string;
  detail: string;
}

@Component({
  selector: 'app-todos-shell',
  standalone: true,
  imports: [TodoQueryBarComponent, TodoListComponent],
  templateUrl: './todos-shell.component.html',
  styleUrl: './todos-shell.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodosShellComponent implements OnInit {
  private readonly todoApi = inject(TODO_API_SERVICE);
  private readonly destroyRef = inject(DestroyRef);

  readonly validationLimits = TODO_VALIDATION_LIMITS;
  readonly query = signal<NormalizedTodoQuery>(DEFAULT_TODO_QUERY);
  readonly items = signal<readonly TodoItemDto[]>([]);
  readonly totalCount = signal<number>(0);
  readonly loading = signal<boolean>(true);
  readonly pendingIds = signal<readonly number[]>([]);
  readonly errorMessage = signal<string | null>(null);
  readonly actionErrorMessage = signal<string | null>(null);

  readonly workspaceSlots: readonly WorkspaceSlotSummary[] = [
    {
      label: 'Task Lifecycle',
      detail: 'Create, edit, complete, and remove todos with UTC deadline tracking.',
    },
    {
      label: 'Search & Filters',
      detail: 'Filter by completion status, deadline window, and sort order.',
    },
    {
      label: 'Validation Limits',
      detail: `Titles support ${this.validationLimits.titleMinLength}–${this.validationLimits.titleMaxLength} characters; descriptions up to ${this.validationLimits.descriptionMaxLength}.`,
    },
  ];

  ngOnInit(): void {
    this.loadTodos();
  }

  onToggleCompletion(item: TodoItemDto): void {
    this.actionErrorMessage.set(null);
    this.setPending(item.id, true);

    this.todoApi
      .updateTodoCompletion(item.id, { isCompleted: !item.isCompleted })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (updated) => {
          this.items.update((current) =>
            current.map((entry) => (entry.id === updated.id ? updated : entry))
          );
          this.setPending(item.id, false);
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
          this.items.update((current) => {
            const next = current.filter((entry) => entry.id !== item.id);
            this.totalCount.set(next.length);
            return next;
          });
          this.setPending(item.id, false);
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
      deadline: parameters.deadline ?? current.deadline,
      sortBy: parameters.sortBy ?? current.sortBy,
      sortDirection: parameters.sortDirection ?? current.sortDirection,
    }));
    this.loadTodos();
  }

  onResetQuery(): void {
    this.query.set(DEFAULT_TODO_QUERY);
    this.loadTodos();
  }

  private loadTodos(): void {
    this.loading.set(true);
    this.errorMessage.set(null);
    const current = this.query();

    this.todoApi
      .listTodos({
        search: current.search,
        status: current.status,
        deadline: current.deadline,
        sortBy: current.sortBy,
        sortDirection: current.sortDirection,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          this.items.set(response.items);
          this.totalCount.set(response.totalCount);
          this.loading.set(false);
        },
        error: () => {
          this.errorMessage.set('Unable to load todos right now.');
          this.loading.set(false);
        },
      });
  }
}
