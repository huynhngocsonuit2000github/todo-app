import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, throwError } from 'rxjs';

import { environment } from '../../../environments/environment';
import {
  API_ERROR_CODES,
  API_ERROR_TYPES,
  ApiErrorResponse,
  ApiValidationErrorResponse,
  CategoryDto,
  CreateCategoryRequest,
  CreateSubtaskRequest,
  CreateTagRequest,
  CreateTodoRequest,
  HealthStatusResponse,
  SubtaskItemDto,
  SubtaskListResponse,
  TODO_API_ROUTES,
  TagDto,
  TodoApiError,
  TodoApiService,
  TodoItemDto,
  TodoListResponse,
  TodoQueryParameters,
  TodoStatisticsDto,
  UpdateCategoryRequest,
  UpdateSubtaskCompletionRequest,
  UpdateSubtaskRequest,
  UpdateTagRequest,
  UpdateTodoCompletionRequest,
  UpdateTodoRequest,
  UpdateTodoStatusRequest,
} from '../models/todo.models';

/**
 * HTTP implementation of TodoApiService communicating with the ASP.NET Core Web API.
 */
@Injectable({
  providedIn: 'root',
})
export class TodoHttpService implements TodoApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl.replace(/\/+$/, '');

  getHealth(): Observable<HealthStatusResponse> {
    return this.http
      .get<HealthStatusResponse>(this.buildUrl(TODO_API_ROUTES.health))
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  listTodos(query?: TodoQueryParameters): Observable<TodoListResponse> {
    const params = this.buildQueryParams(query);
    return this.http
      .get<TodoListResponse>(this.buildUrl(TODO_API_ROUTES.todos), { params })
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  getTodoById(id: number): Observable<TodoItemDto> {
    return this.http
      .get<TodoItemDto>(this.buildUrl(TODO_API_ROUTES.todoById(id)))
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  createTodo(request: CreateTodoRequest): Observable<TodoItemDto> {
    return this.http
      .post<TodoItemDto>(this.buildUrl(TODO_API_ROUTES.todos), request)
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  updateTodo(id: number, request: UpdateTodoRequest): Observable<TodoItemDto> {
    return this.http
      .put<TodoItemDto>(this.buildUrl(TODO_API_ROUTES.todoById(id)), request)
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  updateTodoCompletion(
    id: number,
    request: UpdateTodoCompletionRequest
  ): Observable<TodoItemDto> {
    return this.http
      .patch<TodoItemDto>(
        this.buildUrl(TODO_API_ROUTES.todoCompletion(id)),
        request
      )
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  updateTodoStatus(
    id: number,
    request: UpdateTodoStatusRequest
  ): Observable<TodoItemDto> {
    return this.http
      .patch<TodoItemDto>(
        this.buildUrl(TODO_API_ROUTES.todoStatus(id)),
        request
      )
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  deleteTodo(id: number): Observable<void> {
    return this.http
      .delete<void>(this.buildUrl(TODO_API_ROUTES.todoById(id)))
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  getStatistics(): Observable<TodoStatisticsDto> {
    return this.http
      .get<TodoStatisticsDto>(this.buildUrl(TODO_API_ROUTES.statistics))
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  listCategories(): Observable<CategoryDto[]> {
    return this.http
      .get<CategoryDto[]>(this.buildUrl(TODO_API_ROUTES.categories))
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  createCategory(request: CreateCategoryRequest): Observable<CategoryDto> {
    return this.http
      .post<CategoryDto>(this.buildUrl(TODO_API_ROUTES.categories), request)
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  updateCategory(id: number, request: UpdateCategoryRequest): Observable<CategoryDto> {
    return this.http
      .put<CategoryDto>(this.buildUrl(TODO_API_ROUTES.categoryById(id)), request)
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  deleteCategory(id: number): Observable<void> {
    return this.http
      .delete<void>(this.buildUrl(TODO_API_ROUTES.categoryById(id)))
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  listTags(): Observable<TagDto[]> {
    return this.http
      .get<TagDto[]>(this.buildUrl(TODO_API_ROUTES.tags))
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  createTag(request: CreateTagRequest): Observable<TagDto> {
    return this.http
      .post<TagDto>(this.buildUrl(TODO_API_ROUTES.tags), request)
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  updateTag(id: number, request: UpdateTagRequest): Observable<TagDto> {
    return this.http
      .put<TagDto>(this.buildUrl(TODO_API_ROUTES.tagById(id)), request)
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  deleteTag(id: number): Observable<void> {
    return this.http
      .delete<void>(this.buildUrl(TODO_API_ROUTES.tagById(id)))
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  getSubtasks(todoId: number): Observable<SubtaskListResponse> {
    return this.http
      .get<SubtaskListResponse>(this.buildUrl(TODO_API_ROUTES.subtasks(todoId)))
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  createSubtask(
    todoId: number,
    request: CreateSubtaskRequest
  ): Observable<SubtaskItemDto> {
    return this.http
      .post<SubtaskItemDto>(
        this.buildUrl(TODO_API_ROUTES.subtasks(todoId)),
        request
      )
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  updateSubtask(
    todoId: number,
    subtaskId: number,
    request: UpdateSubtaskRequest
  ): Observable<SubtaskItemDto> {
    return this.http
      .put<SubtaskItemDto>(
        this.buildUrl(TODO_API_ROUTES.subtaskById(todoId, subtaskId)),
        request
      )
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  updateSubtaskCompletion(
    todoId: number,
    subtaskId: number,
    request: UpdateSubtaskCompletionRequest
  ): Observable<SubtaskItemDto> {
    return this.http
      .patch<SubtaskItemDto>(
        this.buildUrl(TODO_API_ROUTES.subtaskCompletion(todoId, subtaskId)),
        request
      )
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  deleteSubtask(todoId: number, subtaskId: number): Observable<void> {
    return this.http
      .delete<void>(this.buildUrl(TODO_API_ROUTES.subtaskById(todoId, subtaskId)))
      .pipe(catchError((error: unknown) => this.handleError(error)));
  }

  private buildUrl(route: string): string {
    return `${this.baseUrl}${route}`;
  }

  private buildQueryParams(query?: TodoQueryParameters): HttpParams {
    let params = new HttpParams();
    if (!query) {
      return params;
    }

    const entries: Array<[keyof TodoQueryParameters, string | undefined]> = [
      ['search', query.search],
      ['status', query.status],
      ['priority', query.priority],
      ['deadline', query.deadline],
      ['deadlineFrom', query.deadlineFrom],
      ['deadlineTo', query.deadlineTo],
      ['sortBy', query.sortBy],
      ['sortDirection', query.sortDirection],
      ['categoryId', query.categoryId != null ? String(query.categoryId) : undefined],
      ['tagId', query.tagId != null ? String(query.tagId) : undefined],
    ];

    for (const [key, value] of entries) {
      if (value !== undefined && value !== '') {
        params = params.set(key, value);
      }
    }

    return params;
  }

  private handleError(error: unknown): Observable<never> {
    if (error instanceof TodoApiError) {
      return throwError(() => error);
    }

    if (error instanceof HttpErrorResponse) {
      return throwError(() => new TodoApiError(this.extractErrorResponse(error)));
    }

    return throwError(
      () =>
        new TodoApiError({
          type: API_ERROR_TYPES.internalServerError,
          title: 'Unexpected error',
          status: 500,
          detail:
            error instanceof Error
              ? error.message
              : 'An unexpected error occurred.',
          errorCode: API_ERROR_CODES.internalServerError,
        })
    );
  }

  private extractErrorResponse(
    error: HttpErrorResponse
  ): ApiErrorResponse | ApiValidationErrorResponse {
    const payload = error.error;
    if (
      typeof payload === 'object' &&
      payload !== null &&
      'title' in payload &&
      'status' in payload &&
      typeof payload.title === 'string' &&
      typeof payload.status === 'number'
    ) {
      return payload as ApiErrorResponse | ApiValidationErrorResponse;
    }

    return {
      type: API_ERROR_TYPES.internalServerError,
      title: error.statusText || 'Request failed',
      status: error.status || 500,
      detail: error.message || 'Unable to complete the request.',
      errorCode: API_ERROR_CODES.internalServerError,
    };
  }
}
