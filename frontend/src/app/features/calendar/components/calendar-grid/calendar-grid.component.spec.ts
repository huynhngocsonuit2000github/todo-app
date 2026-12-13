import { ComponentFixture, TestBed } from '@angular/core/testing';

import type { TodoItemDto } from '../../../../core/models/todo.models';
import {
  buildCalendarRange,
  getWeekdayHeaders,
  groupTodosByLocalDate,
} from '../../utils/calendar-date.utils';
import { CalendarGridComponent } from './calendar-grid.component';

describe('CalendarGridComponent', () => {
  let fixture: ComponentFixture<CalendarGridComponent>;
  let component: CalendarGridComponent;
  let host: HTMLElement;

  const anchor = new Date(2026, 11, 16); // Wed Dec 16, 2026
  const localDeadline = (day: number, hour: number): string =>
    new Date(2026, 11, day, hour, 0, 0, 0).toISOString();

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [CalendarGridComponent],
    }).compileComponents();

    fixture = TestBed.createComponent(CalendarGridComponent);
    component = fixture.componentInstance;
    host = fixture.nativeElement as HTMLElement;
  });

  it('renders month view cells, caps visible entries at 3, and shows overflow count', () => {
    const range = buildCalendarRange(anchor, 'month', anchor, 1);
    const items: TodoItemDto[] = [1, 2, 3, 4].map((id) => ({
      id,
      title: `Task ${id}`,
      description: '',
      isCompleted: id === 4,
      createdAt: '2026-12-01T08:00:00.000Z',
      deadline: localDeadline(16, 8 + id),
      priority: 'medium',
    }));

    fixture.componentRef.setInput('viewMode', 'month');
    fixture.componentRef.setInput('days', range.days);
    fixture.componentRef.setInput('weekdayHeaders', getWeekdayHeaders(1));
    fixture.componentRef.setInput('todosByDate', groupTodosByLocalDate(items));
    fixture.componentRef.setInput('selectedDateKey', '2026-12-16');
    fixture.componentRef.setInput('referenceNow', new Date(2026, 11, 16, 8, 0, 0, 0));
    fixture.detectChanges();

    expect(host.querySelectorAll('.day-cell').length).toBe(35);
    const selectedCell = host.querySelector('[data-date-key="2026-12-16"]') as HTMLElement;
    expect(selectedCell.classList.contains('day-cell-selected')).toBeTrue();
    expect(selectedCell.querySelectorAll('.calendar-entry').length).toBe(3);
    expect(selectedCell.querySelector('.entry-overflow-btn')?.textContent?.trim()).toBe(
      '+1 more'
    );
  });

  it('renders all tasks in week view and emits selectDate, createForDate, and selectTodo events', () => {
    const range = buildCalendarRange(anchor, 'week', anchor, 1);
    const items: TodoItemDto[] = [1, 2, 3, 4].map((id) => ({
      id,
      title: `Week Task ${id}`,
      description: '',
      isCompleted: false,
      createdAt: '2026-12-01T08:00:00.000Z',
      deadline: localDeadline(16, 8 + id),
      priority: 'medium',
    }));

    fixture.componentRef.setInput('viewMode', 'week');
    fixture.componentRef.setInput('days', range.days);
    fixture.componentRef.setInput('weekdayHeaders', getWeekdayHeaders(1));
    fixture.componentRef.setInput('todosByDate', groupTodosByLocalDate(items));
    fixture.componentRef.setInput('selectedDateKey', '2026-12-16');
    fixture.detectChanges();

    expect(host.querySelectorAll('.day-cell').length).toBe(7);
    const dec16Cell = host.querySelector('[data-date-key="2026-12-16"]') as HTMLElement;
    expect(dec16Cell.querySelectorAll('.calendar-entry').length).toBe(4);
    expect(dec16Cell.querySelector('.entry-overflow-btn')).toBeNull();

    const selectedDates: Date[] = [];
    const createdDates: Date[] = [];
    const selectedTodos: TodoItemDto[] = [];

    component.selectDate.subscribe((d) => selectedDates.push(d));
    component.createForDate.subscribe((d) => createdDates.push(d));
    component.selectTodo.subscribe((t) => selectedTodos.push(t));

    const dec17Cell = host.querySelector('[data-date-key="2026-12-17"]') as HTMLElement;
    dec17Cell.click();
    expect(selectedDates.length).toBe(1);
    expect(selectedDates[0].getDate()).toBe(17);

    const addBtn = dec17Cell.querySelector('.day-add-btn') as HTMLButtonElement;
    addBtn.click();
    expect(createdDates.length).toBe(1);
    expect(createdDates[0].getDate()).toBe(17);
    expect(selectedDates.length).toBe(1); // stopPropagation prevented day click

    const firstEntry = dec16Cell.querySelector('.calendar-entry') as HTMLButtonElement;
    firstEntry.click();
    expect(selectedTodos.length).toBe(1);
    expect(selectedTodos[0].id).toBe(1);
  });
});
