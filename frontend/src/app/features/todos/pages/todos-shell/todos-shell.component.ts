import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

import { TODO_VALIDATION_LIMITS } from '../../../core/contracts/todo-contracts';
import { DEFAULT_TODO_QUERY } from '../../../core/models/todo.models';
import type {
  NormalizedTodoQuery,
  TodoItemDto,
  TodoQueryParameters,
} from '../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../core/services/todo-api.token';
import { TodoQueryBarComponent } from '../../components/todo-query-bar/todo-query-bar.component';

interface WorkspaceSlotSummary {
  label: string;
  detail: string;
}

@Component({
  selector: 'app-todos-shell',
  standalone: true,
  imports: [TodoQueryBarComponent],
  templateUrl: './todos-shell.component.html',
  styleUrl: './todos-shell.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodosShellComponent implements OnInit {
  private readonly todoApi = inject(TODO_API_SERVICE);
  private readonly destroyRef = inject(DestroyRef);

  readonly validationLimits = TODO_VALIDATION_LIMITS;
  readonly query = signal<NormalizedTodoQuery>(DEFAULT_TODO_QUERY);
  readonly todos = signal<readonly TodoItemDto[]>([]);
  readonly totalCount = signal<number>(0);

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
      .subscribe((response) => {
        this.todos.set(response.items);
        this.totalCount.set(response.totalCount);
      });
  }
}
