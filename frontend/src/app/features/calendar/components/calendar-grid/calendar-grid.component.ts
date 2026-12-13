import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

import { computeTodoDeadlineStatus } from '../../../../core/models/todo.models';
import type {
  TodoDeadlineStatus,
  TodoItemDto,
} from '../../../../core/models/todo.models';
import { formatLocalTimeLabel } from '../../utils/calendar-date.utils';
import type {
  CalendarDayCell,
  CalendarViewMode,
  LocalDateKey,
} from '../../utils/calendar-date.utils';

const MONTH_VIEW_MAX_VISIBLE_TODOS = 3;
const WEEKDAY_SHORT_LABELS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'] as const;

@Component({
  selector: 'app-calendar-grid',
  standalone: true,
  templateUrl: './calendar-grid.component.html',
  styleUrl: './calendar-grid.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CalendarGridComponent {
  readonly viewMode = input<CalendarViewMode>('month');
  readonly days = input<readonly CalendarDayCell[]>([]);
  readonly weekdayHeaders = input<readonly string[]>([]);
  readonly todosByDate = input<ReadonlyMap<LocalDateKey, readonly TodoItemDto[]>>(
    new Map()
  );
  readonly selectedDateKey = input<LocalDateKey>('');
  readonly selectedTodoId = input<number | null>(null);
  readonly loading = input<boolean>(false);
  readonly referenceNow = input<Date>(new Date());

  readonly selectDate = output<Date>();
  readonly createForDate = output<Date>();
  readonly selectTodo = output<TodoItemDto>();

  todosForDay(dateKey: LocalDateKey): readonly TodoItemDto[] {
    return this.todosByDate().get(dateKey) ?? [];
  }

  visibleTodosForDay(dateKey: LocalDateKey): readonly TodoItemDto[] {
    const todos = this.todosForDay(dateKey);
    if (this.viewMode() === 'week') {
      return todos;
    }
    return todos.slice(0, MONTH_VIEW_MAX_VISIBLE_TODOS);
  }

  overflowCount(dateKey: LocalDateKey): number {
    if (this.viewMode() === 'week') {
      return 0;
    }
    return Math.max(0, this.todosForDay(dateKey).length - MONTH_VIEW_MAX_VISIBLE_TODOS);
  }

  deadlineStatus(todo: TodoItemDto): TodoDeadlineStatus {
    return computeTodoDeadlineStatus(todo.deadline, todo.isCompleted, this.referenceNow());
  }

  localTime(todo: TodoItemDto): string {
    return formatLocalTimeLabel(todo.deadline);
  }

  weekdayShort(date: Date): string {
    return WEEKDAY_SHORT_LABELS[date.getDay()];
  }

  monthShort(date: Date): string {
    return new Intl.DateTimeFormat('en-US', { month: 'short' }).format(date);
  }

  onDayClick(day: CalendarDayCell): void {
    this.selectDate.emit(day.date);
  }

  onDayButtonClick(event: MouseEvent, day: CalendarDayCell): void {
    event.stopPropagation();
    this.selectDate.emit(day.date);
  }

  onCreateClick(event: MouseEvent, day: CalendarDayCell): void {
    event.stopPropagation();
    this.createForDate.emit(day.date);
  }

  onTodoClick(event: MouseEvent, todo: TodoItemDto): void {
    event.stopPropagation();
    this.selectTodo.emit(todo);
  }
}
