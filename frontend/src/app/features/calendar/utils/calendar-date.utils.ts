import { parseIso8601Utc } from '../../../core/models/todo.models';
import type {
  IsoUtcDateTimeString,
  TodoItemDto,
} from '../../../core/models/todo.models';

export type CalendarViewMode = 'month' | 'week';

/**
 * Local calendar date key formatted as `YYYY-MM-DD`.
 * Always computed in the user's local timezone (or an explicit UTC offset in minutes),
 * never by slicing a UTC ISO string.
 */
export type LocalDateKey = string;

export interface LocalDateParts {
  readonly year: number;
  readonly month: number; // 1..12
  readonly day: number; // 1..31
}

export interface CalendarDayCell {
  readonly date: Date;
  readonly dateKey: LocalDateKey;
  readonly dayOfMonth: number;
  readonly isCurrentMonth: boolean;
  readonly isToday: boolean;
  readonly isWeekend: boolean;
}

export interface CalendarRange {
  readonly viewMode: CalendarViewMode;
  readonly anchorDate: Date;
  readonly startDate: Date;
  readonly endDate: Date;
  readonly queryFromUtc: IsoUtcDateTimeString;
  readonly queryToUtc: IsoUtcDateTimeString;
  readonly days: readonly CalendarDayCell[];
}

const WEEKDAY_NAMES_SHORT = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'] as const;

/**
 * Returns a Date representing local midnight (`00:00:00.000`) for the given date.
 */
export function startOfLocalDay(date: Date): Date {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate(), 0, 0, 0, 0);
}

/**
 * Returns a Date representing the last local millisecond (`23:59:59.999`) for the given date.
 */
export function endOfLocalDay(date: Date): Date {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate(), 23, 59, 59, 999);
}

/**
 * Formats calendar date parts (`year`, 1-based `month`, `day`) as `YYYY-MM-DD`.
 */
export function formatLocalDateKey(year: number, month: number, day: number): LocalDateKey {
  const y = String(year).padStart(4, '0');
  const m = String(month).padStart(2, '0');
  const d = String(day).padStart(2, '0');
  return `${y}-${m}-${d}`;
}

/**
 * Computes the local `YYYY-MM-DD` date key for a Date instance.
 * When `utcOffsetMinutes` is provided (e.g. `-300` for UTC-05:00, `+540` for UTC+09:00),
 * resolves the calendar date in that fixed offset instead of the host timezone.
 */
export function toLocalDateKey(date: Date, utcOffsetMinutes?: number): LocalDateKey {
  if (utcOffsetMinutes !== undefined) {
    const shifted = new Date(date.getTime() + utcOffsetMinutes * 60_000);
    return formatLocalDateKey(
      shifted.getUTCFullYear(),
      shifted.getUTCMonth() + 1,
      shifted.getUTCDate()
    );
  }

  return formatLocalDateKey(date.getFullYear(), date.getMonth() + 1, date.getDate());
}

/**
 * Resolves the local `YYYY-MM-DD` date key for an ISO-8601 UTC/offset deadline string.
 * Returns `null` when the deadline is null, empty, or malformed.
 */
export function getTodoLocalDateKey(
  deadline: IsoUtcDateTimeString | null,
  utcOffsetMinutes?: number
): LocalDateKey | null {
  if (deadline === null) {
    return null;
  }

  const parsed = parseIso8601Utc(deadline);
  if (parsed === null) {
    return null;
  }

  return toLocalDateKey(parsed, utcOffsetMinutes);
}

/**
 * Computes inclusive UTC boundary ISO timestamps (`fromUtc`, `toUtc`) covering local calendar dates
 * from `startParts` (`00:00:00.000` local) through `endParts` (`23:59:59.999` local).
 * When `utcOffsetMinutes` is omitted, uses native local Date construction (DST-aware).
 */
export function computeUtcRangeForLocalDates(
  startParts: LocalDateParts,
  endParts: LocalDateParts,
  utcOffsetMinutes?: number
): { readonly fromUtc: IsoUtcDateTimeString; readonly toUtc: IsoUtcDateTimeString } {
  if (utcOffsetMinutes !== undefined) {
    const fromMs =
      Date.UTC(startParts.year, startParts.month - 1, startParts.day, 0, 0, 0, 0) -
      utcOffsetMinutes * 60_000;
    const toMs =
      Date.UTC(endParts.year, endParts.month - 1, endParts.day, 23, 59, 59, 999) -
      utcOffsetMinutes * 60_000;

    return {
      fromUtc: new Date(fromMs).toISOString(),
      toUtc: new Date(toMs).toISOString(),
    };
  }

  const startLocal = new Date(
    startParts.year,
    startParts.month - 1,
    startParts.day,
    0,
    0,
    0,
    0
  );
  const endLocal = new Date(
    endParts.year,
    endParts.month - 1,
    endParts.day,
    23,
    59,
    59,
    999
  );

  return {
    fromUtc: startLocal.toISOString(),
    toUtc: endLocal.toISOString(),
  };
}

/**
 * Returns the ordered 7 weekday column headers matching `weekStartsOn` (`0` = Sunday, `1` = Monday).
 */
export function getWeekdayHeaders(weekStartsOn: 0 | 1 = 1): readonly string[] {
  const headers: string[] = [];
  for (let offset = 0; offset < 7; offset++) {
    headers.push(WEEKDAY_NAMES_SHORT[(weekStartsOn + offset) % 7]);
  }
  return headers;
}

/**
 * Returns the local midnight Date of the first day of the week containing `date`.
 */
export function startOfLocalWeek(date: Date, weekStartsOn: 0 | 1 = 1): Date {
  const localMidnight = startOfLocalDay(date);
  const diff = (localMidnight.getDay() - weekStartsOn + 7) % 7;
  return new Date(
    localMidnight.getFullYear(),
    localMidnight.getMonth(),
    localMidnight.getDate() - diff,
    0,
    0,
    0,
    0
  );
}

/**
 * Builds the visible calendar grid cells and inclusive UTC query range for week or month view.
 */
export function buildCalendarRange(
  anchorDate: Date,
  viewMode: CalendarViewMode,
  todayReference: Date = new Date(),
  weekStartsOn: 0 | 1 = 1,
  utcOffsetMinutes?: number
): CalendarRange {
  const normalizedAnchor = startOfLocalDay(anchorDate);
  const todayKey = toLocalDateKey(todayReference, utcOffsetMinutes);

  let firstGridDay: Date;
  let totalDays: number;

  if (viewMode === 'week') {
    firstGridDay = startOfLocalWeek(normalizedAnchor, weekStartsOn);
    totalDays = 7;
  } else {
    const monthStart = new Date(
      normalizedAnchor.getFullYear(),
      normalizedAnchor.getMonth(),
      1,
      0,
      0,
      0,
      0
    );
    const daysInMonth = new Date(
      normalizedAnchor.getFullYear(),
      normalizedAnchor.getMonth() + 1,
      0
    ).getDate();
    const leadingDays = (monthStart.getDay() - weekStartsOn + 7) % 7;
    firstGridDay = new Date(
      monthStart.getFullYear(),
      monthStart.getMonth(),
      1 - leadingDays,
      0,
      0,
      0,
      0
    );
    totalDays = Math.ceil((leadingDays + daysInMonth) / 7) * 7;
  }

  const days: CalendarDayCell[] = [];
  for (let index = 0; index < totalDays; index++) {
    const cellDate = new Date(
      firstGridDay.getFullYear(),
      firstGridDay.getMonth(),
      firstGridDay.getDate() + index,
      0,
      0,
      0,
      0
    );
    const dateKey = formatLocalDateKey(
      cellDate.getFullYear(),
      cellDate.getMonth() + 1,
      cellDate.getDate()
    );
    const dayOfWeek = cellDate.getDay();

    days.push({
      date: cellDate,
      dateKey,
      dayOfMonth: cellDate.getDate(),
      isCurrentMonth:
        viewMode === 'week'
          ? true
          : cellDate.getMonth() === normalizedAnchor.getMonth() &&
            cellDate.getFullYear() === normalizedAnchor.getFullYear(),
      isToday: dateKey === todayKey,
      isWeekend: dayOfWeek === 0 || dayOfWeek === 6,
    });
  }

  const startDate = startOfLocalDay(days[0].date);
  const endDate = endOfLocalDay(days[days.length - 1].date);

  const utcBounds = computeUtcRangeForLocalDates(
    {
      year: startDate.getFullYear(),
      month: startDate.getMonth() + 1,
      day: startDate.getDate(),
    },
    {
      year: endDate.getFullYear(),
      month: endDate.getMonth() + 1,
      day: endDate.getDate(),
    },
    utcOffsetMinutes
  );

  return {
    viewMode,
    anchorDate: normalizedAnchor,
    startDate,
    endDate,
    queryFromUtc: utcBounds.fromUtc,
    queryToUtc: utcBounds.toUtc,
    days,
  };
}

/**
 * Navigates forward (`+1`) or backward (`-1`) by one week or one month.
 * Clamps the day of month when stepping across shorter months (e.g. Jan 31 -> Feb 28/29).
 */
export function shiftCalendarAnchor(
  anchorDate: Date,
  viewMode: CalendarViewMode,
  step: -1 | 1
): Date {
  const normalized = startOfLocalDay(anchorDate);

  if (viewMode === 'week') {
    return new Date(
      normalized.getFullYear(),
      normalized.getMonth(),
      normalized.getDate() + step * 7,
      0,
      0,
      0,
      0
    );
  }

  const targetMonthStart = new Date(
    normalized.getFullYear(),
    normalized.getMonth() + step,
    1,
    0,
    0,
    0,
    0
  );
  const maxDayInTargetMonth = new Date(
    targetMonthStart.getFullYear(),
    targetMonthStart.getMonth() + 1,
    0
  ).getDate();
  const clampedDay = Math.min(normalized.getDate(), maxDayInTargetMonth);

  return new Date(
    targetMonthStart.getFullYear(),
    targetMonthStart.getMonth(),
    clampedDay,
    0,
    0,
    0,
    0
  );
}

/**
 * Checks whether a local date falls inside the visible calendar range.
 */
export function isDateInCalendarRange(date: Date, range: CalendarRange): boolean {
  const key = toLocalDateKey(date);
  return range.days.some((day) => day.dateKey === key);
}

/**
 * Builds a default local deadline Date for a selected calendar day (defaults to 09:00 local time).
 */
export function buildDefaultDeadlineForLocalDate(
  date: Date,
  hours = 9,
  minutes = 0
): Date {
  return new Date(
    date.getFullYear(),
    date.getMonth(),
    date.getDate(),
    hours,
    minutes,
    0,
    0
  );
}

/**
 * Groups todos with valid deadlines by their local `YYYY-MM-DD` date key.
 * Todos without a deadline (`null`) or with unparseable deadlines are excluded.
 * Items within each date bucket are sorted chronologically by deadline, then by ID ascending.
 */
export function groupTodosByLocalDate(
  items: readonly TodoItemDto[],
  utcOffsetMinutes?: number
): ReadonlyMap<LocalDateKey, readonly TodoItemDto[]> {
  const buckets = new Map<LocalDateKey, Array<{ todo: TodoItemDto; deadlineMs: number }>>();

  for (const todo of items) {
    if (todo.deadline === null) {
      continue;
    }

    const parsed = parseIso8601Utc(todo.deadline);
    if (parsed === null) {
      continue;
    }

    const key = toLocalDateKey(parsed, utcOffsetMinutes);
    const existing = buckets.get(key);
    const entry = { todo, deadlineMs: parsed.getTime() };
    if (existing !== undefined) {
      existing.push(entry);
    } else {
      buckets.set(key, [entry]);
    }
  }

  const result = new Map<LocalDateKey, readonly TodoItemDto[]>();
  for (const [key, entries] of buckets.entries()) {
    entries.sort((a, b) => {
      if (a.deadlineMs !== b.deadlineMs) {
        return a.deadlineMs - b.deadlineMs;
      }
      return a.todo.id - b.todo.id;
    });
    result.set(
      key,
      entries.map((entry) => entry.todo)
    );
  }

  return result;
}

/**
 * Formats the active calendar period heading (e.g. "December 2026" or "Dec 14 – 20, 2026").
 */
export function formatCalendarPeriodLabel(range: CalendarRange): string {
  if (range.viewMode === 'month') {
    return new Intl.DateTimeFormat('en-US', {
      month: 'long',
      year: 'numeric',
    }).format(range.anchorDate);
  }

  const first = range.days[0].date;
  const last = range.days[range.days.length - 1].date;
  const shortMonth = new Intl.DateTimeFormat('en-US', { month: 'short' });

  if (
    first.getFullYear() === last.getFullYear() &&
    first.getMonth() === last.getMonth()
  ) {
    return `${shortMonth.format(first)} ${first.getDate()} – ${last.getDate()}, ${last.getFullYear()}`;
  }

  if (first.getFullYear() === last.getFullYear()) {
    return `${shortMonth.format(first)} ${first.getDate()} – ${shortMonth.format(last)} ${last.getDate()}, ${last.getFullYear()}`;
  }

  return `${shortMonth.format(first)} ${first.getDate()}, ${first.getFullYear()} – ${shortMonth.format(last)} ${last.getDate()}, ${last.getFullYear()}`;
}

/**
 * Formats a selected local date as a readable heading (e.g. "Sunday, December 13, 2026").
 */
export function formatSelectedDateHeading(date: Date): string {
  return new Intl.DateTimeFormat('en-US', {
    weekday: 'long',
    month: 'long',
    day: 'numeric',
    year: 'numeric',
  }).format(date);
}

/**
 * Formats a UTC deadline string as a local time label (e.g. "02:30 PM").
 */
export function formatLocalTimeLabel(deadline: IsoUtcDateTimeString | null): string {
  if (deadline === null) {
    return '';
  }

  const parsed = parseIso8601Utc(deadline);
  if (parsed === null) {
    return '';
  }

  return new Intl.DateTimeFormat('en-US', {
    hour: 'numeric',
    minute: '2-digit',
  }).format(parsed);
}

/**
 * Formats a UTC deadline string as a full local date and time label.
 */
export function formatLocalDateTimeLabel(deadline: IsoUtcDateTimeString | null): string {
  if (deadline === null) {
    return 'No deadline';
  }

  const parsed = parseIso8601Utc(deadline);
  if (parsed === null) {
    return 'No deadline';
  }

  return new Intl.DateTimeFormat('en-US', {
    weekday: 'short',
    month: 'short',
    day: 'numeric',
    year: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
  }).format(parsed);
}
