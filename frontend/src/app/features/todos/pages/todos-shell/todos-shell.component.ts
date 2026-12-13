import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TODO_VALIDATION_LIMITS } from '../../../core/contracts/todo-contracts';
import { TodoItemDto } from '../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../core/services/todo-api.token';
import { TodoListComponent } from '../../components/todo-list/todo-list.component';

interface WorkspaceSlotSummary {
  label: string;
  detail: string;
}

@Component({
  selector: 'app-todos-shell',
  standalone: true,
  imports: [TodoListComponent],
  templateUrl: './todos-shell.component.html',
  styleUrl: './todos-shell.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodosShellComponent implements OnInit {
  private readonly todoApi = inject(TODO_API_SERVICE);
  private readonly destroyRef = inject(DestroyRef);

  readonly validationLimits = TODO_VALIDATION_LIMITS;
  readonly items = signal<readonly TodoItemDto[]>([]);
  readonly totalCount = signal<number>(0);
  readonly loading = signal<boolean>(true);
  readonly errorMessage = signal<string | null>(null);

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

  private loadTodos(): void {
    this.loading.set(true);
    this.errorMessage.set(null);

    this.todoApi
      .listTodos()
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
