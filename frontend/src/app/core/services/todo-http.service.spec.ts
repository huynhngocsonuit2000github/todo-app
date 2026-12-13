import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import {
  API_ERROR_CODES,
  API_ERROR_TYPES,
  TODO_API_ROUTES,
  TodoApiError,
  TodoItemDto,
  TodoListResponse,
  TodoStatisticsDto,
} from '../models/todo.models';
import { TodoHttpService } from './todo-http.service';

describe('TodoHttpService', () => {
  let service: TodoHttpService;
  let httpMock: HttpTestingController;

  const sampleTodo: TodoItemDto = {
    id: 1,
    title: 'Integrate CRUD APIs',
    description: 'Connect Angular frontend to ASP.NET Core backend.',
    isCompleted: false,
    createdAt: '2026-12-13T09:00:00.000Z',
    deadline: '2026-12-20T18:00:00.000Z',
    priority: 'high',
  };

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    service = TestBed.inject(TodoHttpService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('lists todos with query parameters', () => {
    const response: TodoListResponse = {
      items: [sampleTodo],
      totalCount: 1,
    };

    let actual: TodoListResponse | undefined;
    service
      .listTodos({
        search: 'CRUD',
        status: 'active',
        priority: 'high',
        deadline: 'upcoming',
        sortBy: 'priority',
        sortDirection: 'desc',
      })
      .subscribe((result) => {
        actual = result;
      });

    const req = httpMock.expectOne(
      (request) =>
        request.url === TODO_API_ROUTES.todos &&
        request.method === 'GET' &&
        request.params.get('search') === 'CRUD' &&
        request.params.get('status') === 'active' &&
        request.params.get('priority') === 'high' &&
        request.params.get('deadline') === 'upcoming' &&
        request.params.get('sortBy') === 'priority' &&
        request.params.get('sortDirection') === 'desc'
    );
    req.flush(response);

    expect(actual).toEqual(response);
  });

  it('lists calendar todos with deadlineFrom and deadlineTo UTC bounds', () => {
    const response: TodoListResponse = {
      items: [sampleTodo],
      totalCount: 1,
    };

    let actual: TodoListResponse | undefined;
    service
      .listTodos({
        deadline: 'hasDeadline',
        deadlineFrom: '2026-12-14T05:00:00.000Z',
        deadlineTo: '2026-12-21T04:59:59.999Z',
        status: 'all',
        sortBy: 'deadline',
        sortDirection: 'asc',
      })
      .subscribe((result) => {
        actual = result;
      });

    const req = httpMock.expectOne(
      (request) =>
        request.url === TODO_API_ROUTES.todos &&
        request.method === 'GET' &&
        request.params.get('deadline') === 'hasDeadline' &&
        request.params.get('deadlineFrom') === '2026-12-14T05:00:00.000Z' &&
        request.params.get('deadlineTo') === '2026-12-21T04:59:59.999Z' &&
        request.params.get('status') === 'all' &&
        request.params.get('sortBy') === 'deadline' &&
        request.params.get('sortDirection') === 'asc'
    );
    req.flush(response);

    expect(actual).toEqual(response);
  });

  it('fetches a single todo by id', () => {
    let actual: TodoItemDto | undefined;
    service.getTodoById(1).subscribe((result) => {
      actual = result;
    });

    const req = httpMock.expectOne(TODO_API_ROUTES.todoById(1));
    expect(req.request.method).toBe('GET');
    req.flush(sampleTodo);

    expect(actual).toEqual(sampleTodo);
  });

  it('creates a todo via POST', () => {
    let actual: TodoItemDto | undefined;
    service
      .createTodo({
        title: sampleTodo.title,
        description: sampleTodo.description,
        deadline: sampleTodo.deadline,
        priority: sampleTodo.priority,
      })
      .subscribe((result) => {
        actual = result;
      });

    const req = httpMock.expectOne(TODO_API_ROUTES.todos);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      title: sampleTodo.title,
      description: sampleTodo.description,
      deadline: sampleTodo.deadline,
      priority: sampleTodo.priority,
    });
    req.flush(sampleTodo);

    expect(actual).toEqual(sampleTodo);
  });

  it('updates a todo via PUT', () => {
    const updated: TodoItemDto = { ...sampleTodo, title: 'Updated title' };
    let actual: TodoItemDto | undefined;

    service
      .updateTodo(1, {
        title: 'Updated title',
        description: sampleTodo.description,
        isCompleted: false,
        deadline: sampleTodo.deadline,
      })
      .subscribe((result) => {
        actual = result;
      });

    const req = httpMock.expectOne(TODO_API_ROUTES.todoById(1));
    expect(req.request.method).toBe('PUT');
    req.flush(updated);

    expect(actual).toEqual(updated);
  });

  it('updates todo completion via PATCH', () => {
    const completed: TodoItemDto = { ...sampleTodo, isCompleted: true };
    let actual: TodoItemDto | undefined;

    service
      .updateTodoCompletion(1, { isCompleted: true })
      .subscribe((result) => {
        actual = result;
      });

    const req = httpMock.expectOne(TODO_API_ROUTES.todoCompletion(1));
    expect(req.request.method).toBe('PATCH');
    expect(req.request.body).toEqual({ isCompleted: true });
    req.flush(completed);

    expect(actual).toEqual(completed);
  });

  it('deletes a todo via DELETE', () => {
    let completed = false;
    service.deleteTodo(1).subscribe(() => {
      completed = true;
    });

    const req = httpMock.expectOne(TODO_API_ROUTES.todoById(1));
    expect(req.request.method).toBe('DELETE');
    req.flush(null);

    expect(completed).toBeTrue();
  });

  it('fetches statistics via GET', () => {
    const stats: TodoStatisticsDto = {
      totalCount: 1,
      completedCount: 0,
      activeCount: 1,
      overdueCount: 0,
      dueTodayCount: 0,
      upcomingCount: 1,
      noDeadlineCount: 0,
      completionRate: 0,
      computedAtUtc: '2026-12-13T09:00:00.000Z',
    };

    let actual: TodoStatisticsDto | undefined;
    service.getStatistics().subscribe((result) => {
      actual = result;
    });

    const req = httpMock.expectOne(TODO_API_ROUTES.statistics);
    expect(req.request.method).toBe('GET');
    req.flush(stats);

    expect(actual).toEqual(stats);
  });

  it('maps RFC 7807 validation errors to TodoApiError', () => {
    let caughtError: unknown;
    service.createTodo({ title: '' }).subscribe({
      error: (err: unknown) => {
        caughtError = err;
      },
    });

    const req = httpMock.expectOne(TODO_API_ROUTES.todos);
    req.flush(
      {
        type: API_ERROR_TYPES.validationFailed,
        title: 'One or more validation errors occurred.',
        status: 400,
        errorCode: API_ERROR_CODES.validationError,
        errors: {
          title: ['Title is required.'],
        },
      },
      { status: 400, statusText: 'Bad Request' }
    );

    expect(caughtError).toBeInstanceOf(TodoApiError);
    const apiError = caughtError as TodoApiError;
    expect(apiError.status).toBe(400);
    expect(apiError.errorCode).toBe(API_ERROR_CODES.validationError);
    expect(apiError.validationErrors).toEqual({
      title: ['Title is required.'],
    });
  });

  it('maps unexpected HTTP errors to TodoApiError', () => {
    let caughtError: unknown;
    service.getTodoById(999).subscribe({
      error: (err: unknown) => {
        caughtError = err;
      },
    });

    const req = httpMock.expectOne(TODO_API_ROUTES.todoById(999));
    req.flush('Gateway Timeout', {
      status: 504,
      statusText: 'Gateway Timeout',
    });

    expect(caughtError).toBeInstanceOf(TodoApiError);
    const apiError = caughtError as TodoApiError;
    expect(apiError.status).toBe(504);
    expect(apiError.errorCode).toBe(API_ERROR_CODES.internalServerError);
  });
});
