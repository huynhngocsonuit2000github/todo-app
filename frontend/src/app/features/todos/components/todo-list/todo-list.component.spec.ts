import { ComponentFixture, TestBed } from '@angular/core/testing';

import { TodoItemDto } from '../../../../core/models/todo.models';
import { TodoListComponent } from './todo-list.component';

describe('TodoListComponent', () => {
  let fixture: ComponentFixture<TodoListComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TodoListComponent],
    }).compileComponents();

    fixture = TestBed.createComponent(TodoListComponent);
  });

  it('renders empty state when there are no items', () => {
    fixture.componentRef.setInput('items', []);
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('.empty-state')).toBeTruthy();
    expect(compiled.querySelector('.empty-title')?.textContent?.trim()).toBe('No todos yet');
    expect(compiled.querySelectorAll('.todo-item').length).toBe(0);
  });

  it('renders loading state when loading is true', () => {
    fixture.componentRef.setInput('loading', true);
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('.list-state')).toBeTruthy();
    expect(compiled.querySelector('.empty-state')).toBeNull();
  });

  it('renders todo items and highlights overdue incomplete items', () => {
    const now = Date.now();
    const pastIso = new Date(now - 2 * 86_400_000).toISOString();
    const futureIso = new Date(now + 3 * 86_400_000).toISOString();

    const items: TodoItemDto[] = [
      {
        id: 1,
        title: 'Overdue task',
        description: 'Needs immediate attention',
        isCompleted: false,
        createdAt: new Date(now - 5 * 86_400_000).toISOString(),
        deadline: pastIso,
        priority: 'high',
      },
      {
        id: 2,
        title: 'Completed past task',
        description: 'Already finished',
        isCompleted: true,
        createdAt: new Date(now - 4 * 86_400_000).toISOString(),
        deadline: pastIso,
        priority: 'medium',
      },
      {
        id: 3,
        title: 'Upcoming task',
        description: '',
        isCompleted: false,
        createdAt: new Date(now - 1 * 86_400_000).toISOString(),
        deadline: futureIso,
        priority: 'low',
      },
    ];

    fixture.componentRef.setInput('items', items);
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    const rows = compiled.querySelectorAll('.todo-item');
    expect(rows.length).toBe(3);

    expect(rows[0].classList.contains('todo-item--overdue')).toBeTrue();
    expect(rows[0].querySelector('.status-badge--overdue')?.textContent?.trim()).toBe('Overdue');
    expect(rows[0].querySelector('.priority-badge--high')?.textContent?.trim()).toBe('High');

    expect(rows[1].classList.contains('todo-item--completed')).toBeTrue();
    expect(rows[1].classList.contains('todo-item--overdue')).toBeFalse();
    expect(rows[1].querySelector('.status-badge--completed')?.textContent?.trim()).toBe('Completed');
    expect(rows[1].querySelector('.priority-badge--medium')?.textContent?.trim()).toBe('Medium');

    expect(rows[2].querySelector('.status-badge--upcoming')?.textContent?.trim()).toBe('Upcoming');
    expect(rows[2].querySelector('.priority-badge--low')?.textContent?.trim()).toBe('Low');
  });

  it('displays persisted workflow status labels including In Progress', () => {
    const items: TodoItemDto[] = [
      {
        id: 20,
        title: 'Todo item',
        description: '',
        isCompleted: false,
        status: 'todo',
        createdAt: '2026-12-01T00:00:00.000Z',
        deadline: null,
        priority: 'medium',
      },
      {
        id: 21,
        title: 'In progress item',
        description: '',
        isCompleted: false,
        status: 'inProgress',
        createdAt: '2026-12-01T00:00:00.000Z',
        deadline: null,
        priority: 'high',
      },
      {
        id: 22,
        title: 'Done item',
        description: '',
        isCompleted: true,
        status: 'done',
        createdAt: '2026-12-01T00:00:00.000Z',
        deadline: null,
        priority: 'low',
      },
    ];

    fixture.componentRef.setInput('items', items);
    fixture.detectChanges();

    const indicators = Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll('.completion-indicator')
    ).map((el) => el.textContent?.trim());

    expect(indicators).toEqual(['To Do', 'In Progress', 'Done']);
  });

  it('emits toggleCompletion when Complete or Reopen is clicked', () => {
    const items: TodoItemDto[] = [
      {
        id: 10,
        title: 'Active task',
        description: '',
        isCompleted: false,
        createdAt: '2026-12-01T00:00:00.000Z',
        deadline: null,
        priority: 'medium',
      },
      {
        id: 11,
        title: 'Done task',
        description: '',
        isCompleted: true,
        createdAt: '2026-12-01T00:00:00.000Z',
        deadline: null,
        priority: 'low',
      },
    ];

    const emitted: TodoItemDto[] = [];
    fixture.componentInstance.toggleCompletion.subscribe((item) => emitted.push(item));
    fixture.componentRef.setInput('items', items);
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    const toggleButtons = compiled.querySelectorAll<HTMLButtonElement>('.action-btn--toggle');
    expect(toggleButtons[0].textContent?.trim()).toBe('Complete');
    expect(toggleButtons[1].textContent?.trim()).toBe('Reopen');

    toggleButtons[0].click();
    toggleButtons[1].click();

    expect(emitted.map((i) => i.id)).toEqual([10, 11]);
  });

  it('requires confirmation before emitting deleteTodo and supports cancel', () => {
    const items: TodoItemDto[] = [
      {
        id: 20,
        title: 'Task to delete',
        description: '',
        isCompleted: false,
        createdAt: '2026-12-01T00:00:00.000Z',
        deadline: null,
        priority: 'medium',
      },
    ];

    const deleted: TodoItemDto[] = [];
    fixture.componentInstance.deleteTodo.subscribe((item) => deleted.push(item));
    fixture.componentRef.setInput('items', items);
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    const deleteBtn = compiled.querySelector<HTMLButtonElement>('.action-btn--delete');
    expect(deleteBtn).toBeTruthy();
    deleteBtn?.click();
    fixture.detectChanges();

    expect(compiled.querySelector('.delete-confirm')).toBeTruthy();
    const cancelBtn = compiled.querySelector<HTMLButtonElement>('.action-btn--secondary');
    cancelBtn?.click();
    fixture.detectChanges();

    expect(compiled.querySelector('.delete-confirm')).toBeNull();
    expect(deleted.length).toBe(0);

    compiled.querySelector<HTMLButtonElement>('.action-btn--delete')?.click();
    fixture.detectChanges();
    compiled.querySelector<HTMLButtonElement>('.action-btn--danger')?.click();
    fixture.detectChanges();

    expect(deleted.map((i) => i.id)).toEqual([20]);
    expect(compiled.querySelector('.delete-confirm')).toBeNull();
  });

  it('disables action buttons for pending item IDs', () => {
    const items: TodoItemDto[] = [
      {
        id: 30,
        title: 'Pending task',
        description: '',
        isCompleted: false,
        createdAt: '2026-12-01T00:00:00.000Z',
        deadline: null,
        priority: 'high',
      },
    ];

    fixture.componentRef.setInput('items', items);
    fixture.componentRef.setInput('pendingIds', [30]);
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector<HTMLButtonElement>('.action-btn--toggle')?.disabled).toBeTrue();
    expect(compiled.querySelector<HTMLButtonElement>('.action-btn--delete')?.disabled).toBeTrue();
  });
});
