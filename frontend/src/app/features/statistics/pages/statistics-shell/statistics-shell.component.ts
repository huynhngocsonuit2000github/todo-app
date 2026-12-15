import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subscription } from 'rxjs';

import type { TodoStatisticsDto } from '../../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import { WorkspaceStateService } from '../../../../core/services/workspace-state.service';
import { TodoStatisticsPanelComponent } from '../../components/todo-statistics-panel/todo-statistics-panel.component';

@Component({
  selector: 'app-statistics-shell',
  standalone: true,
  imports: [TodoStatisticsPanelComponent],
  templateUrl: './statistics-shell.component.html',
  styleUrl: './statistics-shell.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatisticsShellComponent implements OnInit {
  private readonly todoApi = inject(TODO_API_SERVICE);
  private readonly workspaceState = inject(WorkspaceStateService);
  private readonly destroyRef = inject(DestroyRef);
  private loadSubscription: Subscription | null = null;

  readonly statistics = signal<TodoStatisticsDto | null>(null);
  readonly loading = signal<boolean>(true);
  readonly errorMessage = signal<string | null>(null);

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
        this.loadStatistics();
      }
    });
  }

  ngOnInit(): void {
    this.destroyRef.onDestroy(() => {
      this.loadSubscription?.unsubscribe();
    });
    this.loadStatistics();
  }

  private resetWorkspaceViewState(): void {
    this.loadSubscription?.unsubscribe();
    this.statistics.set(null);
    this.errorMessage.set(null);
    this.loading.set(false);
  }

  loadStatistics(): void {
    this.loadSubscription?.unsubscribe();
    const requestGen = this.workspaceState.sessionGeneration();
    this.loading.set(true);
    this.errorMessage.set(null);

    this.loadSubscription = this.todoApi
      .getStatistics()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (stats) => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.statistics.set(stats);
          this.loading.set(false);
        },
        error: () => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.errorMessage.set('Unable to load todo statistics.');
          this.loading.set(false);
        },
      });
  }
}
