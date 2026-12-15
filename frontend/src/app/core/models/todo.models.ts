import { HttpErrorResponse } from '@angular/common/http';
import type { Observable } from 'rxjs';

import {
  API_ERROR_CODES,
  API_ERROR_TYPES,
  TODO_API_ROUTES,
  TODO_VALIDATION_LIMITS,
  computeTodoDeadlineStatus,
} from '../contracts/todo-contracts';
import type {
  AccountProfileDto,
  ApiErrorCode,
  ApiErrorResponse,
  ApiValidationErrorResponse,
  AuthSessionResponse,
  AuthUserDto,
  CategoryDto,
  ChangePasswordRequest,
  ChangePasswordResponse,
  CreateCategoryRequest,
  CreateSubtaskRequest,
  CreateTagRequest,
  CreateTodoRequest,
  HealthStatusResponse,
  IsoUtcDateTimeString,
  LoginRequest,
  RegisterRequest,
  SortDirection,
  SubtaskItemDto,
  SubtaskListResponse,
  TagDto,
  TodoCompletionFilter,
  TodoDeadlineFilter,
  TodoDeadlineStatus,
  TodoItemDto,
  TodoListResponse,
  TodoPriority,
  TodoPriorityFilter,
  TodoQueryParameters,
  TodoSortField,
  TodoStatisticsDto,
  TodoStatus,
  UpdateCategoryRequest,
  UpdateProfileRequest,
  UpdateSubtaskCompletionRequest,
  UpdateSubtaskRequest,
  UpdateTagRequest,
  UpdateTodoCompletionRequest,
  UpdateTodoRequest,
  UpdateTodoStatusRequest,
} from '../contracts/todo-contracts';

export {
  API_ERROR_CODES,
  API_ERROR_TYPES,
  TODO_API_ROUTES,
  TODO_VALIDATION_LIMITS,
  computeTodoDeadlineStatus,
};

export type {
  AccountProfileDto,
  ApiErrorCode,
  ApiErrorResponse,
  ApiValidationErrorResponse,
  AuthSessionResponse,
  AuthUserDto,
  CategoryDto,
  ChangePasswordRequest,
  ChangePasswordResponse,
  CreateCategoryRequest,
  CreateSubtaskRequest,
  CreateTagRequest,
  CreateTodoRequest,
  HealthStatusResponse,
  IsoUtcDateTimeString,
  LoginRequest,
  RegisterRequest,
  SortDirection,
  SubtaskItemDto,
  SubtaskListResponse,
  TagDto,
  TodoCompletionFilter,
  TodoDeadlineFilter,
  TodoDeadlineStatus,
  TodoItemDto,
  TodoListResponse,
  TodoPriority,
  TodoPriorityFilter,
  TodoQueryParameters,
  TodoSortField,
  TodoStatisticsDto,
  TodoStatus,
  UpdateCategoryRequest,
  UpdateProfileRequest,
  UpdateSubtaskCompletionRequest,
  UpdateSubtaskRequest,
  UpdateTagRequest,
  UpdateTodoCompletionRequest,
  UpdateTodoRequest,
  UpdateTodoStatusRequest,
};

/**
 * Frontend domain model for a Todo item with parsed UTC Date instances
 * and derived deadline status.
 */
export interface TodoItem {
  readonly id: number;
  readonly title: string;
  readonly description: string;
  readonly isCompleted: boolean;
  readonly createdAt: Date;
  readonly deadline: Date | null;
  readonly deadlineStatus: TodoDeadlineStatus;
  readonly priority: TodoPriority;
  readonly status: TodoStatus;
  readonly categoryId?: number | null;
  readonly category?: CategoryDto | null;
  readonly tags?: readonly TagDto[];
}

/**
 * Editable form payload used by UI components before serializing to REST requests.
 */
export interface TodoFormValue {
  title: string;
  description: string;
  deadline: Date | IsoUtcDateTimeString | null;
  priority?: TodoPriority;
  isCompleted?: boolean;
  categoryId?: number | null;
  tagIds?: number[];
}

/**
 * Normalized query parameters matching backend GET /api/todos defaults.
 */
export interface NormalizedTodoQuery {
  readonly search: string;
  readonly status: TodoCompletionFilter;
  readonly priority: TodoPriorityFilter;
  readonly deadline: TodoDeadlineFilter;
  readonly deadlineFrom: IsoUtcDateTimeString | null;
  readonly deadlineTo: IsoUtcDateTimeString | null;
  readonly sortBy: TodoSortField;
  readonly sortDirection: SortDirection;
  readonly categoryId?: number | null;
  readonly tagId?: number | null;
}

export const DEFAULT_TODO_QUERY: NormalizedTodoQuery = {
  search: '',
  status: 'all',
  priority: 'all',
  deadline: 'all',
  deadlineFrom: null,
  deadlineTo: null,
  sortBy: 'createdAt',
  sortDirection: 'desc',
} as const;

export const TODO_COMPLETION_FILTERS: readonly TodoCompletionFilter[] = [
  'all',
  'active',
  'completed',
] as const;

export const TODO_PRIORITIES: readonly TodoPriority[] = [
  'low',
  'medium',
  'high',
] as const;

export const TODO_PRIORITY_FILTERS: readonly TodoPriorityFilter[] = [
  'all',
  'low',
  'medium',
  'high',
] as const;

export const TODO_DEADLINE_FILTERS: readonly TodoDeadlineFilter[] = [
  'all',
  'overdue',
  'dueToday',
  'upcoming',
  'hasDeadline',
  'none',
] as const;

export const TODO_SORT_FIELDS: readonly TodoSortField[] = [
  'createdAt',
  'deadline',
  'title',
  'isCompleted',
  'priority',
] as const;

export const SORT_DIRECTIONS: readonly SortDirection[] = ['asc', 'desc'] as const;

export const MAX_INT32 = 2_147_483_647;

export const INVALID_TIMESTAMP_MESSAGE =
  "Timestamp must be an ISO-8601 string with UTC 'Z' or an explicit timezone offset (e.g., '2026-12-20T18:30:00Z').";

const ISO_8601_WITH_TIMEZONE_REGEX =
  /^(\d{4})-(\d{2})-(\d{2})[Tt](\d{2}):(\d{2}):(\d{2})(?:\.(\d{1,7}))?([Zz]|([+-])(\d{2}):(\d{2}))$/;

/**
 * Shared contract implemented by both the typed mock service and future HTTP API client.
 */
export interface TodoApiService {
  getHealth(): Observable<HealthStatusResponse>;
  listTodos(query?: TodoQueryParameters): Observable<TodoListResponse>;
  getTodoById(id: number): Observable<TodoItemDto>;
  createTodo(request: CreateTodoRequest): Observable<TodoItemDto>;
  updateTodo(id: number, request: UpdateTodoRequest): Observable<TodoItemDto>;
  updateTodoCompletion(
    id: number,
    request: UpdateTodoCompletionRequest
  ): Observable<TodoItemDto>;
  updateTodoStatus(
    id: number,
    request: UpdateTodoStatusRequest
  ): Observable<TodoItemDto>;
  deleteTodo(id: number): Observable<void>;
  getStatistics(): Observable<TodoStatisticsDto>;
  listCategories(): Observable<CategoryDto[]>;
  createCategory(request: CreateCategoryRequest): Observable<CategoryDto>;
  updateCategory(id: number, request: UpdateCategoryRequest): Observable<CategoryDto>;
  deleteCategory(id: number): Observable<void>;
  listTags(): Observable<TagDto[]>;
  createTag(request: CreateTagRequest): Observable<TagDto>;
  updateTag(id: number, request: UpdateTagRequest): Observable<TagDto>;
  deleteTag(id: number): Observable<void>;
  getSubtasks(todoId: number): Observable<SubtaskListResponse>;
  createSubtask(
    todoId: number,
    request: CreateSubtaskRequest
  ): Observable<SubtaskItemDto>;
  updateSubtask(
    todoId: number,
    subtaskId: number,
    request: UpdateSubtaskRequest
  ): Observable<SubtaskItemDto>;
  updateSubtaskCompletion(
    todoId: number,
    subtaskId: number,
    request: UpdateSubtaskCompletionRequest
  ): Observable<SubtaskItemDto>;
  deleteSubtask(todoId: number, subtaskId: number): Observable<void>;
}

/**
 * Type guard identifying RFC 7807 validation error responses with field-level errors.
 */
export function isApiValidationErrorResponse(
  error: ApiErrorResponse
): error is ApiValidationErrorResponse {
  return (
    'errors' in error &&
    typeof error.errors === 'object' &&
    error.errors !== null &&
    !Array.isArray(error.errors)
  );
}

/**
 * Typed error raised by Todo data-access services carrying an RFC 7807 error payload.
 */
export class TodoApiError extends Error {
  readonly status: number;
  readonly errorResponse: ApiErrorResponse | ApiValidationErrorResponse;

  constructor(errorResponse: ApiErrorResponse | ApiValidationErrorResponse) {
    super(errorResponse.detail ?? errorResponse.title);
    this.name = 'TodoApiError';
    this.status = errorResponse.status;
    this.errorResponse = errorResponse;
  }

  get errorCode(): string | null {
    return this.errorResponse.errorCode ?? null;
  }

  get validationErrors(): Record<string, string[]> | null {
    return isApiValidationErrorResponse(this.errorResponse)
      ? this.errorResponse.errors
      : null;
  }
}

/**
 * Converts unknown HTTP or runtime errors into a typed TodoApiError.
 */
export function toTodoApiError(
  error: unknown,
  fallbackTitle = 'Request failed'
): TodoApiError {
  if (error instanceof TodoApiError) {
    return error;
  }

  if (error instanceof HttpErrorResponse) {
    const payload = error.error;
    if (
      typeof payload === 'object' &&
      payload !== null &&
      'title' in payload &&
      'status' in payload &&
      typeof (payload as { title?: unknown }).title === 'string' &&
      typeof (payload as { status?: unknown }).status === 'number'
    ) {
      return new TodoApiError(
        payload as ApiErrorResponse | ApiValidationErrorResponse
      );
    }

    return new TodoApiError({
      type:
        error.status === 401
          ? API_ERROR_TYPES.unauthorized
          : error.status === 429
            ? API_ERROR_TYPES.rateLimitExceeded
            : API_ERROR_TYPES.internalServerError,
      title: error.statusText || fallbackTitle,
      status: error.status || 500,
      detail: error.message || 'Unable to complete the request.',
      errorCode:
        error.status === 401
          ? API_ERROR_CODES.unauthorized
          : error.status === 429
            ? API_ERROR_CODES.rateLimitExceeded
            : API_ERROR_CODES.internalServerError,
    });
  }

  return new TodoApiError({
    type: API_ERROR_TYPES.internalServerError,
    title: fallbackTitle,
    status: 500,
    detail: error instanceof Error ? error.message : 'An unexpected error occurred.',
    errorCode: API_ERROR_CODES.internalServerError,
  });
}

/**
 * Parses an ISO-8601 timestamp with 'Z' or explicit '±HH:MM' offset into a UTC Date.
 * Rejects timezone-naive strings, invalid calendar dates, and out-of-range offsets.
 */
export function parseIso8601Utc(raw: string | null | undefined): Date | null {
  if (typeof raw !== 'string') {
    return null;
  }

  const trimmed = raw.trim();
  if (trimmed.length === 0 || trimmed !== raw) {
    return null;
  }

  const match = ISO_8601_WITH_TIMEZONE_REGEX.exec(raw);
  if (match === null) {
    return null;
  }

  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  const hour = Number(match[4]);
  const minute = Number(match[5]);
  const second = Number(match[6]);
  const fractionText = match[7] ?? '';
  const tzDesignator = match[8];
  const tzSign = match[9];
  const tzHoursText = match[10];
  const tzMinutesText = match[11];

  if (month < 1 || month > 12 || day < 1 || day > 31) {
    return null;
  }

  if (hour > 23 || minute > 59 || second > 59) {
    return null;
  }

  const checkDate = new Date(Date.UTC(year, month - 1, day, hour, minute, second));
  if (
    checkDate.getUTCFullYear() !== year ||
    checkDate.getUTCMonth() !== month - 1 ||
    checkDate.getUTCDate() !== day
  ) {
    return null;
  }

  let offsetMinutes = 0;
  if (tzDesignator !== 'Z' && tzDesignator !== 'z') {
    const tzHours = Number(tzHoursText);
    const tzMinutes = Number(tzMinutesText);
    if (tzHours > 14 || tzMinutes > 59 || (tzHours === 14 && tzMinutes > 0)) {
      return null;
    }
    const totalOffset = tzHours * 60 + tzMinutes;
    offsetMinutes = tzSign === '-' ? -totalOffset : totalOffset;
  }

  const milliseconds = fractionText
    ? Number(fractionText.slice(0, 3).padEnd(3, '0'))
    : 0;

  const utcMs =
    Date.UTC(year, month - 1, day, hour, minute, second, milliseconds) -
    offsetMinutes * 60_000;

  const parsed = new Date(utcMs);
  return Number.isNaN(parsed.getTime()) ? null : parsed;
}

/**
 * Converts a Date or valid ISO-8601 string with timezone into a canonical UTC ISO string.
 */
export function normalizeToUtcIsoString(
  value: Date | IsoUtcDateTimeString | null | undefined
): IsoUtcDateTimeString | null {
  if (value === null || value === undefined) {
    return null;
  }

  if (value instanceof Date) {
    return Number.isNaN(value.getTime()) ? null : value.toISOString();
  }

  const parsed = parseIso8601Utc(value);
  return parsed === null ? null : parsed.toISOString();
}

/**
 * Converts a REST TodoItemDto into a frontend TodoItem domain model.
 */
export function mapTodoDtoToModel(
  dto: TodoItemDto,
  nowUtc: Date = new Date()
): TodoItem {
  const createdAt = parseIso8601Utc(dto.createdAt) ?? new Date(dto.createdAt);
  const deadline =
    dto.deadline === null
      ? null
      : (parseIso8601Utc(dto.deadline) ?? new Date(dto.deadline));

  return {
    id: dto.id,
    title: dto.title,
    description: dto.description,
    isCompleted: dto.isCompleted,
    createdAt,
    deadline,
    deadlineStatus: computeTodoDeadlineStatus(dto.deadline, dto.isCompleted, nowUtc),
    priority: dto.priority ?? 'medium',
    status: dto.status ?? (dto.isCompleted ? 'done' : 'todo'),
    ...(dto.categoryId !== undefined ? { categoryId: dto.categoryId } : {}),
    ...(dto.category !== undefined ? { category: dto.category } : {}),
    ...(dto.tags !== undefined ? { tags: dto.tags } : {}),
  };
}

/**
 * Converts a frontend TodoItem domain model back into a REST TodoItemDto.
 */
export function mapTodoModelToDto(item: TodoItem): TodoItemDto {
  return {
    id: item.id,
    title: item.title,
    description: item.description,
    isCompleted: item.isCompleted,
    createdAt: item.createdAt.toISOString(),
    deadline: item.deadline === null ? null : item.deadline.toISOString(),
    priority: item.priority,
    ...(item.status !== undefined ? { status: item.status } : {}),
    ...(item.categoryId !== undefined ? { categoryId: item.categoryId } : {}),
    ...(item.category !== undefined ? { category: item.category } : {}),
    ...(item.tags !== undefined ? { tags: [...item.tags] } : {}),
  };
}

/**
 * Serializes a form value into a CreateTodoRequest matching backend conventions.
 */
export function toCreateTodoRequest(
  value: Pick<
    TodoFormValue,
    'title' | 'description' | 'deadline' | 'priority' | 'categoryId' | 'tagIds'
  >
): CreateTodoRequest {
  return {
    title: value.title.trim(),
    description: value.description.trim(),
    deadline: normalizeToUtcIsoString(value.deadline),
    priority: value.priority ?? 'medium',
    ...(value.categoryId !== undefined ? { categoryId: value.categoryId } : {}),
    ...(value.tagIds !== undefined ? { tagIds: value.tagIds } : {}),
  };
}

/**
 * Serializes a form value into an UpdateTodoRequest matching backend conventions.
 */
export function toUpdateTodoRequest(
  value: TodoFormValue & { isCompleted: boolean }
): UpdateTodoRequest {
  return {
    title: value.title.trim(),
    description: value.description.trim(),
    isCompleted: value.isCompleted,
    deadline: normalizeToUtcIsoString(value.deadline),
    priority: value.priority ?? 'medium',
    ...(value.categoryId !== undefined ? { categoryId: value.categoryId } : {}),
    ...(value.tagIds !== undefined ? { tagIds: value.tagIds } : {}),
  };
}

/**
 * Computes completion percentage (0..100) rounded to 2 decimal places away from zero,
 * matching backend TodoDeadlineConventions.ComputeCompletionRate.
 */
export function computeTodoCompletionRate(
  completedCount: number,
  totalCount: number
): number {
  if (completedCount < 0 || totalCount < 0 || completedCount > totalCount) {
    throw new RangeError('Invalid todo counts for completion rate calculation.');
  }

  if (totalCount === 0) {
    return 0;
  }

  const rawPercentage = (completedCount / totalCount) * 100;
  return Math.round((rawPercentage + Number.EPSILON) * 100) / 100;
}

/**
 * Normalizes optional query parameters using backend defaults.
 */
export function normalizeTodoQuery(
  query: TodoQueryParameters = {}
): NormalizedTodoQuery {
  return {
    search: query.search?.trim() ?? DEFAULT_TODO_QUERY.search,
    status: query.status ?? DEFAULT_TODO_QUERY.status,
    priority: query.priority ?? DEFAULT_TODO_QUERY.priority,
    deadline: query.deadline ?? DEFAULT_TODO_QUERY.deadline,
    deadlineFrom:
      query.deadlineFrom !== undefined && query.deadlineFrom !== ''
        ? normalizeToUtcIsoString(query.deadlineFrom)
        : null,
    deadlineTo:
      query.deadlineTo !== undefined && query.deadlineTo !== ''
        ? normalizeToUtcIsoString(query.deadlineTo)
        : null,
    sortBy: query.sortBy ?? DEFAULT_TODO_QUERY.sortBy,
    sortDirection: query.sortDirection ?? DEFAULT_TODO_QUERY.sortDirection,
    ...(query.categoryId !== undefined ? { categoryId: query.categoryId } : {}),
    ...(query.tagId !== undefined ? { tagId: query.tagId } : {}),
  };
}

/**
 * Validates a todo path identifier against backend positive 32-bit integer rules.
 */
export function validateTodoId(id: number): Record<string, string[]> {
  const errors: Record<string, string[]> = {};
  if (!Number.isInteger(id) || id < TODO_VALIDATION_LIMITS.minId || id > MAX_INT32) {
    errors['id'] = ['Id must be a positive integer.'];
  }
  return errors;
}

/**
 * Validates a CreateTodoRequest against backend contract limits and timestamp rules.
 */
export function validateCreateTodoRequest(
  request: CreateTodoRequest
): Record<string, string[]> {
  if (!request) {
    return { request: ['Request body is required.'] };
  }

  return validateEditableFields(
    request.title,
    request.description,
    request.deadline,
    request.priority
  );
}

/**
 * Validates an UpdateTodoRequest against backend contract limits and timestamp rules.
 */
export function validateUpdateTodoRequest(
  request: UpdateTodoRequest
): Record<string, string[]> {
  if (!request) {
    return { request: ['Request body is required.'] };
  }

  const errors = validateEditableFields(
    request.title,
    request.description,
    request.deadline,
    request.priority
  );

  if (typeof request.isCompleted !== 'boolean') {
    errors['isCompleted'] = ['IsCompleted is required.'];
  }

  return errors;
}

/**
 * Validates an UpdateTodoCompletionRequest against backend contract rules.
 */
export function validateUpdateTodoCompletionRequest(
  request: UpdateTodoCompletionRequest
): Record<string, string[]> {
  if (!request) {
    return { request: ['Request body is required.'] };
  }

  const errors: Record<string, string[]> = {};

  if (typeof request.isCompleted !== 'boolean') {
    errors['isCompleted'] = ['IsCompleted is required.'];
  }

  return errors;
}

/**
 * Validates TodoQueryParameters against backend length, enum, and UTC range rules.
 */
export function validateTodoQueryParameters(
  query: TodoQueryParameters
): Record<string, string[]> {
  const errors: Record<string, string[]> = {};

  if (
    query.search !== undefined &&
    query.search.length > TODO_VALIDATION_LIMITS.searchMaxLength
  ) {
    errors['search'] = [
      `Search query must not exceed ${TODO_VALIDATION_LIMITS.searchMaxLength} characters.`,
    ];
  }

  if (
    query.status !== undefined &&
    !TODO_COMPLETION_FILTERS.includes(query.status)
  ) {
    errors['status'] = ['Status must be one of: all, active, completed.'];
  }

  if (
    query.priority !== undefined &&
    !TODO_PRIORITY_FILTERS.includes(query.priority)
  ) {
    errors['priority'] = ['Priority must be one of: all, low, medium, high.'];
  }

  if (
    query.deadline !== undefined &&
    !TODO_DEADLINE_FILTERS.includes(query.deadline)
  ) {
    errors['deadline'] = [
      'Deadline must be one of: all, overdue, dueToday, upcoming, hasDeadline, none.',
    ];
  }

  if (query.sortBy !== undefined && !TODO_SORT_FIELDS.includes(query.sortBy)) {
    errors['sortBy'] = [
      'SortBy must be one of: createdAt, deadline, title, isCompleted, priority.',
    ];
  }

  if (
    query.sortDirection !== undefined &&
    !SORT_DIRECTIONS.includes(query.sortDirection)
  ) {
    errors['sortDirection'] = ['SortDirection must be one of: asc, desc.'];
  }

  let parsedFrom: Date | null = null;
  if (query.deadlineFrom !== undefined && query.deadlineFrom !== '') {
    parsedFrom = parseIso8601Utc(query.deadlineFrom);
    if (parsedFrom === null) {
      errors['deadlineFrom'] = [INVALID_TIMESTAMP_MESSAGE];
    }
  }

  let parsedTo: Date | null = null;
  if (query.deadlineTo !== undefined && query.deadlineTo !== '') {
    parsedTo = parseIso8601Utc(query.deadlineTo);
    if (parsedTo === null) {
      errors['deadlineTo'] = [INVALID_TIMESTAMP_MESSAGE];
    }
  }

  if (
    parsedFrom !== null &&
    parsedTo !== null &&
    parsedFrom.getTime() > parsedTo.getTime()
  ) {
    errors['deadlineFrom'] = [
      'DeadlineFrom must be less than or equal to DeadlineTo.',
    ];
    errors['deadlineTo'] = [
      'DeadlineFrom must be less than or equal to DeadlineTo.',
    ];
  }

  return errors;
}

/**
 * Builds an RFC 7807 validation error payload matching backend ApiValidationErrorResponse.
 */
export function createValidationErrorResponse(
  errors: Record<string, string[]>,
  instance: string
): ApiValidationErrorResponse {
  return {
    type: API_ERROR_TYPES.validationFailed,
    title: 'One or more validation errors occurred.',
    status: 400,
    detail: 'See the errors property for field-level validation failures.',
    instance,
    errorCode: API_ERROR_CODES.validationError,
    traceId: null,
    errors,
  };
}

/**
 * Builds an RFC 7807 not-found error payload matching backend ApiErrorResponse.TodoNotFound.
 */
export function createTodoNotFoundErrorResponse(
  id: number,
  instance: string = TODO_API_ROUTES.todoById(id)
): ApiErrorResponse {
  return {
    type: API_ERROR_TYPES.notFound,
    title: 'Todo item was not found.',
    status: 404,
    detail: `No todo item exists with id ${id}.`,
    instance,
    errorCode: API_ERROR_CODES.todoNotFound,
    traceId: null,
  };
}

function validateEditableFields(
  title: string,
  description: string | null | undefined,
  deadline: IsoUtcDateTimeString | null | undefined,
  priority: TodoPriority | null | undefined
): Record<string, string[]> {
  const errors: Record<string, string[]> = {};
  const trimmedTitle = typeof title === 'string' ? title.trim() : '';

  if (trimmedTitle.length < TODO_VALIDATION_LIMITS.titleMinLength) {
    errors['title'] = ['Title is required.'];
  } else if (trimmedTitle.length > TODO_VALIDATION_LIMITS.titleMaxLength) {
    errors['title'] = [
      `Title must be between ${TODO_VALIDATION_LIMITS.titleMinLength} and ${TODO_VALIDATION_LIMITS.titleMaxLength} characters.`,
    ];
  }

  if (description !== undefined && description !== null) {
    const trimmedDescription = description.trim();
    if (trimmedDescription.length > TODO_VALIDATION_LIMITS.descriptionMaxLength) {
      errors['description'] = [
        `Description must not exceed ${TODO_VALIDATION_LIMITS.descriptionMaxLength} characters.`,
      ];
    }
  }

  if (deadline !== undefined && deadline !== null) {
    if (parseIso8601Utc(deadline) === null) {
      errors['deadline'] = [INVALID_TIMESTAMP_MESSAGE];
    }
  }

  if (priority !== undefined && priority !== null) {
    if (!TODO_PRIORITIES.includes(priority)) {
      errors['priority'] = ['Priority must be one of: low, medium, high.'];
    }
  }

  return errors;
}
