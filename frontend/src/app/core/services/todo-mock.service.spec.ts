import { Component, OnInit, inject, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Observable } from 'rxjs';

import {
  API_ERROR_CODES,
  TodoApiError,
  TodoItemDto,
  TodoListResponse,
  TodoStatisticsDto,
} from '../models/todo.models';
import { TODO_API_SERVICE } from './todo-api.token';
import { TODO_MOCK_CLOCK, TodoMockService } from './todo-mock.service';

function subscribeSync<T>(observable: Observable<T>): T {
  let value!: T;
  let hasValue = false;
  let caughtError: unknown;

  observable.subscribe({
    next: (result) => {
      value = result;
      hasValue = true;
    },
    error: (err) => {
      caughtError = err;
    },
  });

  if (caughtError !== undefined) {
    throw caughtError;
  }

  if (!hasValue) {
    throw new Error('Observable completed without emitting a value.');
  }

  return value;
}

function captureErrorSync<T>(observable: Observable<T>): TodoApiError {
  let captured: unknown;

  observable.subscribe({
    next: () => {
      throw new Error('Expected observable to error, but it emitted a value.');
    },
    error: (err) => {
      captured = err;
    },
  });

  expect(captured).toBeInstanceOf(TodoApiError);
  return captured as TodoApiError;
}

@Component({
  selector: 'app-test-todo-consumer',
  standalone: true,
  template: `
    <span class="todo-count">{{ list()?.totalCount ?? 0 }}</span>
    <span class="active-count">{{ stats()?.activeCount ?? 0 }}</span>
  `,
})
class TestTodoConsumerComponent implements OnInit {
  private readonly todoApi = inject(TODO_API_SERVICE);
  readonly list = signal<TodoListResponse | null>(null);
  readonly stats = signal<TodoStatisticsDto | null>(null);

  ngOnInit(): void {
    this.todoApi.listTodos({ status: 'active' }).subscribe((response) => {
      this.list.set(response);
    });
    this.todoApi.getStatistics().subscribe((statistics) => {
      this.stats.set(statistics);
    });
  }
}

describe('TodoMockService', () => {
  const fixedNow = new Date('2026-12-13T10:00:00.000Z');
  let service: TodoMockService;

  beforeEach(() => {
    TestBed.configureTestingModule({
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
    });

    service = TestBed.inject(TodoMockService);
  });

  it('provides health status matching HealthStatusResponse contract', () => {
    const health = subscribeSync(service.getHealth());

    expect(health.status).toBe('Healthy');
    expect(health.application).toBe('TodoApp.MockApi');
    expect(health.timestampUtc).toBe(fixedNow.toISOString());
  });

  it('seeds default todos across all deadline and completion states', () => {
    const list = subscribeSync(service.listTodos());

    expect(list.totalCount).toBe(6);
    expect(list.items.length).toBe(6);
    // Default sort is createdAt desc (id 6 created 1 day ago is first)
    expect(list.items[0].id).toBe(6);
    expect(list.items[list.items.length - 1].id).toBe(5);
  });

  it('returns defensive copies so mutating returned DTOs does not corrupt the store', () => {
    const firstRead = subscribeSync(service.getTodoById(1));
    firstRead.title = 'Mutated externally';

    const secondRead = subscribeSync(service.getTodoById(1));
    expect(secondRead.title).not.toBe('Mutated externally');
  });

  describe('listTodos filtering and sorting', () => {
    it('filters by trimmed case-insensitive search across title and description', () => {
      const byTitle = subscribeSync(
        service.listTodos({ search: '  API CONTRACTS  ' })
      );
      expect(byTitle.totalCount).toBe(1);
      expect(byTitle.items[0].id).toBe(1);

      const byDescription = subscribeSync(
        service.listTodos({ search: 'localStorage' })
      );
      expect(byDescription.totalCount).toBe(1);
      expect(byDescription.items[0].id).toBe(6);
    });

    it('filters by completion status', () => {
      const active = subscribeSync(service.listTodos({ status: 'active' }));
      expect(active.totalCount).toBe(4);
      expect(active.items.every((item) => !item.isCompleted)).toBeTrue();

      const completed = subscribeSync(
        service.listTodos({ status: 'completed' })
      );
      expect(completed.totalCount).toBe(2);
      expect(completed.items.every((item) => item.isCompleted)).toBeTrue();
    });

    it('filters by deadline classification and deadline range', () => {
      expect(
        subscribeSync(service.listTodos({ deadline: 'overdue' })).items.map(
          (t) => t.id
        )
      ).toEqual([3]);

      expect(
        subscribeSync(service.listTodos({ deadline: 'dueToday' })).items.map(
          (t) => t.id
        )
      ).toEqual([2]);

      expect(
        subscribeSync(service.listTodos({ deadline: 'upcoming' })).items.map(
          (t) => t.id
        )
      ).toEqual([1]);

      expect(
        subscribeSync(service.listTodos({ deadline: 'none' })).items.map(
          (t) => t.id
        )
      ).toEqual([6, 4]);

      expect(
        subscribeSync(service.listTodos({ deadline: 'hasDeadline' })).totalCount
      ).toBe(4);

      const ranged = subscribeSync(
        service.listTodos({
          deadlineFrom: '2026-12-12T00:00:00Z',
          deadlineTo: '2026-12-14T00:00:00Z',
        })
      );
      expect(ranged.items.map((t) => t.id)).toEqual([2, 5]);
    });

    it('places null deadlines last when sorting by deadline in both directions', () => {
      const asc = subscribeSync(
        service.listTodos({ sortBy: 'deadline', sortDirection: 'asc' })
      );
      expect(asc.items.map((t) => t.id)).toEqual([3, 5, 2, 1, 6, 4]);

      const desc = subscribeSync(
        service.listTodos({ sortBy: 'deadline', sortDirection: 'desc' })
      );
      expect(desc.items.map((t) => t.id)).toEqual([1, 2, 5, 3, 6, 4]);
    });

    it('sorts by title and completion state deterministically', () => {
      const byTitleAsc = subscribeSync(
        service.listTodos({ sortBy: 'title', sortDirection: 'asc' })
      );
      expect(byTitleAsc.items[0].id).toBe(5);
      expect(byTitleAsc.items[byTitleAsc.items.length - 1].id).toBe(3);

      const byCompletedDesc = subscribeSync(
        service.listTodos({ sortBy: 'isCompleted', sortDirection: 'desc' })
      );
      expect(byCompletedDesc.items.slice(0, 2).map((t) => t.isCompleted)).toEqual(
        [true, true]
      );
    });

    it('filters by priority and sorts by priority deterministically', () => {
      const highOnly = subscribeSync(service.listTodos({ priority: 'high' }));
      expect(highOnly.items.map((t) => t.id)).toEqual([2, 1]);

      const lowOnly = subscribeSync(service.listTodos({ priority: 'low' }));
      expect(lowOnly.items.map((t) => t.id)).toEqual([6, 4]);

      const sortedDesc = subscribeSync(
        service.listTodos({ sortBy: 'priority', sortDirection: 'desc' })
      );
      expect(sortedDesc.items.map((t) => t.priority)).toEqual([
        'high',
        'high',
        'medium',
        'medium',
        'low',
        'low',
      ]);

      const sortedAsc = subscribeSync(
        service.listTodos({ sortBy: 'priority', sortDirection: 'asc' })
      );
      expect(sortedAsc.items.map((t) => t.priority)).toEqual([
        'low',
        'low',
        'medium',
        'medium',
        'high',
        'high',
      ]);
    });

    it('rejects invalid query parameters with 400 VALIDATION_ERROR', () => {
      const error = captureErrorSync(
        service.listTodos({
          deadlineFrom: '2026-12-20T00:00:00Z',
          deadlineTo: '2026-12-19T00:00:00Z',
        })
      );

      expect(error.status).toBe(400);
      expect(error.errorCode).toBe(API_ERROR_CODES.validationError);
      expect(error.validationErrors?.['deadlineFrom']).toBeDefined();
    });
  });

  describe('CRUD and completion mutations', () => {
    it('creates a todo, normalizes fields, and assigns UTC timestamps', () => {
      const created = subscribeSync(
        service.createTodo({
          title: '  New mock task  ',
          description: null,
          deadline: '2026-12-20T20:30:00+02:00',
        })
      );

      expect(created.id).toBe(7);
      expect(created.title).toBe('New mock task');
      expect(created.description).toBe('');
      expect(created.isCompleted).toBeFalse();
      expect(created.priority).toBe('medium');
      expect(created.createdAt).toBe(fixedNow.toISOString());
      expect(created.deadline).toBe('2026-12-20T18:30:00.000Z');

      const fetched = subscribeSync(service.getTodoById(7));
      expect(fetched).toEqual(created);
    });

    it('updates editable fields and preserves id and createdAt', () => {
      const before = subscribeSync(service.getTodoById(1));

      const updated = subscribeSync(
        service.updateTodo(1, {
          title: '  Updated title  ',
          description: '  Updated description  ',
          isCompleted: true,
          deadline: null,
        })
      );

      expect(updated.id).toBe(before.id);
      expect(updated.createdAt).toBe(before.createdAt);
      expect(updated.title).toBe('Updated title');
      expect(updated.description).toBe('Updated description');
      expect(updated.isCompleted).toBeTrue();
      expect(updated.deadline).toBeNull();
    });

    it('updates completion state independently via updateTodoCompletion', () => {
      const before = subscribeSync(service.getTodoById(4));
      expect(before.isCompleted).toBeFalse();

      const updated = subscribeSync(
        service.updateTodoCompletion(4, { isCompleted: true })
      );

      expect(updated.isCompleted).toBeTrue();
      expect(updated.title).toBe(before.title);
      expect(updated.description).toBe(before.description);
      expect(updated.deadline).toBe(before.deadline);
    });

    it('deletes an existing todo and returns 404 on subsequent lookup', () => {
      subscribeSync(service.deleteTodo(2));

      const error = captureErrorSync(service.getTodoById(2));
      expect(error.status).toBe(404);
      expect(error.errorCode).toBe(API_ERROR_CODES.todoNotFound);
    });

    it('returns 400 validation errors and 404 not-found errors appropriately', () => {
      const invalidIdError = captureErrorSync(service.getTodoById(0));
      expect(invalidIdError.status).toBe(400);
      expect(invalidIdError.validationErrors?.['id']).toBeDefined();

      const invalidCreateError = captureErrorSync(
        service.createTodo({
          title: '   ',
          deadline: '2026-12-20T18:00:00',
        })
      );
      expect(invalidCreateError.status).toBe(400);
      expect(invalidCreateError.validationErrors?.['title']).toBeDefined();
      expect(invalidCreateError.validationErrors?.['deadline']).toBeDefined();

      const notFoundUpdateError = captureErrorSync(
        service.updateTodo(999, {
          title: 'Missing',
          description: '',
          isCompleted: false,
          deadline: null,
        })
      );
      expect(notFoundUpdateError.status).toBe(404);
      expect(notFoundUpdateError.errorCode).toBe(API_ERROR_CODES.todoNotFound);

      const notFoundDeleteError = captureErrorSync(service.deleteTodo(999));
      expect(notFoundDeleteError.status).toBe(404);
    });
  });

  describe('getStatistics', () => {
    it('computes accurate aggregate counts and completionRate from stored todos', () => {
      const stats = subscribeSync(service.getStatistics());

      expect(stats).toEqual({
        totalCount: 6,
        completedCount: 2,
        activeCount: 4,
        overdueCount: 1,
        dueTodayCount: 1,
        upcomingCount: 1,
        noDeadlineCount: 2,
        completionRate: 33.33,
        computedAtUtc: fixedNow.toISOString(),
      });
    });

    it('returns zeroed metrics when no todos exist', () => {
      service.clear();
      const stats = subscribeSync(service.getStatistics());

      expect(stats).toEqual({
        totalCount: 0,
        completedCount: 0,
        activeCount: 0,
        overdueCount: 0,
        dueTodayCount: 0,
        upcomingCount: 0,
        noDeadlineCount: 0,
        completionRate: 0,
        computedAtUtc: fixedNow.toISOString(),
      });
    });

    it('supports custom seed data for component test isolation', () => {
      const customSeed: TodoItemDto[] = [
        {
          id: 10,
          title: 'Seeded item',
          description: '',
          isCompleted: true,
          createdAt: '2026-12-13T08:00:00.000Z',
          deadline: null,
          priority: 'high',
        },
      ];
      service.seed(customSeed);

      expect(service.snapshot()).toEqual(customSeed);
      const createdNext = subscribeSync(
        service.createTodo({ title: 'After custom seed' })
      );
      expect(createdNext.id).toBe(11);
    });
  });

  describe('component integration', () => {
    it('allows standalone Angular components to inject and consume TODO_API_SERVICE', () => {
      const fixture = TestBed.createComponent(TestTodoConsumerComponent);
      fixture.detectChanges();

      const host = fixture.nativeElement as HTMLElement;
      expect(host.querySelector('.todo-count')?.textContent?.trim()).toBe('4');
      expect(host.querySelector('.active-count')?.textContent?.trim()).toBe(
        '4'
      );
      expect(TestBed.inject(TODO_API_SERVICE)).toBe(service);
    });
  });

  describe('subtask operations', () => {
    it('clears subtasks on clear() and seed()', () => {
      subscribeSync(service.createSubtask(1, { title: 'Subtask A' }));
      expect(subscribeSync(service.getSubtasks(1)).totalCount).toBe(1);

      service.clear();
      service.seed([
        {
          id: 1,
          title: 'Fresh todo',
          description: '',
          priority: 'medium',
          isCompleted: false,
          createdAt: '2026-12-13T07:00:00Z',
          deadline: null,
        },
      ]);
      expect(subscribeSync(service.getSubtasks(1)).totalCount).toBe(0);
    });

    it('validates subtask title and returns SUBTASK_NOT_FOUND vs TODO_NOT_FOUND', () => {
      const blankError = captureErrorSync(
        service.createSubtask(1, { title: '   ' })
      );
      expect(blankError.status).toBe(400);
      expect(blankError.validationErrors?.['title']).toBeDefined();

      const missingTodoError = captureErrorSync(
        service.updateSubtask(999, 1, { title: 'Valid', isCompleted: true })
      );
      expect(missingTodoError.status).toBe(404);
      expect(missingTodoError.errorCode).toBe(API_ERROR_CODES.todoNotFound);

      const missingSubtaskError = captureErrorSync(
        service.updateSubtask(1, 999, { title: 'Valid', isCompleted: true })
      );
      expect(missingSubtaskError.status).toBe(404);
      expect(missingSubtaskError.errorCode).toBe(API_ERROR_CODES.subtaskNotFound);

      const missingDeleteError = captureErrorSync(service.deleteSubtask(1, 999));
      expect(missingDeleteError.status).toBe(404);
      expect(missingDeleteError.errorCode).toBe(API_ERROR_CODES.subtaskNotFound);
    });

    it('deletes subtasks when parent todo is deleted', () => {
      const created = subscribeSync(
        service.createSubtask(1, { title: 'Cascade me' })
      );
      expect(created.todoId).toBe(1);

      subscribeSync(service.deleteTodo(1));
      const lookupError = captureErrorSync(service.getSubtasks(1));
      expect(lookupError.status).toBe(404);
      expect(lookupError.errorCode).toBe(API_ERROR_CODES.todoNotFound);
    });
  });
});
