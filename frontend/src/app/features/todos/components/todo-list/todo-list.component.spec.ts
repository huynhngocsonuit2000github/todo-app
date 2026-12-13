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
      },
      {
        id: 2,
        title: 'Completed past task',
        description: 'Already finished',
        isCompleted: true,
        createdAt: new Date(now - 4 * 86_400_000).toISOString(),
        deadline: pastIso,
      },
      {
        id: 3,
        title: 'Upcoming task',
        description: '',
        isCompleted: false,
        createdAt: new Date(now - 1 * 86_400_000).toISOString(),
        deadline: futureIso,
      },
    ];

    fixture.componentRef.setInput('items', items);
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    const rows = compiled.querySelectorAll('.todo-item');
    expect(rows.length).toBe(3);

    expect(rows[0].classList.contains('todo-item--overdue')).toBeTrue();
    expect(rows[0].querySelector('.status-badge--overdue')?.textContent?.trim()).toBe('Overdue');

    expect(rows[1].classList.contains('todo-item--completed')).toBeTrue();
    expect(rows[1].classList.contains('todo-item--overdue')).toBeFalse();
    expect(rows[1].querySelector('.status-badge--completed')?.textContent?.trim()).toBe('Completed');

    expect(rows[2].querySelector('.status-badge--upcoming')?.textContent?.trim()).toBe('Upcoming');
  });
});
