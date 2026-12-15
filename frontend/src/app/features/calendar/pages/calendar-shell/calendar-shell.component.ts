import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subscription, of, switchMap } from 'rxjs';

import {
  TODO_COMPLETION_FILTERS,
  TodoApiError,
  computeTodoDeadlineStatus,
  mapTodoDtoToModel,
  parseIso8601Utc,
} from '../../../../core/models/todo.models';
import type {
  CategoryDto,
  TagDto,
  TodoCompletionFilter,
  TodoDeadlineStatus,
  TodoItem,
  TodoItemDto,
} from '../../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import { TODO_MOCK_CLOCK } from '../../../../core/services/todo-mock.service';
import { WorkspaceStateService } from '../../../../core/services/workspace-state.service';
import { TodoFormComponent } from '../../../todos/components/todo-form/todo-form.component';
import type { TodoFormSubmitEvent } from '../../../todos/components/todo-form/todo-form.component';
import { CalendarGridComponent } from '../../components/calendar-grid/calendar-grid.component';
import {
  buildCalendarRange,
  buildDefaultDeadlineForLocalDate,
  formatCalendarPeriodLabel,
  formatLocalDateTimeLabel,
  formatLocalTimeLabel,
  formatSelectedDateHeading,
  getWeekdayHeaders,
  groupTodosByLocalDate,
  isDateInCalendarRange,
  shiftCalendarAnchor,
  startOfLocalDay,
  toLocalDateKey,
} from '../../utils/calendar-date.utils';
import type { CalendarViewMode } from '../../utils/calendar-date.utils';

export type CalendarSidePanelMode = 'day' | 'detail' | 'create' | 'edit';

@Component({
  selector: 'app-calendar-shell',
  standalone: true,
  imports: [CalendarGridComponent, TodoFormComponent],
  templateUrl: './calendar-shell.component.html',
  styleUrl: './calendar-shell.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CalendarShellComponent implements OnInit {
  private readonly todoApi = inject(TODO_API_SERVICE);
  private readonly mockClock = inject(TODO_MOCK_CLOCK, { optional: true });
  private readonly workspaceState = inject(WorkspaceStateService);
  private readonly destroyRef = inject(DestroyRef);

  private loadSubscription: Subscription | null = null;
  private loadCategoriesSub: Subscription | null = null;
  private loadTagsSub: Subscription | null = null;

  readonly completionFilters = TODO_COMPLETION_FILTERS;
  readonly weekdayHeaders = getWeekdayHeaders(1);

  readonly viewMode = signal<CalendarViewMode>('month');
  readonly anchorDate = signal<Date>(startOfLocalDay(this.nowDate()));
  readonly selectedDate = signal<Date>(startOfLocalDay(this.nowDate()));
  readonly statusFilter = signal<TodoCompletionFilter>('all');

  readonly categories = signal<readonly CategoryDto[]>([]);
  readonly tags = signal<readonly TagDto[]>([]);

  readonly items = signal<readonly TodoItemDto[]>([]);
  readonly loading = signal<boolean>(true);
  readonly errorMessage = signal<string | null>(null);
  readonly actionErrorMessage = signal<string | null>(null);
  readonly statusMessage = signal<string | null>(null);

  readonly panelMode = signal<CalendarSidePanelMode>('day');
  readonly selectedTodo = signal<TodoItemDto | null>(null);
  readonly saving = signal<boolean>(false);
  readonly togglingId = signal<number | null>(null);
  readonly confirmingDeleteId = signal<number | null>(null);
  readonly deletingId = signal<number | null>(null);
  readonly formError = signal<string | null>(null);
  readonly formFieldErrors = signal<Record<string, string[]> | null>(null);

  readonly calendarRange = computed(() =>
    buildCalendarRange(this.anchorDate(), this.viewMode(), this.nowDate(), 1)
  );

  readonly periodLabel = computed(() => formatCalendarPeriodLabel(this.calendarRange()));

  readonly selectedDateKey = computed(() => toLocalDateKey(this.selectedDate()));

  readonly selectedDateHeading = computed(() =>
    formatSelectedDateHeading(this.selectedDate())
  );

  readonly todosByDate = computed(() => groupTodosByLocalDate(this.items()));

  readonly selectedDayTodos = computed(
    () => this.todosByDate().get(this.selectedDateKey()) ?? []
  );

  readonly createDefaultDeadline = computed(() =>
    buildDefaultDeadlineForLocalDate(this.selectedDate())
  );

  readonly detailTodo = computed<TodoItemDto | null>(() =>
    this.panelMode() === 'detail' ? this.selectedTodo() : null
  );

  readonly editingTodoModel = computed<TodoItem | null>(() => {
    if (this.panelMode() !== 'edit') {
      return null;
    }
    const todo = this.selectedTodo();
    return todo === null ? null : mapTodoDtoToModel(todo, this.nowDate());
  });

  readonly scheduledSummaryLabel = computed(() => {
    const count = this.items().length;
    return count === 1 ? '1 scheduled todo' : `${count} scheduled todos`;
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
        this.loadCalendarTodos();
        this.loadCategoriesAndTags();
      }
    });
  }

  ngOnInit(): void {
    this.destroyRef.onDestroy(() => {
      this.loadSubscription?.unsubscribe();
      this.loadCategoriesSub?.unsubscribe();
      this.loadTagsSub?.unsubscribe();
    });
    this.loadCalendarTodos();
    this.loadCategoriesAndTags();
  }

  private resetWorkspaceViewState(): void {
    this.loadSubscription?.unsubscribe();
    this.loadCategoriesSub?.unsubscribe();
    this.loadTagsSub?.unsubscribe();
    this.items.set([]);
    this.categories.set([]);
    this.tags.set([]);
    this.selectedTodo.set(null);
    this.confirmingDeleteId.set(null);
    this.togglingId.set(null);
    this.deletingId.set(null);
    this.saving.set(false);
    this.loading.set(false);
    this.panelMode.set('day');
    this.statusFilter.set('all');
    this.statusMessage.set(null);
    this.errorMessage.set(null);
    this.actionErrorMessage.set(null);
    this.clearFormErrors();
  }

  private loadCategoriesAndTags(): void {
    const requestGen = this.workspaceState.sessionGeneration();
    this.loadCategoriesSub?.unsubscribe();
    this.loadCategoriesSub = this.todoApi
      .listCategories()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (categories) => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.categories.set(categories);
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

  nowDate(): Date {
    return this.mockClock ? this.mockClock() : new Date();
  }

  setViewMode(mode: CalendarViewMode): void {
    if (this.viewMode() === mode) {
      return;
    }

    this.viewMode.set(mode);
    this.anchorDate.set(startOfLocalDay(this.selectedDate()));
    this.loadCalendarTodos();
  }

  navigatePrevious(): void {
    this.navigateBy(-1);
  }

  navigateNext(): void {
    this.navigateBy(1);
  }

  goToToday(): void {
    const today = startOfLocalDay(this.nowDate());
    this.anchorDate.set(today);
    this.selectedDate.set(today);
    this.statusMessage.set(null);
    this.loadCalendarTodos();
  }

  setStatusFilter(status: TodoCompletionFilter): void {
    if (this.statusFilter() === status) {
      return;
    }

    this.statusFilter.set(status);
    this.loadCalendarTodos();
  }

  statusFilterLabel(filter: TodoCompletionFilter): string {
    switch (filter) {
      case 'all':
        return 'All';
      case 'active':
        return 'Active';
      case 'completed':
        return 'Completed';
    }
  }

  loadCalendarTodos(): void {
    this.loadSubscription?.unsubscribe();
    const requestGen = this.workspaceState.sessionGeneration();
    this.loading.set(true);
    this.errorMessage.set(null);

    const range = this.calendarRange();

    this.loadSubscription = this.todoApi
      .listTodos({
        deadline: 'hasDeadline',
        deadlineFrom: range.queryFromUtc,
        deadlineTo: range.queryToUtc,
        status: this.statusFilter(),
        sortBy: 'deadline',
        sortDirection: 'asc',
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          const scheduled = response.items.filter((item) => item.deadline !== null);
          this.items.set(scheduled);

          const activeTodo = this.selectedTodo();
          if (activeTodo !== null) {
            const refreshed = scheduled.find((item) => item.id === activeTodo.id);
            if (refreshed !== undefined) {
              this.selectedTodo.set(refreshed);
            }
          }

          this.loading.set(false);
        },
        error: (err: unknown) => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.errorMessage.set(
            this.extractErrorMessage(err, 'Unable to load calendar deadlines.')
          );
          this.loading.set(false);
        },
      });
  }

  onSelectDate(date: Date): void {
    this.selectedDate.set(startOfLocalDay(date));
    this.selectedTodo.set(null);
    this.confirmingDeleteId.set(null);
    this.actionErrorMessage.set(null);
    this.clearFormErrors();
    this.panelMode.set('day');
  }

  onCreateForDate(date: Date): void {
    this.selectedDate.set(startOfLocalDay(date));
    this.selectedTodo.set(null);
    this.confirmingDeleteId.set(null);
    this.actionErrorMessage.set(null);
    this.statusMessage.set(null);
    this.clearFormErrors();
    this.panelMode.set('create');
  }

  startCreateForSelectedDate(): void {
    this.onCreateForDate(this.selectedDate());
  }

  onSelectTodo(todo: TodoItemDto): void {
    this.selectedTodo.set(todo);
    if (todo.deadline !== null) {
      const parsed = parseIso8601Utc(todo.deadline);
      if (parsed !== null) {
        this.selectedDate.set(startOfLocalDay(parsed));
      }
    }
    this.confirmingDeleteId.set(null);
    this.actionErrorMessage.set(null);
    this.clearFormErrors();
    this.panelMode.set('detail');
  }

  startEditSelectedTodo(): void {
    if (this.selectedTodo() === null) {
      return;
    }

    this.confirmingDeleteId.set(null);
    this.actionErrorMessage.set(null);
    this.statusMessage.set(null);
    this.clearFormErrors();
    this.panelMode.set('edit');
  }

  backToDayOverview(): void {
    this.selectedTodo.set(null);
    this.confirmingDeleteId.set(null);
    this.clearFormErrors();
    this.panelMode.set('day');
  }

  onFormCancel(): void {
    this.clearFormErrors();
    if (this.selectedTodo() !== null) {
      this.panelMode.set('detail');
      return;
    }
    this.panelMode.set('day');
  }

  onFormSubmit(event: TodoFormSubmitEvent): void {
    this.saving.set(true);
    this.actionErrorMessage.set(null);
    this.clearFormErrors();

    if (event.mode === 'create') {
      this.todoApi
        .createTodo(event.createRequest)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: (created) => {
            this.saving.set(false);
            this.handleSavedTodo(created, 'create');
          },
          error: (err: unknown) => {
            this.handleSaveError(err, 'Unable to create todo.');
          },
        });
      return;
    }

    const previous = this.selectedTodo();
    const completionChanged =
      previous !== null && previous.isCompleted !== event.updateRequest.isCompleted;

    this.todoApi
      .updateTodo(event.todoId, event.updateRequest)
      .pipe(
        switchMap((updated) =>
          completionChanged
            ? this.todoApi.updateTodoCompletion(event.todoId, {
                isCompleted: event.updateRequest.isCompleted,
              })
            : of(updated)
        ),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: (updated) => {
          this.saving.set(false);
          this.handleSavedTodo(updated, 'edit');
        },
        error: (err: unknown) => {
          this.handleSaveError(err, 'Unable to update todo.');
        },
      });
  }

  onToggleTodoCompletion(todo: TodoItemDto): void {
    this.actionErrorMessage.set(null);
    this.togglingId.set(todo.id);

    this.todoApi
      .updateTodoCompletion(todo.id, { isCompleted: !todo.isCompleted })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (updated) => {
          this.togglingId.set(null);
          if (this.selectedTodo()?.id === updated.id) {
            this.selectedTodo.set(updated);
          }
          this.statusMessage.set(
            updated.isCompleted
              ? `Marked "${updated.title}" as completed.`
              : `Reopened "${updated.title}".`
          );
          this.loadCalendarTodos();
        },
        error: (err: unknown) => {
          this.togglingId.set(null);
          this.actionErrorMessage.set(
            this.extractErrorMessage(err, 'Unable to update completion state.')
          );
        },
      });
  }

  requestDelete(todoId: number): void {
    this.confirmingDeleteId.set(todoId);
  }

  cancelDelete(): void {
    this.confirmingDeleteId.set(null);
  }

  confirmDelete(todo: TodoItemDto): void {
    this.actionErrorMessage.set(null);
    this.confirmingDeleteId.set(null);
    this.deletingId.set(todo.id);

    this.todoApi
      .deleteTodo(todo.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.deletingId.set(null);
          if (this.selectedTodo()?.id === todo.id) {
            this.selectedTodo.set(null);
            this.panelMode.set('day');
          }
          this.statusMessage.set(`Deleted "${todo.title}".`);
          this.loadCalendarTodos();
        },
        error: (err: unknown) => {
          this.deletingId.set(null);
          this.actionErrorMessage.set(
            this.extractErrorMessage(err, 'Unable to delete todo.')
          );
        },
      });
  }

  deadlineStatus(todo: TodoItemDto): TodoDeadlineStatus {
    return computeTodoDeadlineStatus(todo.deadline, todo.isCompleted, this.nowDate());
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

  formatTime(deadline: string | null): string {
    return formatLocalTimeLabel(deadline);
  }

  formatDateTime(deadline: string | null): string {
    return formatLocalDateTimeLabel(deadline);
  }

  private navigateBy(step: -1 | 1): void {
    const shifted = shiftCalendarAnchor(this.anchorDate(), this.viewMode(), step);
    this.anchorDate.set(shifted);
    this.selectedDate.set(shifted);
    this.statusMessage.set(null);
    this.loadCalendarTodos();
  }

  private handleSavedTodo(saved: TodoItemDto, mode: 'create' | 'edit'): void {
    const verb = mode === 'create' ? 'Created' : 'Updated';

    if (saved.deadline === null) {
      this.selectedTodo.set(null);
      this.panelMode.set('day');
      this.statusMessage.set(
        mode === 'create'
          ? `Created "${saved.title}" without a deadline. View it in the Todos list.`
          : `Updated "${saved.title}". Removed from calendar because its deadline was cleared.`
      );
      this.loadCalendarTodos();
      return;
    }

    const parsed = parseIso8601Utc(saved.deadline);
    if (parsed !== null) {
      const localDay = startOfLocalDay(parsed);
      this.selectedDate.set(localDay);
      if (!isDateInCalendarRange(localDay, this.calendarRange())) {
        this.anchorDate.set(localDay);
      }
    }

    this.selectedTodo.set(saved);
    this.panelMode.set('detail');
    this.statusMessage.set(`${verb} "${saved.title}".`);
    this.loadCalendarTodos();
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
