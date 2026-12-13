import { InjectionToken, Injectable, inject, signal } from '@angular/core';
import { Observable, defer, of, throwError } from 'rxjs';

import {
  API_ERROR_CODES,
  API_ERROR_TYPES,
  ApiErrorResponse,
  CategoryDto,
  CreateCategoryRequest,
  CreateSubtaskRequest,
  CreateTagRequest,
  CreateTodoRequest,
  HealthStatusResponse,
  SubtaskItemDto,
  SubtaskListResponse,
  TODO_API_ROUTES,
  TODO_VALIDATION_LIMITS,
  TagDto,
  TodoApiError,
  TodoApiService,
  TodoItemDto,
  TodoListResponse,
  TodoPriority,
  TodoQueryParameters,
  TodoSortField,
  TodoStatisticsDto,
  TodoStatus,
  UpdateCategoryRequest,
  UpdateSubtaskCompletionRequest,
  UpdateSubtaskRequest,
  UpdateTagRequest,
  UpdateTodoCompletionRequest,
  UpdateTodoRequest,
  UpdateTodoStatusRequest,
  computeTodoCompletionRate,
  computeTodoDeadlineStatus,
  createTodoNotFoundErrorResponse,
  createValidationErrorResponse,
  normalizeToUtcIsoString,
  normalizeTodoQuery,
  validateCreateTodoRequest,
  validateTodoId,
  validateTodoQueryParameters,
  validateUpdateTodoCompletionRequest,
  validateUpdateTodoRequest,
} from '../models/todo.models';

/**
 * Clock provider token used by TodoMockService for deterministic UTC testing.
 */
export const TODO_MOCK_CLOCK = new InjectionToken<() => Date>('TODO_MOCK_CLOCK', {
  providedIn: 'root',
  factory: () => () => new Date(),
});

const DAY_IN_MS = 86_400_000;

/**
 * Builds deterministic default mock Todo items spanning all completion and deadline states.
 */
export function createDefaultTodoSeed(nowUtc: Date = new Date()): TodoItemDto[] {
  const nowMs = nowUtc.getTime();
  const endOfTodayUtc = new Date(
    Date.UTC(
      nowUtc.getUTCFullYear(),
      nowUtc.getUTCMonth(),
      nowUtc.getUTCDate(),
      23,
      59,
      59,
      999
    )
  );

  return [
    {
      id: 1,
      title: 'Review shared API contracts',
      description: 'Verify DTO field names, UTC timestamps, and validation rules.',
      isCompleted: false,
      createdAt: new Date(nowMs - 5 * DAY_IN_MS).toISOString(),
      deadline: new Date(nowMs + 3 * DAY_IN_MS).toISOString(),
      priority: 'high',
    },
    {
      id: 2,
      title: 'Submit sprint progress summary',
      description: 'Send today’s status report before end of UTC day.',
      isCompleted: false,
      createdAt: new Date(nowMs - 4 * DAY_IN_MS).toISOString(),
      deadline: endOfTodayUtc.toISOString(),
      priority: 'high',
    },
    {
      id: 3,
      title: 'Triage overdue dependency update',
      description: 'Check security advisories and update patch dependencies.',
      isCompleted: false,
      createdAt: new Date(nowMs - 3 * DAY_IN_MS).toISOString(),
      deadline: new Date(nowMs - 2 * DAY_IN_MS).toISOString(),
      priority: 'medium',
    },
    {
      id: 4,
      title: 'Refine component accessibility labels',
      description: 'Audit keyboard focus order and ARIA attributes.',
      isCompleted: false,
      createdAt: new Date(nowMs - 2 * DAY_IN_MS).toISOString(),
      deadline: null,
      priority: 'low',
    },
    {
      id: 5,
      title: 'Configure SQLite persistence baseline',
      description: 'Initial schema migration and connection options verified.',
      isCompleted: true,
      createdAt: new Date(nowMs - 6 * DAY_IN_MS).toISOString(),
      deadline: new Date(nowMs - 1 * DAY_IN_MS).toISOString(),
      priority: 'medium',
    },
    {
      id: 6,
      title: 'Set up light and dark CSS themes',
      description: 'Persist theme choice in browser localStorage.',
      isCompleted: true,
      createdAt: new Date(nowMs - 1 * DAY_IN_MS).toISOString(),
      deadline: null,
      priority: 'low',
    },
  ];
}

/**
 * In-memory typed mock implementation of TodoApiService matching backend REST contracts.
 */
@Injectable({
  providedIn: 'root',
})
export class TodoMockService implements TodoApiService {
  private readonly clock = inject(TODO_MOCK_CLOCK);
  private readonly itemsSignal = signal<TodoItemDto[]>([]);
  private readonly categoriesSignal = signal<CategoryDto[]>([
    { id: 1, name: 'Work', color: '#3b82f6' },
    { id: 2, name: 'Personal', color: '#10b981' },
  ]);
  private readonly tagsSignal = signal<TagDto[]>([
    { id: 1, name: 'Urgent', color: '#ef4444' },
    { id: 2, name: 'Quick', color: '#f59e0b' },
  ]);
  private readonly subtasksSignal = signal<SubtaskItemDto[]>([]);
  private nextId = 1;
  private nextCategoryId = 3;
  private nextTagId = 3;
  private nextSubtaskId = 1;

  /** Readonly reactive snapshot of stored Todo DTOs. */
  readonly todos = this.itemsSignal.asReadonly();

  constructor() {
    this.reset();
  }

  listCategories(): Observable<CategoryDto[]> {
    return defer(() => of([...this.categoriesSignal()]));
  }

  createCategory(request: CreateCategoryRequest): Observable<CategoryDto> {
    return defer(() => {
      const name = (request.name ?? '').trim();
      if (!name || name.length > 100) {
        return throwError(
          () =>
            new TodoApiError({
              type: API_ERROR_TYPES.validationFailed,
              title: 'Validation failed.',
              status: 400,
              detail: 'Name must be between 1 and 100 characters.',
              errorCode: API_ERROR_CODES.validationError,
            })
        );
      }
      if (this.categoriesSignal().some((c) => c.name.toLowerCase() === name.toLowerCase())) {
        return throwError(
          () =>
            new TodoApiError({
              type: 'https://todo-app.contracts/errors/conflict',
              title: 'Resource conflict.',
              status: 409,
              detail: `Category '${name}' already exists.`,
              errorCode: 'CONFLICT',
            })
        );
      }
      const created: CategoryDto = {
        id: this.nextCategoryId++,
        name,
        color: request.color || '#3b82f6',
      };
      this.categoriesSignal.update((items) => [...items, created]);
      return of(created);
    });
  }

  updateCategory(id: number, request: UpdateCategoryRequest): Observable<CategoryDto> {
    return defer(() => {
      const existing = this.categoriesSignal().find((item) => item.id === id);
      if (!existing) {
        return throwError(
          () =>
            new TodoApiError({
              type: API_ERROR_TYPES.notFound,
              title: 'Category was not found.',
              status: 404,
              detail: `No category exists with id ${id}.`,
              errorCode: 'CATEGORY_NOT_FOUND',
            })
        );
      }
      const name = (request.name ?? '').trim();
      if (!name || name.length > 100) {
        return throwError(
          () =>
            new TodoApiError({
              type: API_ERROR_TYPES.validationFailed,
              title: 'Validation failed.',
              status: 400,
              detail: 'Name must be between 1 and 100 characters.',
              errorCode: API_ERROR_CODES.validationError,
            })
        );
      }
      if (this.categoriesSignal().some((c) => c.id !== id && c.name.toLowerCase() === name.toLowerCase())) {
        return throwError(
          () =>
            new TodoApiError({
              type: 'https://todo-app.contracts/errors/conflict',
              title: 'Resource conflict.',
              status: 409,
              detail: `Category '${name}' already exists.`,
              errorCode: 'CONFLICT',
            })
        );
      }
      const updated: CategoryDto = {
        id,
        name,
        color: request.color || '#3b82f6',
      };
      this.categoriesSignal.update((items) =>
        items.map((item) => (item.id === id ? updated : item))
      );
      this.itemsSignal.update((todos) =>
        todos.map((t) => (t.categoryId === id ? { ...t, category: updated } : t))
      );
      return of(updated);
    });
  }

  deleteCategory(id: number): Observable<void> {
    return defer(() => {
      const existing = this.categoriesSignal().find((item) => item.id === id);
      if (!existing) {
        return throwError(
          () =>
            new TodoApiError({
              type: API_ERROR_TYPES.notFound,
              title: 'Category was not found.',
              status: 404,
              detail: `No category exists with id ${id}.`,
              errorCode: 'CATEGORY_NOT_FOUND',
            })
        );
      }
      this.categoriesSignal.update((items) => items.filter((item) => item.id !== id));
      this.itemsSignal.update((todos) =>
        todos.map((t) => (t.categoryId === id ? { ...t, categoryId: null, category: null } : t))
      );
      return of(undefined);
    });
  }

  listTags(): Observable<TagDto[]> {
    return defer(() => of([...this.tagsSignal()]));
  }

  createTag(request: CreateTagRequest): Observable<TagDto> {
    return defer(() => {
      const name = (request.name ?? '').trim();
      if (!name || name.length > 100) {
        return throwError(
          () =>
            new TodoApiError({
              type: API_ERROR_TYPES.validationFailed,
              title: 'Validation failed.',
              status: 400,
              detail: 'Name must be between 1 and 100 characters.',
              errorCode: API_ERROR_CODES.validationError,
            })
        );
      }
      if (this.tagsSignal().some((t) => t.name.toLowerCase() === name.toLowerCase())) {
        return throwError(
          () =>
            new TodoApiError({
              type: 'https://todo-app.contracts/errors/conflict',
              title: 'Resource conflict.',
              status: 409,
              detail: `Tag '${name}' already exists.`,
              errorCode: 'CONFLICT',
            })
        );
      }
      const created: TagDto = {
        id: this.nextTagId++,
        name,
        color: request.color || '#10b981',
      };
      this.tagsSignal.update((items) => [...items, created]);
      return of(created);
    });
  }

  updateTag(id: number, request: UpdateTagRequest): Observable<TagDto> {
    return defer(() => {
      const existing = this.tagsSignal().find((item) => item.id === id);
      if (!existing) {
        return throwError(
          () =>
            new TodoApiError({
              type: API_ERROR_TYPES.notFound,
              title: 'Tag was not found.',
              status: 404,
              detail: `No tag exists with id ${id}.`,
              errorCode: 'TAG_NOT_FOUND',
            })
        );
      }
      const name = (request.name ?? '').trim();
      if (!name || name.length > 100) {
        return throwError(
          () =>
            new TodoApiError({
              type: API_ERROR_TYPES.validationFailed,
              title: 'Validation failed.',
              status: 400,
              detail: 'Name must be between 1 and 100 characters.',
              errorCode: API_ERROR_CODES.validationError,
            })
        );
      }
      if (this.tagsSignal().some((t) => t.id !== id && t.name.toLowerCase() === name.toLowerCase())) {
        return throwError(
          () =>
            new TodoApiError({
              type: 'https://todo-app.contracts/errors/conflict',
              title: 'Resource conflict.',
              status: 409,
              detail: `Tag '${name}' already exists.`,
              errorCode: 'CONFLICT',
            })
        );
      }
      const updated: TagDto = {
        id,
        name,
        color: request.color || '#10b981',
      };
      this.tagsSignal.update((items) =>
        items.map((item) => (item.id === id ? updated : item))
      );
      this.itemsSignal.update((todos) =>
        todos.map((t) =>
          t.tags
            ? {
                ...t,
                tags: t.tags.map((tag) => (tag.id === id ? updated : tag)),
              }
            : t
        )
      );
      return of(updated);
    });
  }

  deleteTag(id: number): Observable<void> {
    return defer(() => {
      const existing = this.tagsSignal().find((item) => item.id === id);
      if (!existing) {
        return throwError(
          () =>
            new TodoApiError({
              type: API_ERROR_TYPES.notFound,
              title: 'Tag was not found.',
              status: 404,
              detail: `No tag exists with id ${id}.`,
              errorCode: 'TAG_NOT_FOUND',
            })
        );
      }
      this.tagsSignal.update((items) => items.filter((item) => item.id !== id));
      this.itemsSignal.update((todos) =>
        todos.map((t) => ({
          ...t,
          tags: (t.tags ?? []).filter((tag) => tag.id !== id),
        }))
      );
      return of(undefined);
    });
  }

  private buildUrlOrNoop(): void {}
  reset(): void {
    this.seed(createDefaultTodoSeed(this.clock()));
  }

  /**
   * Replaces the in-memory store with defensive clones of the provided items.
   */
  seed(items: readonly TodoItemDto[]): void {
    const cloned = items.map(cloneTodoDto);
    this.itemsSignal.set(cloned);
    const maxId = cloned.reduce((max, item) => Math.max(max, item.id), 0);
    this.nextId = maxId + 1;
    this.subtasksSignal.set([]);
    this.nextSubtaskId = 1;
  }

  /**
   * Removes all Todo items from the in-memory store and resets ID generation to 1.
   */
  clear(): void {
    this.itemsSignal.set([]);
    this.nextId = 1;
    this.subtasksSignal.set([]);
    this.nextSubtaskId = 1;
  }

  /**
   * Returns a defensive copy of all currently stored Todo DTOs.
   */
  snapshot(): TodoItemDto[] {
    return this.itemsSignal().map(cloneTodoDto);
  }

  getHealth(): Observable<HealthStatusResponse> {
    return defer(() =>
      of({
        status: 'Healthy',
        application: 'TodoApp.MockApi',
        timestampUtc: this.clock().toISOString(),
      })
    );
  }

  listTodos(query: TodoQueryParameters = {}): Observable<TodoListResponse> {
    return defer(() => {
      const validationErrors = validateTodoQueryParameters(query);
      if (hasErrors(validationErrors)) {
        return throwError(
          () =>
            new TodoApiError(
              createValidationErrorResponse(validationErrors, TODO_API_ROUTES.todos)
            )
        );
      }

      const nowUtc = this.clock();
      const normalized = normalizeTodoQuery(query);
      const searchTerm = normalized.search.toLowerCase();
      const deadlineFromMs =
        normalized.deadlineFrom !== null ? Date.parse(normalized.deadlineFrom) : null;
      const deadlineToMs =
        normalized.deadlineTo !== null ? Date.parse(normalized.deadlineTo) : null;

      const filtered = this.itemsSignal().filter((item) => {
        if (searchTerm.length > 0) {
          const matchesTitle = item.title.toLowerCase().includes(searchTerm);
          const matchesDescription = item.description.toLowerCase().includes(searchTerm);
          if (!matchesTitle && !matchesDescription) {
            return false;
          }
        }

        if (normalized.status === 'active' && item.isCompleted) {
          return false;
        }
        if (normalized.status === 'completed' && !item.isCompleted) {
          return false;
        }

        if (normalized.priority !== 'all' && item.priority !== normalized.priority) {
          return false;
        }

        if (normalized.categoryId != null && item.categoryId !== normalized.categoryId) {
          return false;
        }

        if (
          normalized.tagId != null &&
          !(item.tags ?? []).some((tag) => tag.id === normalized.tagId)
        ) {
          return false;
        }

        if (normalized.deadline !== 'all') {
          if (normalized.deadline === 'hasDeadline') {
            if (item.deadline === null) {
              return false;
            }
          } else {
            const status = computeTodoDeadlineStatus(
              item.deadline,
              item.isCompleted,
              nowUtc
            );
            if (status !== normalized.deadline) {
              return false;
            }
          }
        }

        if (deadlineFromMs !== null || deadlineToMs !== null) {
          if (item.deadline === null) {
            return false;
          }

          const itemDeadlineMs = Date.parse(item.deadline);
          if (deadlineFromMs !== null && itemDeadlineMs < deadlineFromMs) {
            return false;
          }
          if (deadlineToMs !== null && itemDeadlineMs > deadlineToMs) {
            return false;
          }
        }

        return true;
      });

      const sorted = [...filtered]
        .sort((a, b) =>
          compareTodos(a, b, normalized.sortBy, normalized.sortDirection)
        )
        .map(cloneTodoDto);

      return of({
        items: sorted,
        totalCount: sorted.length,
      });
    });
  }

  getTodoById(id: number): Observable<TodoItemDto> {
    return defer(() => {
      const instance = TODO_API_ROUTES.todoById(id);
      const idErrors = validateTodoId(id);
      if (hasErrors(idErrors)) {
        return throwError(
          () => new TodoApiError(createValidationErrorResponse(idErrors, instance))
        );
      }

      const found = this.itemsSignal().find((item) => item.id === id);
      if (found === undefined) {
        return throwError(
          () => new TodoApiError(createTodoNotFoundErrorResponse(id, instance))
        );
      }

      return of(cloneTodoDto(found));
    });
  }

  createTodo(request: CreateTodoRequest): Observable<TodoItemDto> {
    return defer(() => {
      const validationErrors = validateCreateTodoRequest(request);
      if (hasErrors(validationErrors)) {
        return throwError(
          () =>
            new TodoApiError(
              createValidationErrorResponse(validationErrors, TODO_API_ROUTES.todos)
            )
        );
      }

      const resolvedCategory =
        request.categoryId != null
          ? (this.categoriesSignal().find((c) => c.id === request.categoryId) ?? null)
          : null;
      const resolvedTags =
        request.tagIds !== undefined
          ? this.tagsSignal().filter((t) => request.tagIds!.includes(t.id))
          : undefined;

      const initialStatus = request.status ?? 'todo';
      const created: TodoItemDto = {
        id: this.nextId++,
        title: request.title.trim(),
        description: request.description?.trim() ?? '',
        isCompleted: initialStatus === 'done',
        status: initialStatus,
        createdAt: this.clock().toISOString(),
        deadline: normalizeToUtcIsoString(request.deadline),
        priority: request.priority ?? 'medium',
        ...(request.categoryId !== undefined
          ? { categoryId: request.categoryId, category: resolvedCategory }
          : {}),
        ...(resolvedTags !== undefined ? { tags: resolvedTags } : {}),
      };

      this.itemsSignal.update((items) => [...items, created]);
      return of(cloneTodoDto(created));
    });
  }

  updateTodo(id: number, request: UpdateTodoRequest): Observable<TodoItemDto> {
    return defer(() => {
      const instance = TODO_API_ROUTES.todoById(id);
      const errors = {
        ...validateTodoId(id),
        ...validateUpdateTodoRequest(request),
      };

      if (hasErrors(errors)) {
        return throwError(
          () => new TodoApiError(createValidationErrorResponse(errors, instance))
        );
      }

      const currentItems = this.itemsSignal();
      const index = currentItems.findIndex((item) => item.id === id);
      if (index === -1) {
        return throwError(
          () => new TodoApiError(createTodoNotFoundErrorResponse(id, instance))
        );
      }

      const existing = currentItems[index];
      const nextCategoryId =
        request.categoryId !== undefined ? request.categoryId : existing.categoryId;
      const nextCategory =
        request.categoryId !== undefined
          ? request.categoryId != null
            ? (this.categoriesSignal().find((c) => c.id === request.categoryId) ?? null)
            : null
          : existing.category;
      const nextTags =
        request.tagIds !== undefined
          ? this.tagsSignal().filter((t) => request.tagIds!.includes(t.id))
          : existing.tags;

      const nextStatus: TodoStatus =
        request.status !== undefined && request.status !== null
          ? request.status
          : request.isCompleted
            ? 'done'
            : existing.status === 'done' || existing.status === undefined
              ? 'todo'
              : existing.status;
      const nextIsCompleted =
        request.status !== undefined && request.status !== null
          ? nextStatus === 'done'
          : request.isCompleted;

      const updated: TodoItemDto = {
        id: existing.id,
        title: request.title.trim(),
        description: request.description?.trim() ?? '',
        isCompleted: nextIsCompleted,
        status: nextStatus,
        createdAt: existing.createdAt,
        deadline: normalizeToUtcIsoString(request.deadline),
        priority: request.priority ?? existing.priority,
        ...(nextCategoryId !== undefined ? { categoryId: nextCategoryId } : {}),
        ...(nextCategory !== undefined ? { category: nextCategory } : {}),
        ...(nextTags !== undefined ? { tags: nextTags } : {}),
      };

      this.itemsSignal.update((items) =>
        items.map((item) => (item.id === id ? updated : item))
      );

      return of(cloneTodoDto(updated));
    });
  }

  updateTodoCompletion(
    id: number,
    request: UpdateTodoCompletionRequest
  ): Observable<TodoItemDto> {
    return defer(() => {
      const instance = TODO_API_ROUTES.todoCompletion(id);
      const errors = {
        ...validateTodoId(id),
        ...validateUpdateTodoCompletionRequest(request),
      };

      if (hasErrors(errors)) {
        return throwError(
          () => new TodoApiError(createValidationErrorResponse(errors, instance))
        );
      }

      const currentItems = this.itemsSignal();
      const existing = currentItems.find((item) => item.id === id);
      if (existing === undefined) {
        return throwError(
          () => new TodoApiError(createTodoNotFoundErrorResponse(id, instance))
        );
      }

      const nextStatus: TodoStatus = request.isCompleted
        ? 'done'
        : existing.status === 'done' || existing.status === undefined
          ? 'todo'
          : existing.status;

      const updated: TodoItemDto = {
        ...existing,
        isCompleted: request.isCompleted,
        status: nextStatus,
      };

      if (existing.isCompleted !== request.isCompleted) {
        this.itemsSignal.update((items) =>
          items.map((item) => (item.id === id ? updated : item))
        );
      }

      return of(cloneTodoDto(updated));
    });
  }

  updateTodoStatus(
    id: number,
    request: UpdateTodoStatusRequest
  ): Observable<TodoItemDto> {
    return defer(() => {
      const instance = TODO_API_ROUTES.todoStatus(id);
      const errors = {
        ...validateTodoId(id),
        ...(request?.status === 'todo' ||
        request?.status === 'inProgress' ||
        request?.status === 'done'
          ? {}
          : { status: ['Status must be one of: todo, inProgress, done.'] }),
      };
      if (hasErrors(errors)) {
        return throwError(
          () => new TodoApiError(createValidationErrorResponse(errors, instance))
        );
      }

      const currentItems = this.itemsSignal();
      const index = currentItems.findIndex((item) => item.id === id);
      if (index === -1) {
        return throwError(
          () => new TodoApiError(createTodoNotFoundErrorResponse(id, instance))
        );
      }

      const existing = currentItems[index];
      const updated: TodoItemDto = {
        ...existing,
        status: request.status,
        isCompleted: request.status === 'done',
      };

      this.itemsSignal.set([
        ...currentItems.slice(0, index),
        updated,
        ...currentItems.slice(index + 1),
      ]);

      return of(cloneTodoDto(updated));
    });
  }

  deleteTodo(id: number): Observable<void> {
    return defer(() => {
      const instance = TODO_API_ROUTES.todoById(id);
      const idErrors = validateTodoId(id);
      if (hasErrors(idErrors)) {
        return throwError(
          () => new TodoApiError(createValidationErrorResponse(idErrors, instance))
        );
      }

      const exists = this.itemsSignal().some((item) => item.id === id);
      if (!exists) {
        return throwError(
          () => new TodoApiError(createTodoNotFoundErrorResponse(id, instance))
        );
      }

      this.itemsSignal.update((items) => items.filter((item) => item.id !== id));
      this.subtasksSignal.update((subtasks) => subtasks.filter((s) => s.todoId !== id));
      return of(undefined);
    });
  }

  getSubtasks(todoId: number): Observable<SubtaskListResponse> {
    return defer(() => {
      const idErrors = validateTodoId(todoId);
      if (hasErrors(idErrors)) {
        return throwError(
          () =>
            new TodoApiError(
              createValidationErrorResponse(idErrors, TODO_API_ROUTES.subtasks(todoId))
            )
        );
      }

      const exists = this.itemsSignal().some((item) => item.id === todoId);
      if (!exists) {
        return throwError(
          () =>
            new TodoApiError(
              createTodoNotFoundErrorResponse(todoId, TODO_API_ROUTES.subtasks(todoId))
            )
        );
      }

      const items = this.subtasksSignal()
        .filter((s) => s.todoId === todoId)
        .map((s) => ({ ...s }));
      const totalCount = items.length;
      const completedCount = items.filter((s) => s.isCompleted).length;
      const completionPercentage =
        totalCount === 0 ? 0 : Math.round((completedCount * 100) / totalCount);

      return of({ items, totalCount, completedCount, completionPercentage });
    });
  }

  createSubtask(
    todoId: number,
    request: CreateSubtaskRequest
  ): Observable<SubtaskItemDto> {
    return defer(() => {
      const errors = validateTodoId(todoId);
      validateSubtaskTitle(request?.title, errors);
      if (hasErrors(errors)) {
        return throwError(
          () =>
            new TodoApiError(
              createValidationErrorResponse(errors, TODO_API_ROUTES.subtasks(todoId))
            )
        );
      }

      const exists = this.itemsSignal().some((item) => item.id === todoId);
      if (!exists) {
        return throwError(
          () =>
            new TodoApiError(
              createTodoNotFoundErrorResponse(todoId, TODO_API_ROUTES.subtasks(todoId))
            )
        );
      }

      const created: SubtaskItemDto = {
        id: this.nextSubtaskId++,
        todoId,
        title: request.title.trim(),
        isCompleted: false,
      };
      this.subtasksSignal.update((subtasks) => [...subtasks, created]);
      return of({ ...created });
    });
  }

  updateSubtask(
    todoId: number,
    subtaskId: number,
    request: UpdateSubtaskRequest
  ): Observable<SubtaskItemDto> {
    return defer(() => {
      const instance = TODO_API_ROUTES.subtaskById(todoId, subtaskId);
      const errors = {
        ...validateTodoId(todoId),
        ...validateTodoId(subtaskId),
      };
      validateSubtaskTitle(request?.title, errors);
      if (typeof request?.isCompleted !== 'boolean') {
        errors['isCompleted'] = ['IsCompleted is required.'];
      }
      if (hasErrors(errors)) {
        return throwError(
          () => new TodoApiError(createValidationErrorResponse(errors, instance))
        );
      }

      const todoExists = this.itemsSignal().some((item) => item.id === todoId);
      if (!todoExists) {
        return throwError(
          () => new TodoApiError(createTodoNotFoundErrorResponse(todoId, instance))
        );
      }

      const current = this.subtasksSignal();
      const index = current.findIndex(
        (s) => s.id === subtaskId && s.todoId === todoId
      );
      if (index === -1) {
        return throwError(
          () =>
            new TodoApiError(
              createSubtaskNotFoundErrorResponse(todoId, subtaskId, instance)
            )
        );
      }

      const updated: SubtaskItemDto = {
        ...current[index],
        title: request.title.trim(),
        isCompleted: request.isCompleted,
      };
      this.subtasksSignal.update((subtasks) =>
        subtasks.map((s, i) => (i === index ? updated : s))
      );
      return of({ ...updated });
    });
  }

  updateSubtaskCompletion(
    todoId: number,
    subtaskId: number,
    request: UpdateSubtaskCompletionRequest
  ): Observable<SubtaskItemDto> {
    return defer(() => {
      const instance = TODO_API_ROUTES.subtaskCompletion(todoId, subtaskId);
      const errors = {
        ...validateTodoId(todoId),
        ...validateTodoId(subtaskId),
      };
      if (typeof request?.isCompleted !== 'boolean') {
        errors['isCompleted'] = ['IsCompleted is required.'];
      }
      if (hasErrors(errors)) {
        return throwError(
          () => new TodoApiError(createValidationErrorResponse(errors, instance))
        );
      }

      const todoExists = this.itemsSignal().some((item) => item.id === todoId);
      if (!todoExists) {
        return throwError(
          () => new TodoApiError(createTodoNotFoundErrorResponse(todoId, instance))
        );
      }

      const current = this.subtasksSignal();
      const index = current.findIndex(
        (s) => s.id === subtaskId && s.todoId === todoId
      );
      if (index === -1) {
        return throwError(
          () =>
            new TodoApiError(
              createSubtaskNotFoundErrorResponse(todoId, subtaskId, instance)
            )
        );
      }

      const updated: SubtaskItemDto = {
        ...current[index],
        isCompleted: request.isCompleted,
      };
      this.subtasksSignal.update((subtasks) =>
        subtasks.map((s, i) => (i === index ? updated : s))
      );
      return of({ ...updated });
    });
  }

  deleteSubtask(todoId: number, subtaskId: number): Observable<void> {
    return defer(() => {
      const instance = TODO_API_ROUTES.subtaskById(todoId, subtaskId);
      const errors = {
        ...validateTodoId(todoId),
        ...validateTodoId(subtaskId),
      };
      if (hasErrors(errors)) {
        return throwError(
          () => new TodoApiError(createValidationErrorResponse(errors, instance))
        );
      }

      const todoExists = this.itemsSignal().some((item) => item.id === todoId);
      if (!todoExists) {
        return throwError(
          () => new TodoApiError(createTodoNotFoundErrorResponse(todoId, instance))
        );
      }

      const exists = this.subtasksSignal().some(
        (s) => s.id === subtaskId && s.todoId === todoId
      );
      if (!exists) {
        return throwError(
          () =>
            new TodoApiError(
              createSubtaskNotFoundErrorResponse(todoId, subtaskId, instance)
            )
        );
      }

      this.subtasksSignal.update((subtasks) =>
        subtasks.filter((s) => !(s.id === subtaskId && s.todoId === todoId))
      );
      return of(undefined);
    });
  }

  getStatistics(): Observable<TodoStatisticsDto> {
    return defer(() => {
      const nowUtc = this.clock();
      const items = this.itemsSignal();
      const totalCount = items.length;
      let completedCount = 0;
      let overdueCount = 0;
      let dueTodayCount = 0;
      let upcomingCount = 0;
      let noDeadlineCount = 0;

      for (const item of items) {
        if (item.isCompleted) {
          completedCount++;
        }

        switch (computeTodoDeadlineStatus(item.deadline, item.isCompleted, nowUtc)) {
          case 'none':
            noDeadlineCount++;
            break;
          case 'overdue':
            overdueCount++;
            break;
          case 'dueToday':
            dueTodayCount++;
            break;
          case 'upcoming':
            upcomingCount++;
            break;
          case 'completed':
            break;
        }
      }

      const activeCount = totalCount - completedCount;
      const completionRate = computeTodoCompletionRate(completedCount, totalCount);

      return of({
        totalCount,
        completedCount,
        activeCount,
        overdueCount,
        dueTodayCount,
        upcomingCount,
        noDeadlineCount,
        completionRate,
        computedAtUtc: nowUtc.toISOString(),
      });
    });
  }
}

function cloneTodoDto(dto: TodoItemDto): TodoItemDto {
  return {
    ...dto,
    ...(dto.category !== undefined
      ? { category: dto.category ? { ...dto.category } : null }
      : {}),
    ...(dto.tags !== undefined ? { tags: dto.tags.map((t) => ({ ...t })) } : {}),
  };
}

function hasErrors(errors: Record<string, string[]>): boolean {
  return Object.keys(errors).length > 0;
}

function validateSubtaskTitle(
  title: unknown,
  errors: Record<string, string[]>
): void {
  if (typeof title !== 'string' || title.trim().length === 0) {
    errors['title'] = ['Title is required.'];
    return;
  }

  if (title.trim().length > TODO_VALIDATION_LIMITS.titleMaxLength) {
    errors['title'] = [
      `Title must be ${TODO_VALIDATION_LIMITS.titleMaxLength} characters or fewer.`,
    ];
  }
}

function createSubtaskNotFoundErrorResponse(
  todoId: number,
  subtaskId: number,
  instance: string
): ApiErrorResponse {
  return {
    type: API_ERROR_TYPES.notFound,
    title: 'Subtask not found',
    status: 404,
    detail: `Subtask ${subtaskId} for todo ${todoId} was not found.`,
    instance,
    errorCode: API_ERROR_CODES.subtaskNotFound,
  };
}

const PRIORITY_RANK: Record<TodoPriority, number> = {
  low: 0,
  medium: 1,
  high: 2,
};

function compareTodos(
  a: TodoItemDto,
  b: TodoItemDto,
  sortBy: TodoSortField,
  sortDirection: 'asc' | 'desc'
): number {
  const directionFactor = sortDirection === 'asc' ? 1 : -1;
  let primary = 0;

  switch (sortBy) {
    case 'createdAt':
      primary = (Date.parse(a.createdAt) - Date.parse(b.createdAt)) * directionFactor;
      break;
    case 'deadline':
      if (a.deadline === null && b.deadline === null) {
        primary = 0;
      } else if (a.deadline === null) {
        return 1;
      } else if (b.deadline === null) {
        return -1;
      } else {
        primary = (Date.parse(a.deadline) - Date.parse(b.deadline)) * directionFactor;
      }
      break;
    case 'title': {
      const aLower = a.title.toLowerCase();
      const bLower = b.title.toLowerCase();
      if (aLower < bLower) {
        primary = -1 * directionFactor;
      } else if (aLower > bLower) {
        primary = 1 * directionFactor;
      } else if (a.title < b.title) {
        primary = -1 * directionFactor;
      } else if (a.title > b.title) {
        primary = 1 * directionFactor;
      }
      break;
    }
    case 'isCompleted':
      primary = (Number(a.isCompleted) - Number(b.isCompleted)) * directionFactor;
      break;
    case 'priority':
      primary = (PRIORITY_RANK[a.priority] - PRIORITY_RANK[b.priority]) * directionFactor;
      break;
  }

  if (primary !== 0) {
    return primary;
  }

  const createdTie = Date.parse(b.createdAt) - Date.parse(a.createdAt);
  if (createdTie !== 0) {
    return createdTie;
  }

  return b.id - a.id;
}
