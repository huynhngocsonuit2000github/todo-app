import { TestBed } from '@angular/core/testing';

import { TodosShellComponent } from './todos-shell.component';

describe('TodosShellComponent', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TodosShellComponent],
    }).compileComponents();
  });

  it('renders the Todos workspace heading, capability slots, and todo list items', () => {
    const fixture = TestBed.createComponent(TodosShellComponent);
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;

    expect(compiled.querySelector('#todos-heading')?.textContent?.trim()).toBe('Todos');
    expect(compiled.querySelectorAll('.slot-item').length).toBe(3);
    expect(compiled.querySelector('app-todo-query-bar')).toBeTruthy();
    expect(compiled.querySelector('app-todo-list')).toBeTruthy();
    expect(compiled.querySelectorAll('.todo-item').length).toBeGreaterThan(0);
  });

  it('completes, reopens, cancels delete, and deletes todos with mock service', () => {
    const fixture = TestBed.createComponent(TodosShellComponent);
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;

    const initialCount = compiled.querySelectorAll('.todo-item').length;
    const firstToggle = compiled.querySelector<HTMLButtonElement>('.action-btn--toggle');
    expect(firstToggle?.textContent?.trim()).toBe('Complete');

    firstToggle?.click();
    fixture.detectChanges();
    expect(compiled.querySelector<HTMLButtonElement>('.action-btn--toggle')?.textContent?.trim()).toBe('Reopen');

    compiled.querySelector<HTMLButtonElement>('.action-btn--toggle')?.click();
    fixture.detectChanges();
    expect(compiled.querySelector<HTMLButtonElement>('.action-btn--toggle')?.textContent?.trim()).toBe('Complete');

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
});
