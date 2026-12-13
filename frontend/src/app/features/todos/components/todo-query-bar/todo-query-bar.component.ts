import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';

import {
  DEFAULT_TODO_QUERY,
  SORT_DIRECTIONS,
  TODO_COMPLETION_FILTERS,
  TODO_DEADLINE_FILTERS,
  TODO_PRIORITY_FILTERS,
  TODO_SORT_FIELDS,
} from '../../../../core/models/todo.models';
import type {
  CategoryDto,
  NormalizedTodoQuery,
  SortDirection,
  TagDto,
  TodoCompletionFilter,
  TodoDeadlineFilter,
  TodoPriorityFilter,
  TodoQueryParameters,
  TodoSortField,
} from '../../../../core/models/todo.models';

const STATUS_LABELS: Record<TodoCompletionFilter, string> = {
  all: 'All',
  active: 'Active',
  completed: 'Completed',
};

const PRIORITY_FILTER_LABELS: Record<TodoPriorityFilter, string> = {
  all: 'All Priorities',
  low: 'Low',
  medium: 'Medium',
  high: 'High',
};

const DEADLINE_LABELS: Record<TodoDeadlineFilter, string> = {
  all: 'All Deadlines',
  overdue: 'Overdue',
  dueToday: 'Due Today',
  upcoming: 'Upcoming',
  hasDeadline: 'Has Deadline',
  none: 'No Deadline',
};

const SORT_FIELD_LABELS: Record<TodoSortField, string> = {
  createdAt: 'Created Date',
  deadline: 'Deadline',
  title: 'Title',
  isCompleted: 'Completion',
  priority: 'Priority',
};

const SORT_DIRECTION_LABELS: Record<SortDirection, string> = {
  desc: 'Descending',
  asc: 'Ascending',
};

@Component({
  selector: 'app-todo-query-bar',
  standalone: true,
  templateUrl: './todo-query-bar.component.html',
  styleUrl: './todo-query-bar.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodoQueryBarComponent {
  readonly query = input<NormalizedTodoQuery>(DEFAULT_TODO_QUERY);
  readonly totalCount = input<number>(0);
  readonly categories = input<readonly CategoryDto[]>([]);
  readonly tags = input<readonly TagDto[]>([]);

  readonly queryChange = output<TodoQueryParameters>();
  readonly resetQuery = output<void>();

  readonly statusFilters = TODO_COMPLETION_FILTERS;
  readonly priorityFilters = TODO_PRIORITY_FILTERS;
  readonly deadlineFilters = TODO_DEADLINE_FILTERS;
  readonly sortFields = TODO_SORT_FIELDS;
  readonly sortDirections = SORT_DIRECTIONS;

  readonly statusLabels = STATUS_LABELS;
  readonly priorityLabels = PRIORITY_FILTER_LABELS;
  readonly deadlineLabels = DEADLINE_LABELS;
  readonly sortFieldLabels = SORT_FIELD_LABELS;
  readonly sortDirectionLabels = SORT_DIRECTION_LABELS;

  readonly hasActiveFilters = computed(() => {
    const current = this.query();
    return (
      current.search.trim().length > 0 ||
      current.status !== DEFAULT_TODO_QUERY.status ||
      current.priority !== DEFAULT_TODO_QUERY.priority ||
      current.deadline !== DEFAULT_TODO_QUERY.deadline ||
      current.sortBy !== DEFAULT_TODO_QUERY.sortBy ||
      current.sortDirection !== DEFAULT_TODO_QUERY.sortDirection ||
      current.categoryId != null ||
      current.tagId != null
    );
  });

  onCategoryChange(event: Event): void {
    const raw = (event.target as HTMLSelectElement).value;
    const categoryId = raw ? Number(raw) : null;
    this.emitQuery({ categoryId });
  }

  onTagChange(event: Event): void {
    const raw = (event.target as HTMLSelectElement).value;
    const tagId = raw ? Number(raw) : null;
    this.emitQuery({ tagId });
  }

  onSearchInput(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.emitQuery({ search: value });
  }

  onStatusSelect(status: TodoCompletionFilter): void {
    if (status !== this.query().status) {
      this.emitQuery({ status });
    }
  }

  onPriorityChange(event: Event): void {
    const priority = (event.target as HTMLSelectElement).value as TodoPriorityFilter;
    this.emitQuery({ priority });
  }

  onDeadlineChange(event: Event): void {
    const deadline = (event.target as HTMLSelectElement).value as TodoDeadlineFilter;
    this.emitQuery({ deadline });
  }

  onSortByChange(event: Event): void {
    const sortBy = (event.target as HTMLSelectElement).value as TodoSortField;
    this.emitQuery({ sortBy });
  }

  onSortDirectionChange(event: Event): void {
    const sortDirection = (event.target as HTMLSelectElement).value as SortDirection;
    this.emitQuery({ sortDirection });
  }

  onReset(): void {
    this.resetQuery.emit();
  }

  private emitQuery(patch: Partial<TodoQueryParameters>): void {
    const current = this.query();
    this.queryChange.emit({
      search: patch.search ?? current.search,
      status: patch.status ?? current.status,
      priority: patch.priority ?? current.priority,
      deadline: patch.deadline ?? current.deadline,
      sortBy: patch.sortBy ?? current.sortBy,
      sortDirection: patch.sortDirection ?? current.sortDirection,
      categoryId: 'categoryId' in patch ? patch.categoryId : (current.categoryId ?? null),
      tagId: 'tagId' in patch ? patch.tagId : (current.tagId ?? null),
    });
  }
}
