import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';

import { Subscription } from 'rxjs';
import {
  SubtaskItemDto,
  TODO_VALIDATION_LIMITS,
} from '../../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import { WorkspaceStateService } from '../../../../core/services/workspace-state.service';

@Component({
  selector: 'app-subtask-checklist',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './subtask-checklist.component.html',
  styleUrl: './subtask-checklist.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SubtaskChecklistComponent {
  private readonly todoApi = inject(TODO_API_SERVICE);
  private readonly workspaceState = inject(WorkspaceStateService);

  readonly todoId = input.required<number>();
  readonly maxTitleLength = TODO_VALIDATION_LIMITS.titleMaxLength;

  readonly subtasks = signal<readonly SubtaskItemDto[]>([]);
  readonly loading = signal<boolean>(false);
  readonly pending = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);
  readonly newTitle = signal<string>('');
  readonly editingSubtaskId = signal<number | null>(null);
  readonly editingTitle = signal<string>('');

  readonly totalCount = computed(() => this.subtasks().length);
  readonly completedCount = computed(
    () => this.subtasks().filter((s) => s.isCompleted).length
  );
  readonly completionPercentage = computed(() => {
    const total = this.totalCount();
    return total === 0 ? 0 : Math.round((this.completedCount() * 100) / total);
  });

  constructor() {
    let lastGeneration = this.workspaceState.sessionGeneration();
    effect((onCleanup) => {
      const id = this.todoId();
      const generation = this.workspaceState.sessionGeneration();
      this.editingSubtaskId.set(null);
      this.editingTitle.set('');
      this.newTitle.set('');
      if (generation !== lastGeneration) {
        lastGeneration = generation;
        this.subtasks.set([]);
        this.errorMessage.set(null);
        if (this.workspaceState.activeUserId() === null) {
          return;
        }
      }
      const sub = this.loadSubtasks(id);
      onCleanup(() => sub.unsubscribe());
    });
  }

  loadSubtasks(todoId: number): Subscription {
    const requestGen = this.workspaceState.sessionGeneration();
    this.loading.set(true);
    this.errorMessage.set(null);

    return this.todoApi.getSubtasks(todoId).subscribe({
      next: (response) => {
        if (requestGen !== this.workspaceState.sessionGeneration()) {
          return;
        }
        this.subtasks.set(response.items);
        this.loading.set(false);
      },
      error: () => {
        if (requestGen !== this.workspaceState.sessionGeneration()) {
          return;
        }
        this.errorMessage.set('Unable to load subtasks.');
        this.loading.set(false);
      },
    });
  }

  addSubtask(): void {
    const title = this.newTitle().trim();
    if (!title || this.pending()) {
      return;
    }

    this.pending.set(true);
    this.errorMessage.set(null);

    this.todoApi.createSubtask(this.todoId(), { title }).subscribe({
      next: (created) => {
        this.subtasks.update((items) => [...items, created]);
        this.newTitle.set('');
        this.pending.set(false);
      },
      error: () => {
        this.errorMessage.set('Unable to add subtask.');
        this.pending.set(false);
      },
    });
  }

  toggleSubtask(subtask: SubtaskItemDto): void {
    if (this.pending()) {
      return;
    }

    this.pending.set(true);
    this.errorMessage.set(null);

    this.todoApi
      .updateSubtaskCompletion(this.todoId(), subtask.id, {
        isCompleted: !subtask.isCompleted,
      })
      .subscribe({
        next: (updated) => {
          this.subtasks.update((items) =>
            items.map((item) => (item.id === updated.id ? updated : item))
          );
          this.pending.set(false);
        },
        error: () => {
          this.errorMessage.set('Unable to update subtask.');
          this.pending.set(false);
        },
      });
  }

  startEdit(subtask: SubtaskItemDto): void {
    this.editingSubtaskId.set(subtask.id);
    this.editingTitle.set(subtask.title);
  }

  cancelEdit(): void {
    this.editingSubtaskId.set(null);
    this.editingTitle.set('');
  }

  saveEdit(subtask: SubtaskItemDto): void {
    const title = this.editingTitle().trim();
    if (!title || this.pending()) {
      return;
    }

    this.pending.set(true);
    this.errorMessage.set(null);

    this.todoApi
      .updateSubtask(this.todoId(), subtask.id, {
        title,
        isCompleted: subtask.isCompleted,
      })
      .subscribe({
        next: (updated) => {
          this.subtasks.update((items) =>
            items.map((item) => (item.id === updated.id ? updated : item))
          );
          this.editingSubtaskId.set(null);
          this.editingTitle.set('');
          this.pending.set(false);
        },
        error: () => {
          this.errorMessage.set('Unable to save subtask.');
          this.pending.set(false);
        },
      });
  }

  deleteSubtask(subtask: SubtaskItemDto): void {
    if (this.pending()) {
      return;
    }

    this.pending.set(true);
    this.errorMessage.set(null);

    this.todoApi.deleteSubtask(this.todoId(), subtask.id).subscribe({
      next: () => {
        this.subtasks.update((items) =>
          items.filter((item) => item.id !== subtask.id)
        );
        this.pending.set(false);
      },
      error: () => {
        this.errorMessage.set('Unable to delete subtask.');
        this.pending.set(false);
      },
    });
  }
}
