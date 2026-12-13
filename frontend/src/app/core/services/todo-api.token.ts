import { InjectionToken, inject } from '@angular/core';

import type { TodoApiService } from '../models/todo.models';
import { TodoMockService } from './todo-mock.service';

/**
 * Injection token for the Todo data-access service.
 * Defaults to TodoMockService until switched to an HTTP client implementation.
 */
export const TODO_API_SERVICE = new InjectionToken<TodoApiService>(
  'TODO_API_SERVICE',
  {
    providedIn: 'root',
    factory: () => inject(TodoMockService),
  }
);
