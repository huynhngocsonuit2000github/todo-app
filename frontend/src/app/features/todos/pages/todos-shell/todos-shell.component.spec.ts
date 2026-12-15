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
import { TodosShellComponent } from './todos-shell.component';

describe('TodosShellComponent', () => {
  const fixedNow = new Date('2026-12-13T10:00:00.000Z');
  let fixture: ComponentFixture<TodosShellComponent>;
  let host: HTMLElement;
  let mockService: TodoMockService;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TodosShellComponent],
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
    fixture = TestBed.createComponent(TodosShellComponent);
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

  it('renders the Todos workspace heading, seeded mock records, and create form', () => {
    expect(host.querySelector('#todos-heading')?.textContent?.trim()).toBe('Todos');
    expect(host.querySelector('.panel-meta')?.textContent?.trim()).toBe('6 items');
    expect(host.querySelectorAll('.todo-item').length).toBe(6);
    expect(host.querySelector('app-todo-form .form-title')?.textContent?.trim()).toBe(
      'Create Todo'
    );
  });

  it('creates a new mock todo via the form and resets back to empty create state', () => {
    setInput('input[formControlName="title"]', '  Document form validation  ');
    setInput(
      'textarea[formControlName="description"]',
      'Add unit tests for create and edit flows.'
    );
    setInput('input[formControlName="deadline"]', '2026-12-22T14:00');

    submitForm();

    expect(mockService.todos().length).toBe(7);
    expect(host.querySelector('.panel-meta')?.textContent?.trim()).toBe('7 items');
    expect(host.querySelector('.status-banner')?.textContent?.trim()).toBe(
      'Created "Document form validation".'
    );

    const titles = Array.from(host.querySelectorAll('.todo-title')).map((el) =>
      el.textContent?.trim()
    );
    expect(titles).toContain('Document form validation');

    const titleInput = host.querySelector(
      'input[formControlName="title"]'
    ) as HTMLInputElement;
    expect(titleInput.value).toBe('');
  });

  it('prefills an existing mock todo in edit mode and persists updates', () => {
    const editButtons = Array.from(
      host.querySelectorAll('.edit-todo-btn')
    ) as HTMLButtonElement[];
    editButtons[0].click();
    fixture.detectChanges();

    expect(host.querySelector('app-todo-form .form-title')?.textContent?.trim()).toBe(
      'Edit Todo'
    );

    const titleInput = host.querySelector(
      'input[formControlName="title"]'
    ) as HTMLInputElement;
    const originalTitle = titleInput.value;
    expect(originalTitle.length).toBeGreaterThan(0);

    setInput('input[formControlName="title"]', 'Updated mock task title');
    setInput('textarea[formControlName="description"]', 'Updated description text');

    const completedCheckbox = host.querySelector(
      'input[formControlName="isCompleted"]'
    ) as HTMLInputElement;
    if (!completedCheckbox.checked) {
      completedCheckbox.click();
      fixture.detectChanges();
    }

    submitForm();

    expect(host.querySelector('.status-banner')?.textContent?.trim()).toBe(
      'Updated "Updated mock task title".'
    );
    expect(host.querySelector('app-todo-form .form-title')?.textContent?.trim()).toBe(
      'Create Todo'
    );

    const updatedTitles = Array.from(host.querySelectorAll('.todo-title')).map(
      (el) => el.textContent?.trim()
    );
    expect(updatedTitles).toContain('Updated mock task title');
    expect(updatedTitles).not.toContain(originalTitle);
  });

  it('exits edit mode without saving when Cancel is clicked', () => {
    const firstTitleBefore = host
      .querySelector('.todo-title')
      ?.textContent?.trim();
    const editBtn = host.querySelector('.edit-todo-btn') as HTMLButtonElement;
    editBtn.click();
    fixture.detectChanges();

    setInput('input[formControlName="title"]', 'Discarded edit');

    const cancelBtn = host.querySelector('.cancel-edit-btn') as HTMLButtonElement;
    cancelBtn.click();
    fixture.detectChanges();

    expect(host.querySelector('app-todo-form .form-title')?.textContent?.trim()).toBe(
      'Create Todo'
    );
    expect(host.querySelector('.todo-title')?.textContent?.trim()).toBe(
      firstTitleBefore
    );
  });

  it('displays server validation errors returned by TODO_API_SERVICE', () => {
    const apiService = TestBed.inject(TODO_API_SERVICE);
    spyOn(apiService, 'createTodo').and.returnValue(
      throwError(
        () =>
          new TodoApiError(
            createValidationErrorResponse(
              { title: ['Title failed server validation.'] },
              '/api/todos'
            )
          )
      )
    );

    setInput('input[formControlName="title"]', 'Client valid title');
    submitForm();

    expect(host.querySelector('.form-alert')?.textContent?.trim()).toContain(
      'See the errors property'
    );
    expect(host.querySelector('.field-error')?.textContent?.trim()).toBe(
      'Title failed server validation.'
    );
  });

  it('completes, reopens, cancels delete, and deletes todos with mock service', () => {
    const fixture = TestBed.createComponent(TodosShellComponent);
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;

    const initialCount = compiled.querySelectorAll('.todo-item').length;
    const activeRow = Array.from(compiled.querySelectorAll('.todo-item')).find(
      (row) => row.querySelector('.action-btn--toggle')?.textContent?.trim() === 'Complete'
    );
    expect(activeRow).toBeDefined();
    const title = activeRow?.querySelector('.todo-title')?.textContent;
    const todoToggle = () =>
      Array.from(compiled.querySelectorAll('.todo-item'))
        .find((row) => row.querySelector('.todo-title')?.textContent === title)
        ?.querySelector<HTMLButtonElement>('.action-btn--toggle');

    todoToggle()?.click();
    fixture.detectChanges();
    expect(todoToggle()?.textContent?.trim()).toBe('Reopen');

    todoToggle()?.click();
    fixture.detectChanges();
    expect(todoToggle()?.textContent?.trim()).toBe('Complete');

    compiled.querySelector<HTMLButtonElement>('.action-btn--delete')?.click();
    fixture.detectChanges();
    compiled.querySelector<HTMLButtonElement>('.action-btn--secondary')?.click();
    fixture.detectChanges();
    expect(compiled.querySelectorAll('.todo-item').length).toBe(initialCount);

    compiled.querySelector<HTMLButtonElement>('.action-btn--delete')?.click();
    fixture.detectChanges();
    compiled.querySelector<HTMLButtonElement>('.action-btn--danger')?.click();
    fixture.detectChanges();
    expect(compiled.querySelectorAll('.todo-item').length).toBe(initialCount - 1);
  });

  it('updates displayed todo items when filtering and resetting via the query bar', () => {
    const fixture = TestBed.createComponent(TodosShellComponent);
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;

    expect(compiled.querySelectorAll('.todo-item').length).toBe(6);

    const statusButtons = Array.from(
      compiled.querySelectorAll('.status-btn')
    ) as HTMLButtonElement[];
    const completedButton = statusButtons.find(
      (button) => button.textContent?.trim() === 'Completed'
    );
    expect(completedButton).toBeDefined();
    completedButton?.click();
    fixture.detectChanges();

    expect(compiled.querySelectorAll('.todo-item').length).toBe(2);

    const resetButton = compiled.querySelector('.reset-btn') as HTMLButtonElement | null;
    expect(resetButton).not.toBeNull();
    resetButton?.click();
    fixture.detectChanges();

    expect(compiled.querySelectorAll('.todo-item').length).toBe(6);
  });

  it('loads global statistics and refreshes them after mutations', () => {
    const totalStat = (): string | undefined =>
      host.querySelector('[data-stat-id="total"] .stat-value')?.textContent?.trim();
    const completedStat = (): string | undefined =>
      host.querySelector('[data-stat-id="completed"] .stat-value')?.textContent?.trim();

    expect(totalStat()).toBe('6');
    expect(completedStat()).toBe('2');

    setInput('input[formControlName="title"]', 'Statistics refresh check');
    submitForm();

    expect(totalStat()).toBe('7');

    const toggleButtons = Array.from(
      host.querySelectorAll('.action-btn--toggle')
    ) as HTMLButtonElement[];
    const completeBtn = toggleButtons.find((btn) => btn.textContent?.trim() === 'Complete');
    expect(completeBtn).toBeDefined();
    completeBtn?.click();
    fixture.detectChanges();

    expect(completedStat()).toBe('3');
  });

  it('creates todos with selected priority, filters by priority, and sorts by priority', () => {
    setInput('input[formControlName="title"]', 'Urgent security audit');
    const prioritySelect = host.querySelector(
      'select[formControlName="priority"]'
    ) as HTMLSelectElement;
    prioritySelect.value = 'high';
    prioritySelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    submitForm();

    const priorityFilter = host.querySelector('#todo-priority-filter') as HTMLSelectElement;
    priorityFilter.value = 'high';
    priorityFilter.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    const highBadges = Array.from(host.querySelectorAll('.priority-badge')).map((el) =>
      el.textContent?.trim()
    );
    expect(highBadges.length).toBe(3);
    expect(highBadges.every((label) => label === 'High')).toBeTrue();

    const resetBtn = host.querySelector('.reset-btn') as HTMLButtonElement;
    resetBtn.click();
    fixture.detectChanges();
    expect(host.querySelectorAll('.todo-item').length).toBe(7);

    const sortBySelect = host.querySelector('#todo-sort-by') as HTMLSelectElement;
    sortBySelect.value = 'priority';
    sortBySelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    const firstBadge = host.querySelector('.todo-item .priority-badge')?.textContent?.trim();
    expect(firstBadge).toBe('High');
  });

  it('clears cached todos, statistics, and editing state on logout and reloads on account switch', () => {
    const workspaceState = TestBed.inject(WorkspaceStateService);
    workspaceState.syncUser('user-a');
    fixture.detectChanges();

    const editButtons = Array.from(
      host.querySelectorAll('.edit-todo-btn')
    ) as HTMLButtonElement[];
    editButtons[0].click();
    fixture.detectChanges();
    expect(fixture.componentInstance.editingTodo()).not.toBeNull();

    // Logout clears state immediately
    workspaceState.clearWorkspaceState();
    fixture.detectChanges();

    expect(fixture.componentInstance.items().length).toBe(0);
    expect(fixture.componentInstance.statistics()).toBeNull();
    expect(fixture.componentInstance.editingTodo()).toBeNull();
    expect(host.querySelectorAll('.todo-item').length).toBe(0);

    // Switching to User B loads User B's workspace data
    mockService.clear();
    workspaceState.syncUser('user-b');
    fixture.detectChanges();

    expect(fixture.componentInstance.items().length).toBe(0);
    expect(fixture.componentInstance.statistics()?.totalCount).toBe(0);
  });
});
