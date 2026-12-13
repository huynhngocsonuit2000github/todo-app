import { TestBed } from '@angular/core/testing';

import { DEFAULT_TODO_QUERY } from '../../../../core/models/todo.models';
import type { TodoQueryParameters } from '../../../../core/models/todo.models';
import { TodoQueryBarComponent } from './todo-query-bar.component';

describe('TodoQueryBarComponent', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TodoQueryBarComponent],
    }).compileComponents();
  });

  it('emits updated search parameter when typing in the search input', () => {
    const fixture = TestBed.createComponent(TodoQueryBarComponent);
    fixture.detectChanges();

    const emitted: TodoQueryParameters[] = [];
    fixture.componentInstance.queryChange.subscribe((value) => emitted.push(value));

    const input = fixture.nativeElement.querySelector('#todo-search-input') as HTMLInputElement;
    input.value = 'groceries';
    input.dispatchEvent(new Event('input'));

    expect(emitted.length).toBe(1);
    expect(emitted[0]).toEqual({
      search: 'groceries',
      status: DEFAULT_TODO_QUERY.status,
      deadline: DEFAULT_TODO_QUERY.deadline,
      sortBy: DEFAULT_TODO_QUERY.sortBy,
      sortDirection: DEFAULT_TODO_QUERY.sortDirection,
    });
  });

  it('emits updated status parameter when selecting a status filter button', () => {
    const fixture = TestBed.createComponent(TodoQueryBarComponent);
    fixture.detectChanges();

    const emitted: TodoQueryParameters[] = [];
    fixture.componentInstance.queryChange.subscribe((value) => emitted.push(value));

    const buttons = fixture.nativeElement.querySelectorAll('.status-btn') as NodeListOf<HTMLButtonElement>;
    const completedButton = Array.from(buttons).find(
      (btn) => btn.textContent?.trim() === 'Completed'
    );
    expect(completedButton).toBeDefined();
    completedButton?.click();

    expect(emitted.length).toBe(1);
    expect(emitted[0].status).toBe('completed');
  });

  it('emits updated deadline, sortBy, and sortDirection parameters', () => {
    const fixture = TestBed.createComponent(TodoQueryBarComponent);
    fixture.detectChanges();

    const emitted: TodoQueryParameters[] = [];
    fixture.componentInstance.queryChange.subscribe((value) => emitted.push(value));

    const deadlineSelect = fixture.nativeElement.querySelector(
      '#todo-deadline-filter'
    ) as HTMLSelectElement;
    deadlineSelect.value = 'overdue';
    deadlineSelect.dispatchEvent(new Event('change'));

    const sortBySelect = fixture.nativeElement.querySelector('#todo-sort-by') as HTMLSelectElement;
    sortBySelect.value = 'deadline';
    sortBySelect.dispatchEvent(new Event('change'));

    const sortDirSelect = fixture.nativeElement.querySelector(
      '#todo-sort-direction'
    ) as HTMLSelectElement;
    sortDirSelect.value = 'asc';
    sortDirSelect.dispatchEvent(new Event('change'));

    expect(emitted.length).toBe(3);
    expect(emitted[0].deadline).toBe('overdue');
    expect(emitted[1].sortBy).toBe('deadline');
    expect(emitted[2].sortDirection).toBe('asc');
  });

  it('emits resetQuery when reset button is clicked', () => {
    const fixture = TestBed.createComponent(TodoQueryBarComponent);
    fixture.componentRef.setInput('query', {
      ...DEFAULT_TODO_QUERY,
      search: 'urgent',
      status: 'active',
    });
    fixture.detectChanges();

    let resetCount = 0;
    fixture.componentInstance.resetQuery.subscribe(() => {
      resetCount += 1;
    });

    const resetBtn = fixture.nativeElement.querySelector('.reset-btn') as HTMLButtonElement | null;
    expect(resetBtn).not.toBeNull();
    resetBtn?.click();

    expect(resetCount).toBe(1);
  });
});
