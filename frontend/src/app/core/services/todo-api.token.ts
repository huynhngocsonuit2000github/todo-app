import { InjectionToken, inject } from '@angular/core';

import { environment } from '../../../environments/environment';
import type { TodoApiService } from '../models/todo.models';
import { TodoHttpService } from './todo-http.service';
import { TodoMockService } from './todo-mock.service';

/**
 * Injection token for the Todo data-access service.
 * Uses TodoHttpService when useMockApi is false, or TodoMockService when useMockApi is true.
 */
export const TODO_API_SERVICE = new InjectionToken<TodoApiService>(
  'TODO_API_SERVICE',
  {
    providedIn: 'root',
    factory: () =>
      environment.useMockApi ? inject(TodoMockService) : inject(TodoHttpService),
  }
);
