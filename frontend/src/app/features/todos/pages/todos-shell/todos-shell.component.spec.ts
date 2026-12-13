import { ComponentFixture, TestBed } from '@angular/core/testing';
import { throwError } from 'rxjs';

import {
  TodoApiError,
  createValidationErrorResponse,
} from '../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../core/services/todo-api.token';
import {
  TODO_MOCK_CLOCK,
  TodoMockService,
} from '../../../core/services/todo-mock.service';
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

    const titles = Array.from(host.querySelectorAll('.todo-item-title')).map((el) =>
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

    const updatedTitles = Array.from(host.querySelectorAll('.todo-item-title')).map(
      (el) => el.textContent?.trim()
    );
    expect(updatedTitles).toContain('Updated mock task title');
    expect(updatedTitles).not.toContain(originalTitle);
  });

  it('exits edit mode without saving when Cancel is clicked', () => {
    const firstTitleBefore = host
      .querySelector('.todo-item-title')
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
    expect(host.querySelector('.todo-item-title')?.textContent?.trim()).toBe(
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
});
