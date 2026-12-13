import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

import type { TodoStatisticsDto } from '../../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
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
  private readonly destroyRef = inject(DestroyRef);

  readonly statistics = signal<TodoStatisticsDto | null>(null);
  readonly loading = signal<boolean>(true);
  readonly errorMessage = signal<string | null>(null);

  ngOnInit(): void {
    this.todoApi
      .getStatistics()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (stats) => {
          this.statistics.set(stats);
          this.loading.set(false);
        },
        error: () => {
          this.errorMessage.set('Unable to load todo statistics.');
          this.loading.set(false);
        },
      });
  }
}
