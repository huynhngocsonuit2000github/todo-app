import { ComponentFixture, TestBed } from '@angular/core/testing';
import { throwError } from 'rxjs';

import {
  TodoApiError,
  createValidationErrorResponse,
} from '../../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import {
  TODO_MOCK_CLOCK,
  TodoMockService,
} from '../../../../core/services/todo-mock.service';
import { WorkspaceStateService } from '../../../../core/services/workspace-state.service';
import { TodosShellComponent } from '../../../todos/pages/todos-shell/todos-shell.component';
import { CalendarShellComponent } from './calendar-shell.component';

describe('CalendarShellComponent', () => {
  // Sunday, December 13, 2026 at 12:00 local time
  const fixedNow = new Date(2026, 11, 13, 12, 0, 0, 0);
  let fixture: ComponentFixture<CalendarShellComponent>;
  let component: CalendarShellComponent;
  let host: HTMLElement;
  let mockService: TodoMockService;

  const localIso = (
    year: number,
    monthIndex: number,
    day: number,
    hour = 10,
    minute = 0
  ): string => new Date(year, monthIndex, day, hour, minute, 0, 0).toISOString();

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [CalendarShellComponent, TodosShellComponent],
      providers: [
        {
          provide: TODO_MOCK_CLOCK,
          useValue: () => new Date(fixedNow.getTime()),
        },
        {
          provide: TODO_API_SERVICE,
          useExisting: TodoMockService,
        },
      ],
    }).compileComponents();

    mockService = TestBed.inject(TodoMockService);
    mockService.seed([
      {
        id: 1,
        title: 'December deadline task',
        description: 'Review sprint milestones.',
        isCompleted: false,
        createdAt: localIso(2026, 11, 1, 9, 0),
        deadline: localIso(2026, 11, 16, 14, 30),
        priority: 'medium',
      },
      {
        id: 2,
        title: 'Task without deadline',
        description: 'Must be excluded from calendar.',
        isCompleted: false,
        createdAt: localIso(2026, 11, 2, 9, 0),
        deadline: null,
        priority: 'low',
      },
      {
        id: 3,
        title: 'Next month planning',
        description: 'January roadmap.',
        isCompleted: false,
        createdAt: localIso(2026, 11, 3, 9, 0),
        deadline: localIso(2027, 0, 12, 11, 0),
        priority: 'high',
      },
      {
        id: 4,
        title: 'Completed December task',
        description: 'Already finished.',
        isCompleted: true,
        createdAt: localIso(2026, 11, 4, 9, 0),
        deadline: localIso(2026, 11, 16, 9, 0),
        priority: 'medium',
      },
    ]);

    fixture = TestBed.createComponent(CalendarShellComponent);
    component = fixture.componentInstance;
    host = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  function setInput(selector: string, value: string): void {
    const el = host.querySelector(selector) as HTMLInputElement | HTMLTextAreaElement;
    el.value = value;
    el.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  function submitForm(): void {
    const submitBtn = host.querySelector(
      'app-todo-form button[type="submit"]'
    ) as HTMLButtonElement;
    submitBtn.click();
    fixture.detectChanges();
  }

  it('renders month view with scheduled todos and excludes todos without deadlines', () => {
    expect(host.querySelector('#calendar-heading')?.textContent?.trim()).toBe('Calendar');
    expect(host.querySelector('.period-title')?.textContent?.trim()).toBe('December 2026');

    const renderedTitles = Array.from(host.querySelectorAll('.entry-title')).map((el) =>
      el.textContent?.trim()
    );
    expect(renderedTitles).toContain('December deadline task');
    expect(renderedTitles).toContain('Completed December task');
    expect(renderedTitles).not.toContain('Task without deadline');
    expect(renderedTitles).not.toContain('Next month planning');

    const dec16Cell = host.querySelector('[data-date-key="2026-12-16"]') as HTMLElement;
    expect(dec16Cell.querySelectorAll('.calendar-entry').length).toBe(2);
  });

  it('navigates between months, switches to week view, navigates weeks, and returns to Today', () => {
    // Navigate to next month (January 2027)
    (host.querySelector('.nav-next-btn') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(host.querySelector('.period-title')?.textContent?.trim()).toBe('January 2027');
    const janTitles = Array.from(host.querySelectorAll('.entry-title')).map((el) =>
      el.textContent?.trim()
    );
    expect(janTitles).toContain('Next month planning');
    expect(janTitles).not.toContain('December deadline task');

    // Return to Today (Dec 13, 2026)
    (host.querySelector('.nav-today-btn') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(host.querySelector('.period-title')?.textContent?.trim()).toBe('December 2026');

    // Switch to Week view (week containing Sunday Dec 13 -> Mon Dec 7 – 13, 2026)
    (host.querySelector('.view-week-btn') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(host.querySelectorAll('.day-cell').length).toBe(7);
    expect(host.querySelector('.period-title')?.textContent?.trim()).toBe(
      'Dec 7 – 13, 2026'
    );

    // Next week (Mon Dec 14 – 20, 2026) displays Dec 16 tasks
    (host.querySelector('.nav-next-btn') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(host.querySelector('.period-title')?.textContent?.trim()).toBe(
      'Dec 14 – 20, 2026'
    );
    const weekTitles = Array.from(host.querySelectorAll('.entry-title')).map((el) =>
      el.textContent?.trim()
    );
    expect(weekTitles).toContain('December deadline task');
  });

  it('creates a todo from a selected calendar date and updates both calendar and Todos list', () => {
    const dec18AddBtn = host.querySelector(
      '[data-date-key="2026-12-18"] .day-add-btn'
    ) as HTMLButtonElement;
    dec18AddBtn.click();
    fixture.detectChanges();

    const deadlineInput = host.querySelector(
      'input[formControlName="deadline"]'
    ) as HTMLInputElement;
    expect(deadlineInput.value).toBe('2026-12-18T09:00');

    setInput('input[formControlName="title"]', 'Launch calendar workspace');
    setInput('textarea[formControlName="description"]', 'Verify UTC persistence.');
    submitForm();

    expect(host.querySelector('.status-banner')?.textContent?.trim()).toBe(
      'Created "Launch calendar workspace".'
    );

    const dec18Cell = host.querySelector('[data-date-key="2026-12-18"]') as HTMLElement;
    expect(dec18Cell.textContent).toContain('Launch calendar workspace');

    // Confirm the created todo is stored with canonical UTC ISO string and visible in TodosShellComponent
    const createdInStore = mockService
      .todos()
      .find((item) => item.title === 'Launch calendar workspace');
    expect(createdInStore).toBeDefined();
    expect(createdInStore?.deadline?.endsWith('Z')).toBeTrue();

    const todosFixture = TestBed.createComponent(TodosShellComponent);
    todosFixture.detectChanges();
    const listTitles = Array.from(
      (todosFixture.nativeElement as HTMLElement).querySelectorAll('.todo-title')
    ).map((el) => el.textContent?.trim());
    expect(listTitles).toContain('Launch calendar workspace');
  });

  it('views and edits a todo from a calendar entry, rescheduling it and syncing with the list', () => {
    const entryBtn = host.querySelector(
      '.calendar-entry[data-todo-id="1"]'
    ) as HTMLButtonElement;
    entryBtn.click();
    fixture.detectChanges();

    expect(host.querySelector('.detail-title')?.textContent?.trim()).toBe(
      'December deadline task'
    );
    expect(host.querySelector('.detail-description')?.textContent?.trim()).toBe(
      'Review sprint milestones.'
    );

    (host.querySelector('.edit-entry-btn') as HTMLButtonElement).click();
    fixture.detectChanges();

    setInput('input[formControlName="title"]', 'Rescheduled sprint review');
    setInput('input[formControlName="deadline"]', '2026-12-19T16:15');
    submitForm();

    expect(host.querySelector('.status-banner')?.textContent?.trim()).toBe(
      'Updated "Rescheduled sprint review".'
    );

    const dec16Cell = host.querySelector('[data-date-key="2026-12-16"]') as HTMLElement;
    const dec19Cell = host.querySelector('[data-date-key="2026-12-19"]') as HTMLElement;
    expect(dec16Cell.textContent).not.toContain('December deadline task');
    expect(dec19Cell.textContent).toContain('Rescheduled sprint review');

    const todosFixture = TestBed.createComponent(TodosShellComponent);
    todosFixture.detectChanges();
    const listTitles = Array.from(
      (todosFixture.nativeElement as HTMLElement).querySelectorAll('.todo-title')
    ).map((el) => el.textContent?.trim());
    expect(listTitles).toContain('Rescheduled sprint review');
  });

  it('removes a task from the calendar when its deadline is cleared during edit', () => {
    const entryBtn = host.querySelector(
      '.calendar-entry[data-todo-id="1"]'
    ) as HTMLButtonElement;
    entryBtn.click();
    fixture.detectChanges();

    (host.querySelector('.edit-entry-btn') as HTMLButtonElement).click();
    fixture.detectChanges();

    (host.querySelector('.clear-deadline-btn') as HTMLButtonElement).click();
    fixture.detectChanges();

    submitForm();

    expect(host.querySelector('.status-banner')?.textContent?.trim()).toContain(
      'Removed from calendar because its deadline was cleared.'
    );
    expect(host.querySelector('.calendar-entry[data-todo-id="1"]')).toBeNull();
  });

  it('filters calendar entries by completion status and toggles completion from detail panel', () => {
    const activeFilterBtn = host.querySelector(
      '[data-status-filter="active"]'
    ) as HTMLButtonElement;
    activeFilterBtn.click();
    fixture.detectChanges();

    expect(host.querySelector('.calendar-entry[data-todo-id="1"]')).not.toBeNull();
    expect(host.querySelector('.calendar-entry[data-todo-id="4"]')).toBeNull();

    const allFilterBtn = host.querySelector(
      '[data-status-filter="all"]'
    ) as HTMLButtonElement;
    allFilterBtn.click();
    fixture.detectChanges();

    (host.querySelector('.calendar-entry[data-todo-id="1"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    (host.querySelector('.toggle-completion-btn') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(host.querySelector('.status-banner')?.textContent?.trim()).toBe(
      'Marked "December deadline task" as completed.'
    );
    expect(mockService.todos().find((t) => t.id === 1)?.isCompleted).toBeTrue();
  });

  it('surfaces API validation errors when saving from the calendar editor', () => {
    const apiService = TestBed.inject(TODO_API_SERVICE);
    spyOn(apiService, 'createTodo').and.returnValue(
      throwError(
        () =>
          new TodoApiError(
            createValidationErrorResponse(
              { deadline: ['Invalid UTC deadline.'] },
              '/api/todos'
            )
          )
      )
    );

    component.startCreateForSelectedDate();
    fixture.detectChanges();

    setInput('input[formControlName="title"]', 'Task with server error');
    submitForm();

    expect(host.querySelector('.field-error')?.textContent?.trim()).toBe(
      'Invalid UTC deadline.'
    );
  });

  it('clears calendar entries on logout and loads only the new account items on switch', () => {
    const workspaceState = TestBed.inject(WorkspaceStateService);
    workspaceState.syncUser('user-a');
    fixture.detectChanges();

    expect(component.items().length).toBe(2);

    workspaceState.clearWorkspaceState();
    fixture.detectChanges();

    expect(component.items().length).toBe(0);
    expect(component.selectedTodo()).toBeNull();

    mockService.seed([
      {
        id: 50,
        title: 'User B calendar deadline',
        description: '',
        isCompleted: false,
        createdAt: localIso(2026, 11, 1, 9, 0),
        deadline: localIso(2026, 11, 18, 12, 0),
        priority: 'high',
      },
    ]);
    workspaceState.syncUser('user-b');
    fixture.detectChanges();

    expect(component.items().map((item) => item.title)).toEqual([
      'User B calendar deadline',
    ]);
  });
});
