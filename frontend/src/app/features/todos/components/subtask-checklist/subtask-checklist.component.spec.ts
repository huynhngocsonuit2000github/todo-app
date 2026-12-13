import { TestBed } from '@angular/core/testing';

import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import { TodoMockService } from '../../../../core/services/todo-mock.service';
import { SubtaskChecklistComponent } from './subtask-checklist.component';

describe('SubtaskChecklistComponent', () => {
  let mockService: TodoMockService;
  let todoId: number;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [SubtaskChecklistComponent],
      providers: [
        TodoMockService,
        { provide: TODO_API_SERVICE, useExisting: TodoMockService },
      ],
    }).compileComponents();

    mockService = TestBed.inject(TodoMockService);
    mockService.createTodo({ title: 'Parent Todo' }).subscribe((todo) => {
      todoId = todo.id;
    });
  });

  it('creates, toggles, and deletes subtasks with progress updates', () => {
    const fixture = TestBed.createComponent(SubtaskChecklistComponent);
    fixture.componentRef.setInput('todoId', todoId);
    fixture.detectChanges();

    const component = fixture.componentInstance;
    expect(component.totalCount()).toBe(0);
    expect(component.completionPercentage()).toBe(0);

    component.newTitle.set('Subtask 1');
    component.addSubtask();
    component.newTitle.set('Subtask 2');
    component.addSubtask();

    expect(component.totalCount()).toBe(2);
    expect(component.completedCount()).toBe(0);

    const first = component.subtasks()[0];
    component.toggleSubtask(first);

    expect(component.completedCount()).toBe(1);
    expect(component.completionPercentage()).toBe(50);

    component.deleteSubtask(first);
    expect(component.totalCount()).toBe(1);
    expect(component.completedCount()).toBe(0);
    expect(component.completionPercentage()).toBe(0);
  });

  it('edits and cancels subtask title changes', () => {
    const fixture = TestBed.createComponent(SubtaskChecklistComponent);
    fixture.componentRef.setInput('todoId', todoId);
    fixture.detectChanges();

    const component = fixture.componentInstance;
    component.newTitle.set('Editable subtask');
    component.addSubtask();
    fixture.detectChanges();

    const subtask = component.subtasks()[0];
    component.startEdit(subtask);
    expect(component.editingSubtaskId()).toBe(subtask.id);

    component.editingTitle.set('Changed');
    component.cancelEdit();
    expect(component.editingSubtaskId()).toBeNull();
    expect(component.subtasks()[0].title).toBe('Editable subtask');

    component.startEdit(subtask);
    component.editingTitle.set('Updated subtask');
    component.saveEdit(subtask);
    fixture.detectChanges();

    expect(component.editingSubtaskId()).toBeNull();
    expect(component.subtasks()[0].title).toBe('Updated subtask');
  });

  it('renders an error alert when loading subtasks fails', () => {
    const fixture = TestBed.createComponent(SubtaskChecklistComponent);
    fixture.componentRef.setInput('todoId', 99999);
    fixture.detectChanges();

    const alert = fixture.nativeElement.querySelector('[role="alert"]');
    expect(alert?.textContent).toContain('Unable to load subtasks.');
  });
});
