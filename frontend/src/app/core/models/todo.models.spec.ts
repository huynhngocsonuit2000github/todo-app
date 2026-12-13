import {
  API_ERROR_CODES,
  API_ERROR_TYPES,
  DEFAULT_TODO_QUERY,
  TODO_VALIDATION_LIMITS,
  TodoApiError,
  TodoItemDto,
  computeTodoCompletionRate,
  computeTodoDeadlineStatus,
  createTodoNotFoundErrorResponse,
  createValidationErrorResponse,
  isApiValidationErrorResponse,
  mapTodoDtoToModel,
  mapTodoModelToDto,
  normalizeToUtcIsoString,
  normalizeTodoQuery,
  parseIso8601Utc,
  toCreateTodoRequest,
  toUpdateTodoRequest,
  validateCreateTodoRequest,
  validateTodoId,
  validateTodoQueryParameters,
  validateUpdateTodoCompletionRequest,
  validateUpdateTodoRequest,
} from './todo.models';

describe('todo.models', () => {
  const referenceNowUtc = new Date('2026-12-13T10:00:00.000Z');

  describe('parseIso8601Utc & normalizeToUtcIsoString', () => {
    it('parses UTC Z and explicit timezone offset timestamps into UTC Dates', () => {
      expect(parseIso8601Utc('2026-12-20T18:30:00Z')?.toISOString()).toBe(
        '2026-12-20T18:30:00.000Z'
      );
      expect(parseIso8601Utc('2026-12-20T18:30:00.25z')?.toISOString()).toBe(
        '2026-12-20T18:30:00.250Z'
      );
      expect(parseIso8601Utc('2026-12-20T20:30:00+02:00')?.toISOString()).toBe(
        '2026-12-20T18:30:00.000Z'
      );
      expect(parseIso8601Utc('2026-12-20T13:30:00-05:00')?.toISOString()).toBe(
        '2026-12-20T18:30:00.000Z'
      );
    });

    it('rejects timezone-naive, malformed, and invalid calendar timestamps', () => {
      const invalidInputs = [
        null,
        undefined,
        '',
        '   ',
        '2026-12-20',
        '2026-12-20T18:30:00',
        '2026-02-30T18:30:00Z',
        '2026-12-20T18:30:00+25:00',
        ' 2026-12-20T18:30:00Z ',
      ];

      for (const raw of invalidInputs) {
        expect(parseIso8601Utc(raw)).toBeNull();
      }
    });

    it('normalizes Date and ISO string inputs to canonical UTC ISO strings', () => {
      const date = new Date('2026-12-20T18:30:00.000Z');
      expect(normalizeToUtcIsoString(date)).toBe('2026-12-20T18:30:00.000Z');
      expect(normalizeToUtcIsoString('2026-12-20T20:30:00+02:00')).toBe(
        '2026-12-20T18:30:00.000Z'
      );
      expect(normalizeToUtcIsoString(null)).toBeNull();
      expect(normalizeToUtcIsoString(undefined)).toBeNull();
      expect(normalizeToUtcIsoString(new Date('invalid'))).toBeNull();
    });
  });

  describe('DTO mapping & form serialization', () => {
    it('maps TodoItemDto to TodoItem and back symmetrically', () => {
      const dto: TodoItemDto = {
        id: 7,
        title: 'Verify contracts',
        description: 'Ensure DTO fields align.',
        isCompleted: false,
        status: 'todo',
        createdAt: '2026-12-10T08:00:00.000Z',
        deadline: '2026-12-13T23:59:59.000Z',
        priority: 'high',
      };

      const model = mapTodoDtoToModel(dto, referenceNowUtc);

      expect(model.id).toBe(7);
      expect(model.title).toBe('Verify contracts');
      expect(model.description).toBe('Ensure DTO fields align.');
      expect(model.isCompleted).toBeFalse();
      expect(model.status).toBe('todo');
      expect(model.createdAt).toBeInstanceOf(Date);
      expect(model.deadline).toBeInstanceOf(Date);
      expect(model.deadlineStatus).toBe('dueToday');
      expect(model.priority).toBe('high');

      const roundTripped = mapTodoModelToDto(model);
      expect(roundTripped).toEqual(dto);
    });

    it('defaults omitted status in TodoItemDto based on isCompleted', () => {
      const incompleteDto: TodoItemDto = {
        id: 8,
        title: 'Incomplete legacy item',
        description: '',
        isCompleted: false,
        createdAt: '2026-12-10T08:00:00.000Z',
        deadline: null,
        priority: 'medium',
      };
      const completedDto: TodoItemDto = {
        ...incompleteDto,
        id: 9,
        isCompleted: true,
      };

      expect(mapTodoDtoToModel(incompleteDto, referenceNowUtc).status).toBe('todo');
      expect(mapTodoDtoToModel(completedDto, referenceNowUtc).status).toBe('done');
    });

    it('computes deadlineStatus accurately across completed, overdue, dueToday, upcoming, and none', () => {
      expect(computeTodoDeadlineStatus(null, false, referenceNowUtc)).toBe('none');
      expect(computeTodoDeadlineStatus(null, true, referenceNowUtc)).toBe('none');
      expect(
        computeTodoDeadlineStatus('2026-12-13T09:59:59Z', true, referenceNowUtc)
      ).toBe('completed');
      expect(
        computeTodoDeadlineStatus('2026-12-13T09:59:59Z', false, referenceNowUtc)
      ).toBe('overdue');
      expect(
        computeTodoDeadlineStatus('2026-12-13T10:00:00Z', false, referenceNowUtc)
      ).toBe('dueToday');
      expect(
        computeTodoDeadlineStatus('2026-12-14T00:00:00Z', false, referenceNowUtc)
      ).toBe('upcoming');
    });

    it('serializes TodoFormValue to CreateTodoRequest and UpdateTodoRequest', () => {
      const deadline = new Date('2026-12-20T18:00:00.000Z');
      expect(
        toCreateTodoRequest({
          title: '  New Task  ',
          description: '  Details  ',
          deadline,
          priority: 'high',
        })
      ).toEqual({
        title: 'New Task',
        description: 'Details',
        deadline: '2026-12-20T18:00:00.000Z',
        priority: 'high',
      });

      expect(
        toUpdateTodoRequest({
          title: '  Edited Task  ',
          description: '  ',
          isCompleted: true,
          deadline: null,
        })
      ).toEqual({
        title: 'Edited Task',
        description: '',
        isCompleted: true,
        deadline: null,
        priority: 'medium',
      });
    });
  });

  describe('computeTodoCompletionRate', () => {
    it('calculates rounded completion percentages matching backend rules', () => {
      expect(computeTodoCompletionRate(0, 0)).toBe(0);
      expect(computeTodoCompletionRate(0, 5)).toBe(0);
      expect(computeTodoCompletionRate(1, 3)).toBe(33.33);
      expect(computeTodoCompletionRate(2, 3)).toBe(66.67);
      expect(computeTodoCompletionRate(5, 5)).toBe(100);
    });

    it('throws RangeError on negative counts or completed > total', () => {
      expect(() => computeTodoCompletionRate(-1, 5)).toThrowError(RangeError);
      expect(() => computeTodoCompletionRate(0, -1)).toThrowError(RangeError);
      expect(() => computeTodoCompletionRate(6, 5)).toThrowError(RangeError);
    });
  });

  describe('validation helpers & RFC 7807 error wrappers', () => {
    it('normalizes query parameters with backend defaults', () => {
      expect(normalizeTodoQuery()).toEqual(DEFAULT_TODO_QUERY);
      expect(
        normalizeTodoQuery({
          search: '  contracts  ',
          status: 'active',
          priority: 'high',
          deadlineFrom: '2026-12-20T20:00:00+02:00',
        })
      ).toEqual({
        search: 'contracts',
        status: 'active',
        priority: 'high',
        deadline: 'all',
        deadlineFrom: '2026-12-20T18:00:00.000Z',
        deadlineTo: null,
        sortBy: 'createdAt',
        sortDirection: 'desc',
      });
    });

    it('validates todo ids, requests, and query parameters', () => {
      expect(validateTodoId(0)['id']).toBeDefined();
      expect(validateTodoId(-5)['id']).toBeDefined();
      expect(validateTodoId(1.5)['id']).toBeDefined();
      expect(validateTodoId(1)).toEqual({});

      const createErrors = validateCreateTodoRequest({
        title: '   ',
        description: 'd'.repeat(TODO_VALIDATION_LIMITS.descriptionMaxLength + 1),
        deadline: '2026-12-20T18:00:00',
        priority: 'urgent' as unknown as 'medium',
      });
      expect(createErrors['title']).toBeDefined();
      expect(createErrors['description']).toBeDefined();
      expect(createErrors['deadline']).toBeDefined();
      expect(createErrors['priority']).toBeDefined();

      const updateErrors = validateUpdateTodoRequest({
        title: 't'.repeat(TODO_VALIDATION_LIMITS.titleMaxLength + 1),
        description: null,
        isCompleted: undefined as unknown as boolean,
      });
      expect(updateErrors['title']).toBeDefined();
      expect(updateErrors['isCompleted']).toBeDefined();

      const completionErrors = validateUpdateTodoCompletionRequest({
        isCompleted: null as unknown as boolean,
      });
      expect(completionErrors['isCompleted']).toBeDefined();

      const queryErrors = validateTodoQueryParameters({
        search: 's'.repeat(TODO_VALIDATION_LIMITS.searchMaxLength + 1),
        priority: 'urgent' as unknown as 'high',
        deadlineFrom: '2026-12-21T00:00:00Z',
        deadlineTo: '2026-12-20T23:59:59Z',
      });
      expect(queryErrors['search']).toBeDefined();
      expect(queryErrors['priority']).toBeDefined();
      expect(queryErrors['deadlineFrom']).toBeDefined();
      expect(queryErrors['deadlineTo']).toBeDefined();
    });

    it('builds typed TodoApiError instances from RFC 7807 payloads', () => {
      const validationPayload = createValidationErrorResponse(
        { title: ['Title is required.'] },
        '/api/todos'
      );
      expect(isApiValidationErrorResponse(validationPayload)).toBeTrue();

      const validationError = new TodoApiError(validationPayload);
      expect(validationError.status).toBe(400);
      expect(validationError.errorCode).toBe(API_ERROR_CODES.validationError);
      expect(validationError.errorResponse.type).toBe(
        API_ERROR_TYPES.validationFailed
      );
      expect(validationError.validationErrors?.['title']).toEqual([
        'Title is required.',
      ]);

      const notFoundPayload = createTodoNotFoundErrorResponse(42);
      expect(isApiValidationErrorResponse(notFoundPayload)).toBeFalse();

      const notFoundError = new TodoApiError(notFoundPayload);
      expect(notFoundError.status).toBe(404);
      expect(notFoundError.errorCode).toBe(API_ERROR_CODES.todoNotFound);
      expect(notFoundError.validationErrors).toBeNull();
    });
  });
});
