import { ComponentFixture, TestBed } from '@angular/core/testing';

import {
  TODO_VALIDATION_LIMITS,
  TodoItem,
} from '../../../../core/models/todo.models';
import {
  TodoFormComponent,
  TodoFormSubmitEvent,
  formatDateTimeLocalValue,
  parseDeadlineInput,
} from './todo-form.component';

describe('TodoFormComponent', () => {
  let fixture: ComponentFixture<TodoFormComponent>;
  let component: TodoFormComponent;
  let host: HTMLElement;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TodoFormComponent],
    }).compileComponents();

    fixture = TestBed.createComponent(TodoFormComponent);
    component = fixture.componentInstance;
    host = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  function setInputValue(selector: string, value: string): void {
    const el = host.querySelector(selector) as HTMLInputElement | HTMLTextAreaElement;
    el.value = value;
    el.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  function submitForm(): void {
    const submitButton = host.querySelector('button[type="submit"]') as HTMLButtonElement;
    submitButton.click();
    fixture.detectChanges();
  }

  describe('deadline date formatting and parsing helpers', () => {
    it('formats Date and UTC ISO values to local datetime-local strings', () => {
      const target = new Date(2026, 11, 20, 14, 5, 0, 0);
      expect(formatDateTimeLocalValue(target)).toBe('2026-12-20T14:05');
      expect(formatDateTimeLocalValue(target.toISOString())).toBe('2026-12-20T14:05');
      expect(formatDateTimeLocalValue(null)).toBe('');
      expect(formatDateTimeLocalValue('')).toBe('');
    });

    it('parses local datetime-local strings, ISO UTC strings, and rejects invalid dates', () => {
      const parsedLocal = parseDeadlineInput('2026-12-20T18:30');
      expect(parsedLocal).toBeInstanceOf(Date);
      expect(parsedLocal?.getFullYear()).toBe(2026);
      expect(parsedLocal?.getMonth()).toBe(11);
      expect(parsedLocal?.getDate()).toBe(20);
      expect(parsedLocal?.getHours()).toBe(18);
      expect(parsedLocal?.getMinutes()).toBe(30);

      expect(parseDeadlineInput('2026-12-20T18:30:00Z')?.toISOString()).toBe(
        '2026-12-20T18:30:00.000Z'
      );
      expect(parseDeadlineInput('')).toBeNull();
      expect(parseDeadlineInput(null)).toBeNull();
      expect(parseDeadlineInput('2026-02-30T12:00')).toBeNull();
      expect(parseDeadlineInput('not-a-date')).toBeNull();
    });
  });

  describe('create mode and validation', () => {
    it('renders create mode defaults without completion checkbox', () => {
      expect(host.querySelector('.form-title')?.textContent?.trim()).toBe('Create Todo');
      expect(host.querySelector('button[type="submit"]')?.textContent?.trim()).toBe(
        'Create Todo'
      );
      expect(host.querySelector('input[type="checkbox"]')).toBeNull();
    });

    it('blocks submission and shows validation error when title is blank or whitespace-only', () => {
      const emitted: TodoFormSubmitEvent[] = [];
      component.save.subscribe((event) => emitted.push(event));

      setInputValue('input[formControlName="title"]', '   ');
      submitForm();

      expect(emitted.length).toBe(0);
      expect(host.querySelector('.field-error')?.textContent?.trim()).toBe(
        'Title is required.'
      );
    });

    it('validates title and description maximum lengths after trimming', () => {
      const emitted: TodoFormSubmitEvent[] = [];
      component.save.subscribe((event) => emitted.push(event));

      setInputValue(
        'input[formControlName="title"]',
        't'.repeat(TODO_VALIDATION_LIMITS.titleMaxLength + 1)
      );
      setInputValue(
        'textarea[formControlName="description"]',
        'd'.repeat(TODO_VALIDATION_LIMITS.descriptionMaxLength + 1)
      );
      submitForm();

      expect(emitted.length).toBe(0);
      const errors = Array.from(host.querySelectorAll('.field-error')).map((el) =>
        el.textContent?.trim()
      );
      expect(errors).toContain(
        `Title must be between ${TODO_VALIDATION_LIMITS.titleMinLength} and ${TODO_VALIDATION_LIMITS.titleMaxLength} characters.`
      );
      expect(errors).toContain(
        `Description must not exceed ${TODO_VALIDATION_LIMITS.descriptionMaxLength} characters.`
      );
    });

    it('rejects malformed deadline strings and blocks submission', () => {
      const emitted: TodoFormSubmitEvent[] = [];
      component.save.subscribe((event) => emitted.push(event));

      setInputValue('input[formControlName="title"]', 'Valid task');
      component.form.controls.deadline.setValue('2026-02-30T10:00');
      component.form.controls.deadline.markAsDirty();
      fixture.detectChanges();
      submitForm();

      expect(emitted.length).toBe(0);
      expect(host.querySelector('.field-error')?.textContent?.trim()).toBe(
        'Deadline must be a valid date and time.'
      );
    });

    it('emits normalized CreateTodoRequest with optional description and deadline', () => {
      const emitted: TodoFormSubmitEvent[] = [];
      component.save.subscribe((event) => emitted.push(event));

      const localDeadline = '2026-12-25T16:45';
      const expectedDeadlineIso = parseDeadlineInput(localDeadline)!.toISOString();

      setInputValue('input[formControlName="title"]', '  Draft release notes  ');
      setInputValue(
        'textarea[formControlName="description"]',
        '  Include migration summary  '
      );
      setInputValue('input[formControlName="deadline"]', localDeadline);
      submitForm();

      expect(emitted.length).toBe(1);
      expect(emitted[0]).toEqual({
        mode: 'create',
        todoId: null,
        createRequest: {
          title: 'Draft release notes',
          description: 'Include migration summary',
          deadline: expectedDeadlineIso,
          priority: 'medium',
          categoryId: null,
          tagIds: [],
        },
        formValue: {
          title: '  Draft release notes  ',
          description: '  Include migration summary  ',
          deadline: parseDeadlineInput(localDeadline),
          priority: 'medium',
          isCompleted: false,
          categoryId: null,
          tagIds: [],
        },
      });
    });

    it('emits null deadline and selected priority when priority is changed', () => {
      const emitted: TodoFormSubmitEvent[] = [];
      component.save.subscribe((event) => emitted.push(event));

      setInputValue('input[formControlName="title"]', 'Quick task');
      const prioritySelect = host.querySelector(
        'select[formControlName="priority"]'
      ) as HTMLSelectElement;
      prioritySelect.value = 'high';
      prioritySelect.dispatchEvent(new Event('change'));
      fixture.detectChanges();

      submitForm();

      expect(emitted.length).toBe(1);
      if (emitted[0].mode === 'create') {
        expect(emitted[0].createRequest).toEqual({
          title: 'Quick task',
          description: '',
          deadline: null,
          priority: 'high',
          categoryId: null,
          tagIds: [],
        });
      }
    });

    it('prefills deadline from defaultDeadline input in create mode and converts to UTC on submit', () => {
      const emitted: TodoFormSubmitEvent[] = [];
      component.save.subscribe((event) => emitted.push(event));

      const selectedDate = new Date(2026, 11, 18, 9, 0, 0, 0);
      fixture.componentRef.setInput('defaultDeadline', selectedDate);
      fixture.detectChanges();

      const deadlineEl = host.querySelector(
        'input[formControlName="deadline"]'
      ) as HTMLInputElement;
      expect(deadlineEl.value).toBe('2026-12-18T09:00');

      setInputValue('input[formControlName="title"]', 'Calendar scheduled task');
      submitForm();

      expect(emitted.length).toBe(1);
      if (emitted[0].mode === 'create') {
        expect(emitted[0].createRequest).toEqual({
          title: 'Calendar scheduled task',
          description: '',
          deadline: selectedDate.toISOString(),
          priority: 'medium',
          categoryId: null,
          tagIds: [],
        });
      }
    });
  });

  describe('edit mode prefill, clear, cancel, and submission', () => {
    const existingTodo: TodoItem = {
      id: 42,
      title: 'Review pull request',
      description: 'Verify contract tests and UI layout.',
      isCompleted: false,
      createdAt: new Date('2026-12-10T08:00:00.000Z'),
      deadline: new Date(2026, 11, 20, 15, 30, 0, 0),
      deadlineStatus: 'upcoming',
      priority: 'high',
      status: 'todo',
    };

    beforeEach(() => {
      fixture.componentRef.setInput('todo', existingTodo);
      fixture.detectChanges();
    });

    it('prefills form controls from the provided todo item', () => {
      expect(host.querySelector('.form-title')?.textContent?.trim()).toBe('Edit Todo');
      expect(host.querySelector('.form-mode-badge')?.textContent?.trim()).toBe(
        'Editing #42'
      );

      const titleEl = host.querySelector(
        'input[formControlName="title"]'
      ) as HTMLInputElement;
      const descEl = host.querySelector(
        'textarea[formControlName="description"]'
      ) as HTMLTextAreaElement;
      const priorityEl = host.querySelector(
        'select[formControlName="priority"]'
      ) as HTMLSelectElement;
      const deadlineEl = host.querySelector(
        'input[formControlName="deadline"]'
      ) as HTMLInputElement;
      const completedEl = host.querySelector(
        'input[formControlName="isCompleted"]'
      ) as HTMLInputElement;

      expect(titleEl.value).toBe('Review pull request');
      expect(descEl.value).toBe('Verify contract tests and UI layout.');
      expect(priorityEl.value).toBe('high');
      expect(deadlineEl.value).toBe('2026-12-20T15:30');
      expect(completedEl.checked).toBeFalse();
    });

    it('allows clearing optional deadline, updating priority, and toggling completion on update', () => {
      const emitted: TodoFormSubmitEvent[] = [];
      component.save.subscribe((event) => emitted.push(event));

      setInputValue('input[formControlName="title"]', '  Review pull request (final)  ');
      setInputValue('textarea[formControlName="description"]', '  Approved  ');

      const priorityEl = host.querySelector(
        'select[formControlName="priority"]'
      ) as HTMLSelectElement;
      priorityEl.value = 'low';
      priorityEl.dispatchEvent(new Event('change'));
      fixture.detectChanges();

      const clearDeadlineBtn = host.querySelector(
        '.clear-deadline-btn'
      ) as HTMLButtonElement;
      clearDeadlineBtn.click();
      fixture.detectChanges();

      const completedEl = host.querySelector(
        'input[formControlName="isCompleted"]'
      ) as HTMLInputElement;
      completedEl.click();
      fixture.detectChanges();

      submitForm();

      expect(emitted.length).toBe(1);
      expect(emitted[0].mode).toBe('edit');
      if (emitted[0].mode === 'edit') {
        expect(emitted[0].todoId).toBe(42);
        expect(emitted[0].updateRequest).toEqual({
          title: 'Review pull request (final)',
          description: 'Approved',
          isCompleted: true,
          deadline: null,
          priority: 'low',
          categoryId: null,
          tagIds: [],
        });
      }
    });

    it('resets edits and emits cancelled when Cancel is clicked', () => {
      let cancelCount = 0;
      component.cancelled.subscribe(() => {
        cancelCount++;
      });

      setInputValue('input[formControlName="title"]', 'Unsaved change');

      const cancelBtn = host.querySelector('.cancel-edit-btn') as HTMLButtonElement;
      cancelBtn.click();
      fixture.detectChanges();

      expect(cancelCount).toBe(1);
      expect(component.form.controls.title.value).toBe('Review pull request');
    });

    it('renders server-level and field-level errors passed via inputs', () => {
      fixture.componentRef.setInput('serverError', 'One or more validation errors occurred.');
      fixture.componentRef.setInput('fieldErrors', {
        title: ['Server rejected title.'],
      });
      fixture.detectChanges();

      expect(host.querySelector('.form-alert')?.textContent?.trim()).toBe(
        'One or more validation errors occurred.'
      );
      expect(host.querySelector('.field-error')?.textContent?.trim()).toBe(
        'Server rejected title.'
      );
    });
  });
});
