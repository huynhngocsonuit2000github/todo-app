import type { TodoItemDto } from '../../../core/models/todo.models';
import {
  buildCalendarRange,
  buildDefaultDeadlineForLocalDate,
  computeUtcRangeForLocalDates,
  formatCalendarPeriodLabel,
  getTodoLocalDateKey,
  getWeekdayHeaders,
  groupTodosByLocalDate,
  isDateInCalendarRange,
  shiftCalendarAnchor,
  startOfLocalWeek,
  toLocalDateKey,
} from './calendar-date.utils';

describe('calendar-date.utils', () => {
  function makeTodo(
    id: number,
    title: string,
    deadline: string | null,
    isCompleted = false
  ): TodoItemDto {
    return {
      id,
      title,
      description: '',
      isCompleted,
      createdAt: '2026-12-01T08:00:00.000Z',
      deadline,
      priority: 'medium',
    };
  }

  describe('weekday headers and week calculations', () => {
    it('returns Monday-first and Sunday-first weekday headers', () => {
      expect(getWeekdayHeaders(1)).toEqual([
        'Mon',
        'Tue',
        'Wed',
        'Thu',
        'Fri',
        'Sat',
        'Sun',
      ]);
      expect(getWeekdayHeaders(0)).toEqual([
        'Sun',
        'Mon',
        'Tue',
        'Wed',
        'Thu',
        'Fri',
        'Sat',
      ]);
    });

    it('calculates Monday-first week range spanning across month and year boundaries', () => {
      // Dec 31, 2026 is a Thursday -> week is Mon Dec 28, 2026 to Sun Jan 3, 2027
      const anchor = new Date(2026, 11, 31);
      const today = new Date(2026, 11, 31);
      const range = buildCalendarRange(anchor, 'week', today, 1);

      expect(range.days.length).toBe(7);
      expect(range.days[0].dateKey).toBe('2026-12-28');
      expect(range.days[6].dateKey).toBe('2027-01-03');
      expect(range.days[3].dateKey).toBe('2026-12-31');
      expect(range.days[3].isToday).toBeTrue();
      expect(range.days.every((day) => day.isCurrentMonth)).toBeTrue();
      expect(formatCalendarPeriodLabel(range)).toBe('Dec 28, 2026 – Jan 3, 2027');
    });

    it('calculates startOfLocalWeek correctly when anchor is a Sunday', () => {
      // Dec 13, 2026 is Sunday -> Monday-first week starts on Dec 7, 2026
      const sunday = new Date(2026, 11, 13);
      expect(toLocalDateKey(startOfLocalWeek(sunday, 1))).toBe('2026-12-07');
      expect(toLocalDateKey(startOfLocalWeek(sunday, 0))).toBe('2026-12-13');
    });
  });

  describe('month grid calculations', () => {
    it('builds a 5-week month grid for December 2026 with leading and trailing days', () => {
      // Dec 1, 2026 is Tuesday -> Mon Nov 30 .. Sun Jan 3 (35 days)
      const anchor = new Date(2026, 11, 13);
      const range = buildCalendarRange(anchor, 'month', anchor, 1);

      expect(range.days.length).toBe(35);
      expect(range.days[0].dateKey).toBe('2026-11-30');
      expect(range.days[0].isCurrentMonth).toBeFalse();
      expect(range.days[1].dateKey).toBe('2026-12-01');
      expect(range.days[1].isCurrentMonth).toBeTrue();
      expect(range.days[31].dateKey).toBe('2026-12-31');
      expect(range.days[31].isCurrentMonth).toBeTrue();
      expect(range.days[34].dateKey).toBe('2027-01-03');
      expect(range.days[34].isCurrentMonth).toBeFalse();
      expect(range.days.filter((d) => d.isToday).map((d) => d.dateKey)).toEqual([
        '2026-12-13',
      ]);
      expect(formatCalendarPeriodLabel(range)).toBe('December 2026');
    });

    it('builds a 6-week month grid when a 31-day month starts on Saturday', () => {
      // Aug 1, 2026 is Saturday -> 5 leading days + 31 days = 36 -> 42 cells (6 weeks)
      const anchor = new Date(2026, 7, 15);
      const range = buildCalendarRange(anchor, 'month', anchor, 1);

      expect(range.days.length).toBe(42);
      expect(range.days[0].dateKey).toBe('2026-07-27');
      expect(range.days[5].dateKey).toBe('2026-08-01');
      expect(range.days[35].dateKey).toBe('2026-08-31');
      expect(range.days[41].dateKey).toBe('2026-09-06');
    });

    it('handles leap year February 2024 vs non-leap February 2026', () => {
      const leapFeb = buildCalendarRange(new Date(2024, 1, 10), 'month', new Date(2024, 1, 10), 1);
      const nonLeapFeb = buildCalendarRange(
        new Date(2026, 1, 10),
        'month',
        new Date(2026, 1, 10),
        1
      );

      expect(leapFeb.days.some((d) => d.dateKey === '2024-02-29' && d.isCurrentMonth)).toBeTrue();
      expect(nonLeapFeb.days.some((d) => d.dateKey === '2026-02-29')).toBeFalse();
      expect(nonLeapFeb.days.some((d) => d.dateKey === '2026-02-28' && d.isCurrentMonth)).toBeTrue();
    });
  });

  describe('week and month navigation', () => {
    it('steps forward and backward by 7 days in week mode', () => {
      const anchor = new Date(2026, 11, 13);
      expect(toLocalDateKey(shiftCalendarAnchor(anchor, 'week', 1))).toBe('2026-12-20');
      expect(toLocalDateKey(shiftCalendarAnchor(anchor, 'week', -1))).toBe('2026-12-06');
    });

    it('steps across months without overflowing shorter month lengths', () => {
      const jan31_2026 = new Date(2026, 0, 31);
      expect(toLocalDateKey(shiftCalendarAnchor(jan31_2026, 'month', 1))).toBe('2026-02-28');

      const jan31_2024 = new Date(2024, 0, 31);
      expect(toLocalDateKey(shiftCalendarAnchor(jan31_2024, 'month', 1))).toBe('2024-02-29');

      const dec2026 = new Date(2026, 11, 15);
      expect(toLocalDateKey(shiftCalendarAnchor(dec2026, 'month', 1))).toBe('2027-01-15');

      const jan2026 = new Date(2026, 0, 15);
      expect(toLocalDateKey(shiftCalendarAnchor(jan2026, 'month', -1))).toBe('2025-12-15');
    });

    it('checks whether dates fall inside a visible range', () => {
      const range = buildCalendarRange(new Date(2026, 11, 16), 'week', new Date(2026, 11, 16), 1);
      expect(isDateInCalendarRange(new Date(2026, 11, 14), range)).toBeTrue();
      expect(isDateInCalendarRange(new Date(2026, 11, 20), range)).toBeTrue();
      expect(isDateInCalendarRange(new Date(2026, 11, 13), range)).toBeFalse();
      expect(isDateInCalendarRange(new Date(2026, 11, 21), range)).toBeFalse();
    });
  });

  describe('timezone and deadline boundary calculations', () => {
    it('computes exact UTC boundaries for negative and positive local timezone offsets', () => {
      // UTC-05:00 (-300 min): local 2026-12-14 spans 2026-12-14T05:00:00.000Z .. 2026-12-15T04:59:59.999Z
      const nyBounds = computeUtcRangeForLocalDates(
        { year: 2026, month: 12, day: 14 },
        { year: 2026, month: 12, day: 14 },
        -300
      );
      expect(nyBounds.fromUtc).toBe('2026-12-14T05:00:00.000Z');
      expect(nyBounds.toUtc).toBe('2026-12-15T04:59:59.999Z');

      // UTC+09:00 (+540 min): local 2026-12-14 spans 2026-12-13T15:00:00.000Z .. 2026-12-14T14:59:59.999Z
      const tokyoBounds = computeUtcRangeForLocalDates(
        { year: 2026, month: 12, day: 14 },
        { year: 2026, month: 12, day: 14 },
        540
      );
      expect(tokyoBounds.fromUtc).toBe('2026-12-13T15:00:00.000Z');
      expect(tokyoBounds.toUtc).toBe('2026-12-14T14:59:59.999Z');

      // UTC+05:30 (+330 min): local 2026-12-14 spans 2026-12-13T18:30:00.000Z .. 2026-12-14T18:29:59.999Z
      const indiaBounds = computeUtcRangeForLocalDates(
        { year: 2026, month: 12, day: 14 },
        { year: 2026, month: 12, day: 14 },
        330
      );
      expect(indiaBounds.fromUtc).toBe('2026-12-13T18:30:00.000Z');
      expect(indiaBounds.toUtc).toBe('2026-12-14T18:29:59.999Z');
    });

    it('maps UTC deadlines across midnight boundaries to the correct local calendar date', () => {
      // 2026-12-15T02:30:00Z is Dec 14 21:30 in UTC-05:00, and Dec 15 11:30 in UTC+09:00
      expect(getTodoLocalDateKey('2026-12-15T02:30:00.000Z', -300)).toBe('2026-12-14');
      expect(getTodoLocalDateKey('2026-12-15T02:30:00.000Z', 0)).toBe('2026-12-15');
      expect(getTodoLocalDateKey('2026-12-15T02:30:00.000Z', 540)).toBe('2026-12-15');

      // 2026-12-15T20:00:00Z is Dec 15 15:00 in UTC-05:00, and Dec 16 05:00 in UTC+09:00
      expect(getTodoLocalDateKey('2026-12-15T20:00:00.000Z', -300)).toBe('2026-12-15');
      expect(getTodoLocalDateKey('2026-12-15T20:00:00.000Z', 540)).toBe('2026-12-16');

      // Exact millisecond boundary for UTC-05:00 between Dec 14 and Dec 15
      expect(getTodoLocalDateKey('2026-12-15T04:59:59.999Z', -300)).toBe('2026-12-14');
      expect(getTodoLocalDateKey('2026-12-15T05:00:00.000Z', -300)).toBe('2026-12-15');

      // Null and naive strings return null
      expect(getTodoLocalDateKey(null, -300)).toBeNull();
      expect(getTodoLocalDateKey('2026-12-15T05:00:00', -300)).toBeNull();
    });

    it('groups todos by local date, excludes todos without deadlines, and sorts chronologically', () => {
      const items: TodoItemDto[] = [
        makeTodo(1, 'Unscheduled task', null),
        makeTodo(2, 'Late evening UTC-5 (next UTC day)', '2026-12-15T03:00:00.000Z'),
        makeTodo(3, 'Morning UTC-5', '2026-12-14T14:00:00.000Z'),
        makeTodo(4, 'Next local day UTC-5', '2026-12-15T05:00:00.000Z'),
        makeTodo(5, 'Tie earlier ID', '2026-12-14T14:00:00.000Z'),
      ];

      const grouped = groupTodosByLocalDate(items, -300);

      expect(grouped.size).toBe(2);
      expect(grouped.get('2026-12-14')?.map((t) => t.id)).toEqual([3, 5, 2]);
      expect(grouped.get('2026-12-15')?.map((t) => t.id)).toEqual([4]);
    });

    it('builds default local deadline for selected date and round-trips to local date', () => {
      const selected = new Date(2026, 11, 18);
      const deadline = buildDefaultDeadlineForLocalDate(selected, 9, 30);

      expect(deadline.getFullYear()).toBe(2026);
      expect(deadline.getMonth()).toBe(11);
      expect(deadline.getDate()).toBe(18);
      expect(deadline.getHours()).toBe(9);
      expect(deadline.getMinutes()).toBe(30);
      expect(toLocalDateKey(new Date(deadline.toISOString()))).toBe('2026-12-18');
    });

    it('generates queryFromUtc and queryToUtc aligned with buildCalendarRange local start/end', () => {
      const range = buildCalendarRange(
        new Date(2026, 11, 16),
        'week',
        new Date(2026, 11, 16),
        1,
        -300
      );

      // Week is Mon Dec 14 .. Sun Dec 20 in UTC-05:00
      expect(range.queryFromUtc).toBe('2026-12-14T05:00:00.000Z');
      expect(range.queryToUtc).toBe('2026-12-21T04:59:59.999Z');
    });
  });
});
