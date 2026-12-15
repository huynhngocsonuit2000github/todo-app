import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';

import { TodoApiService, TodoItemDto } from '../../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import { WorkspaceStateService } from '../../../../core/services/workspace-state.service';
import { KanbanShellComponent } from './kanban-shell.component';

describe('KanbanShellComponent', () => {
  let fixture: ComponentFixture<KanbanShellComponent>;
  let component: KanbanShellComponent;
  let apiSpy: jasmine.SpyObj<TodoApiService>;

  const sampleTodos: TodoItemDto[] = [
    {
      id: 1,
      title: 'Plan sprint',
      description: '',
      isCompleted: false,
      status: 'todo',
      createdAt: '2026-12-13T08:00:00.000Z',
      deadline: '2026-12-20T12:00:00.000Z',
      priority: 'high',
      categoryId: 1,
      category: { id: 1, name: 'Work', color: '#3b82f6' },
      tags: [],
    },
    {
      id: 2,
      title: 'Build Kanban',
      description: '',
      isCompleted: false,
      status: 'inProgress',
      createdAt: '2026-12-13T09:00:00.000Z',
      deadline: null,
      priority: 'medium',
      categoryId: null,
      category: null,
      tags: [],
    },
    {
      id: 3,
      title: 'Ship release',
      description: '',
      isCompleted: true,
      status: 'done',
      createdAt: '2026-12-13T10:00:00.000Z',
      deadline: null,
      priority: 'low',
      categoryId: null,
      category: null,
      tags: [],
    },
  ];

  beforeEach(async () => {
    apiSpy = jasmine.createSpyObj<TodoApiService>('TodoApiService', [
      'listTodos',
      'updateTodoStatus',
    ]);
    apiSpy.listTodos.and.returnValue(
      of({ items: sampleTodos, totalCount: sampleTodos.length })
    );

    await TestBed.configureTestingModule({
      imports: [KanbanShellComponent],
      providers: [{ provide: TODO_API_SERVICE, useValue: apiSpy }],
    }).compileComponents();

    fixture = TestBed.createComponent(KanbanShellComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  });

  it('groups loaded todos into To Do, In Progress, and Done columns', () => {
    expect(component.todoItems().map((t) => t.id)).toEqual([1]);
    expect(component.inProgressItems().map((t) => t.id)).toEqual([2]);
    expect(component.doneItems().map((t) => t.id)).toEqual([3]);
  });

  it('renders priority, category, and deadline on cards', () => {
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('high');
    expect(el.textContent).toContain('Work');
    expect(el.textContent).toContain('No deadline');
  });

  it('moves a task between columns and updates state on success', async () => {
    const updatedDto: TodoItemDto = {
      ...sampleTodos[0],
      status: 'inProgress',
      isCompleted: false,
    };
    apiSpy.updateTodoStatus.and.returnValue(of(updatedDto));

    await component.moveTodoToStatus(1, 'inProgress');
    fixture.detectChanges();

    expect(apiSpy.updateTodoStatus).toHaveBeenCalledWith(1, { status: 'inProgress' });
    expect(component.todoItems().length).toBe(0);
    expect(component.inProgressItems().map((t) => t.id)).toEqual([1, 2]);
  });

  it('reverts optimistic update and shows error when updateTodoStatus fails', async () => {
    apiSpy.updateTodoStatus.and.returnValue(
      throwError(() => new Error('Network failure'))
    );

    await component.moveTodoToStatus(1, 'done');
    fixture.detectChanges();

    expect(component.todoItems().map((t) => t.id)).toEqual([1]);
    expect(component.doneItems().map((t) => t.id)).toEqual([3]);
    expect(component.errorMessage()).toBe('Network failure');
  });

  it('supports drag-and-drop transitions and backward moves from done', async () => {
    const updatedDto: TodoItemDto = {
      ...sampleTodos[2],
      status: 'inProgress',
      isCompleted: false,
    };
    apiSpy.updateTodoStatus.and.returnValue(of(updatedDto));

    const dragEvent = { preventDefault: jasmine.createSpy('preventDefault') } as unknown as DragEvent;
    component.onDragStart(dragEvent, 3);
    component.onDragOver(dragEvent, 'inProgress');
    await component.onDrop(dragEvent, 'inProgress');
    fixture.detectChanges();

    expect(apiSpy.updateTodoStatus).toHaveBeenCalledWith(3, { status: 'inProgress' });
    expect(component.doneItems().length).toBe(0);
    expect(component.inProgressItems().map((t) => t.id)).toEqual([2, 3]);
  });

  it('supports status changes via the column select control', async () => {
    const updatedDto: TodoItemDto = {
      ...sampleTodos[1],
      status: 'todo',
      isCompleted: false,
    };
    apiSpy.updateTodoStatus.and.returnValue(of(updatedDto));

    const selectEl = fixture.nativeElement.querySelector('select.status-select') as HTMLSelectElement;
    expect(selectEl).toBeTruthy();

    await component.onStatusSelectChange(2, {
      target: { value: 'todo' },
    } as unknown as Event);
    fixture.detectChanges();

    expect(apiSpy.updateTodoStatus).toHaveBeenCalledWith(2, { status: 'todo' });
    expect(component.todoItems().map((t) => t.id)).toEqual([1, 2]);
  });

  it('clears Kanban columns on logout and reloads when switching to a new user', async () => {
    const workspaceState = TestBed.inject(WorkspaceStateService);
    workspaceState.syncUser('user-a');
    fixture.detectChanges();
    await fixture.whenStable();

    workspaceState.clearWorkspaceState();
    fixture.detectChanges();
    expect(component.todos().length).toBe(0);

    const userBTodo: TodoItemDto = {
      id: 99,
      title: 'User B Kanban card',
      description: '',
      isCompleted: false,
      status: 'inProgress',
      createdAt: '2026-12-15T10:00:00.000Z',
      deadline: null,
      priority: 'medium',
      categoryId: null,
      category: null,
      tags: [],
    };
    apiSpy.listTodos.and.returnValue(of({ items: [userBTodo], totalCount: 1 }));

    workspaceState.syncUser('user-b');
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(component.todoItems().length).toBe(0);
    expect(component.inProgressItems().map((t) => t.id)).toEqual([99]);
  });
});
