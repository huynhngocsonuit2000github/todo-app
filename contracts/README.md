# TodoApp Shared API Contracts

This directory defines the canonical REST API specification shared between the ASP.NET Core Web API backend (`backend/TodoApp.Api/Contracts/`) and the Angular frontend (typed mock service and HTTP client integration).

## Contract Artifacts

| Artifact | Purpose |
| --- | --- |
| [`contracts/openapi.yaml`](openapi.yaml) | Machine-readable OpenAPI 3.0.3 specification for all approved endpoints, DTOs, query parameters, validation rules, and error payloads. |
| [`contracts/todo-api.types.ts`](todo-api.types.ts) | Framework-independent TypeScript interfaces, union types, validation constants, route helpers, and UTC deadline helpers for Angular. |
| [`backend/TodoApp.Api/Contracts/`](../backend/TodoApp.Api/Contracts/) | Strongly typed C# DTOs, query/sort enums, validation attributes, deadline helpers, error contracts, and shared `System.Text.Json` options. |

## Scope Boundaries

- **Included**: ASP.NET Core Identity authentication (`/api/auth/register`, `/api/auth/login`, `/api/auth/refresh`, `/api/auth/logout`, `/api/auth/me`), user profile & account security (`/api/account/me`, `/api/account/profile`, `/api/account/change-password`), JWT access tokens, refresh token rotation, rate limiting, Todo CRUD, categories and tags management, subtasks, priority management (`low`, `medium`, `high`), completion toggle/update, optional deadlines, search, status/priority/deadline/category/tag filtering, sorting, aggregate statistics, and health probes.
- **Explicitly Out of Scope**: External OAuth providers (Google/Microsoft), admin role management, cross-user task sharing, and reminder notifications.

---

## REST Operations

All routes are lowercase (`LowercaseUrls = true`) and serialize JSON using `camelCase` property names, `camelCase` dictionary keys, and `camelCase` enum strings (integer enum values are rejected in JSON bodies).

| Operation | Method & Path | Request Body / Query | Success Response | Error Responses |
| --- | --- | --- | --- | --- |
| Plain-text health | `GET /health` | None | `200 OK` (`text/plain`: `"Healthy"`) | — |
| Structured health | `GET /api/health` | None | `200 OK` (`HealthStatusResponse`) | — |
| List / filter todos | `GET /api/todos` | Query: `search`, `status`, `priority`, `deadline`, `deadlineFrom`, `deadlineTo`, `sortBy`, `sortDirection` | `200 OK` (`TodoListResponse`) | `400`, `500` |
| Get todo by ID | `GET /api/todos/{id}` | Path: `id` (int `>= 1`) | `200 OK` (`TodoItemDto`) | `400`, `404`, `500` |
| Create todo | `POST /api/todos` | Body: `CreateTodoRequest` | `201 Created` (`TodoItemDto` + `Location: /api/todos/{id}`) | `400`, `415`, `500` |
| Update todo | `PUT /api/todos/{id}` | Path: `id`, Body: `UpdateTodoRequest` | `200 OK` (`TodoItemDto`) | `400`, `404`, `415`, `500` |
| Update completion | `PATCH /api/todos/{id}/completion` | Path: `id`, Body: `UpdateTodoCompletionRequest` | `200 OK` (`TodoItemDto`) | `400`, `404`, `415`, `500` |
| Delete todo | `DELETE /api/todos/{id}` | Path: `id` | `204 No Content` | `400`, `404`, `500` |
| List subtasks | `GET /api/todos/{todoId}/subtasks` | Path: `todoId` (int `>= 1`) | `200 OK` (`SubtaskListResponse`) | `400`, `404`, `500` |
| Create subtask | `POST /api/todos/{todoId}/subtasks` | Path: `todoId`, Body: `CreateSubtaskRequest` | `201 Created` (`SubtaskItemDto`) | `400`, `404`, `415`, `500` |
| Update subtask | `PUT /api/todos/{todoId}/subtasks/{subtaskId}` | Path: `todoId`, `subtaskId`, Body: `UpdateSubtaskRequest` | `200 OK` (`SubtaskItemDto`) | `400`, `404`, `415`, `500` |
| Update subtask completion | `PATCH /api/todos/{todoId}/subtasks/{subtaskId}/completion` | Path: `todoId`, `subtaskId`, Body: `UpdateSubtaskCompletionRequest` | `200 OK` (`SubtaskItemDto`) | `400`, `404`, `415`, `500` |
| Delete subtask | `DELETE /api/todos/{todoId}/subtasks/{subtaskId}` | Path: `todoId`, `subtaskId` | `204 No Content` | `400`, `404`, `500` |
| Get statistics | `GET /api/todos/statistics` | None | `200 OK` (`TodoStatisticsDto`) | `500` |

---

## DTO Contracts

### `TodoItemDto`

Canonical Todo entity representation matching the required domain fields:

| Field | C# Type | TypeScript Type | Notes |
| --- | --- | --- | --- |
| `id` | `int` | `number` | Positive integer (`>= 1`), server-assigned, immutable. |
| `title` | `string` | `string` | Non-empty trimmed string (`1..200` chars). |
| `description` | `string` | `string` | Non-null string (`0..2000` chars); empty string `""` when unset. |
| `isCompleted` | `bool` | `boolean` | Completion state (`false` on creation). |
| `createdAt` | `DateTime` | `string` | Server-assigned ISO-8601 UTC timestamp (`Z`), immutable. |
| `deadline` | `DateTime?` | `string \| null` | Optional ISO-8601 UTC timestamp (`Z`), or `null` when unset. |
| `priority` | `TodoPriority` | `TodoPriority` | Task priority (`low`, `medium`, `high`); defaults to `medium`. |

### `CreateTodoRequest` (`POST /api/todos`)

```json
{
  "title": "Define Todo API contracts",
  "description": "Document DTOs, routes, validation, deadline rules, and errors.",
  "deadline": "2026-12-20T18:00:00Z",
  "priority": "medium"
}
```

- `title`: **Required**, non-blank after trimming, length `1..200`.
- `description`: Optional (`string | null`), max length `2000`; omitted or `null` is normalized to `""`.
- `deadline`: Optional (`string | null`), ISO-8601 with `Z` or explicit `±HH:MM` offset; normalized to UTC.
- `priority`: Optional (`low | medium | high | null`); omitted or `null` defaults to `medium`.

### `UpdateTodoRequest` (`PUT /api/todos/{id}`)

```json
{
  "title": "Define Todo API contracts",
  "description": "Updated description.",
  "isCompleted": true,
  "deadline": null,
  "priority": "high"
}
```

- `title`: **Required**, non-blank after trimming, length `1..200`.
- `description`: Optional (`string | null`), max length `2000`; omitted or `null` is normalized to `""`.
- `isCompleted`: **Required** boolean (`null` or omitted fails validation so completion cannot be accidentally reset).
- `deadline`: Optional (`string | null`); passing `null` clears an existing deadline.
- `priority`: Optional (`low | medium | high | null`); omitted or `null` preserves existing priority.

### `UpdateTodoCompletionRequest` (`PATCH /api/todos/{id}/completion`)

```json
{
  "isCompleted": true
}
```

- `isCompleted`: **Required** boolean.

### `TodoListResponse` (`GET /api/todos`)

```json
{
  "items": [
    {
      "id": 1,
      "title": "Define Todo API contracts",
      "description": "Document DTOs, routes, validation, deadline rules, and errors.",
      "isCompleted": false,
      "createdAt": "2026-12-13T07:00:00.0000000Z",
      "deadline": "2026-12-20T18:00:00.0000000Z",
      "priority": "medium"
    }
  ],
  "totalCount": 1
}
```

### `TodoStatisticsDto` (`GET /api/todos/statistics`)

```json
{
  "totalCount": 10,
  "completedCount": 4,
  "activeCount": 6,
  "overdueCount": 2,
  "dueTodayCount": 1,
  "upcomingCount": 2,
  "noDeadlineCount": 3,
  "completionRate": 40,
  "computedAtUtc": "2026-12-13T07:00:00.0000000Z"
}
```

Invariants:
- `totalCount == completedCount + activeCount`
- `overdueCount`, `dueTodayCount`, and `upcomingCount` count **active (`isCompleted == false`)** todos only.
- `noDeadlineCount` counts all todos where `deadline == null`.
- `completionRate` is `0` when `totalCount == 0`; otherwise `round((completedCount / totalCount) * 100, 2)` (away from zero).

---

## Query, Filtering, and Sorting Contracts (`GET /api/todos`)

| Parameter | Type | Default | Behavior |
| --- | --- | --- | --- |
| `search` | `string` (max 200) | `null` | Trimmed, case-insensitive substring match against `title` or `description`. Empty/whitespace is treated as no search filter. |
| `status` | `all \| active \| completed` | `all` | Filters by `isCompleted`. |
| `priority` | `all \| low \| medium \| high` | `all` | Filters by `priority`. |
| `deadline` | `all \| overdue \| dueToday \| upcoming \| hasDeadline \| none` | `all` | Filters by deadline classification evaluated at current UTC time. |
| `deadlineFrom` | ISO-8601 UTC/offset string | `null` | Inclusive lower bound on `deadline` (excludes items with `deadline == null`). |
| `deadlineTo` | ISO-8601 UTC/offset string | `null` | Inclusive upper bound on `deadline` (excludes items with `deadline == null`). Must be `>= deadlineFrom` when both are provided. |
| `sortBy` | `createdAt \| deadline \| title \| isCompleted \| priority` | `createdAt` | Primary sort key. |
| `sortDirection` | `asc \| desc` | `desc` | Sort direction. |

Sorting tie-breaker and null rules:
- When `sortBy=deadline`, items with `deadline == null` are **always placed last** regardless of `sortDirection`.
- Ties are broken deterministically by `createdAt desc`, then `id desc`.

---

## Validation Rules

| Target | Rule |
| --- | --- |
| `id` (path parameter) | Must be a valid 32-bit integer `>= 1`. Invalid or non-positive values return `400 Bad Request`. |
| `title` | Required, cannot be empty or whitespace-only, `1..200` characters. Trimmed on write. |
| `description` | Optional (`null` normalized to `""`), maximum `2000` characters. |
| `isCompleted` (`PUT` / `PATCH`) | Required boolean (cannot be omitted or `null`). |
| `deadline` | Optional (`null` allowed). When provided, must be a valid ISO-8601 date-time string containing `Z` or an explicit offset (`±HH:MM`). |
| `search` | Optional, maximum `200` characters. |
| `deadlineFrom` / `deadlineTo` | Optional valid ISO-8601 timestamps; when both are supplied, `deadlineFrom <= deadlineTo`. |
| Enums (`priority`, `status`, `deadline`, `sortBy`, `sortDirection`) | Must match one of the documented `camelCase` enum values; integer values are rejected in JSON payloads. |

---

## Deadline & Timezone Conventions

1. **UTC Wire & Storage Format**:
   - All timestamps stored in SQLite and returned by the API are normalized to UTC (`DateTimeKind.Utc`) and serialized as ISO-8601 strings ending with `Z`.
   - Incoming timestamps with an explicit timezone offset (e.g., `2026-12-20T20:30:00+02:00`) are accepted and converted to UTC (`2026-12-20T18:30:00Z`).
   - Timezone-naive timestamps (e.g., `2026-12-20T18:30:00` or `2026-12-20`) are rejected with `400 Bad Request` to prevent local-vs-UTC drift.
2. **Client Display & Submission**:
   - The Angular frontend converts UTC timestamps to the browser's local timezone for display and serializes local picker selections with `Date.prototype.toISOString()` before sending requests.
3. **Past Deadlines**:
   - Past deadlines are permitted on create and update so users can record overdue tasks and edit existing overdue todos without validation blockers.
4. **Deadline Status Classification** (evaluated at `nowUtc`):
   - `none`: `deadline == null`
   - `completed`: `deadline != null && isCompleted == true` (completed todos are never overdue)
   - `overdue`: `!isCompleted && deadlineUtc < nowUtc`
   - `dueToday`: `!isCompleted && deadlineUtc >= nowUtc && deadlineUtc < startOfNextUtcDay(nowUtc)`
   - `upcoming`: `!isCompleted && deadlineUtc >= startOfNextUtcDay(nowUtc)`

---

## Error Response Contracts (RFC 7807)

All error responses use `Content-Type: application/problem+json`.

### Standard Error (`ApiErrorResponse`)

```json
{
  "type": "https://todo-app.contracts/errors/not-found",
  "title": "Todo item was not found.",
  "status": 404,
  "detail": "No todo item exists with id 42.",
  "instance": "/api/todos/42",
  "errorCode": "TODO_NOT_FOUND",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```

### Validation Error (`ApiValidationErrorResponse`)

```json
{
  "type": "https://todo-app.contracts/errors/validation-failed",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "detail": "See the errors property for field-level validation failures.",
  "instance": "/api/todos",
  "errorCode": "VALIDATION_ERROR",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00",
  "errors": {
    "title": [
      "Title is required."
    ]
  }
}
```

### Error Codes & Type URIs

| HTTP Status | `errorCode` | `type` URI | When Returned |
| --- | --- | --- | --- |
| `400` | `VALIDATION_ERROR` | `https://todo-app.contracts/errors/validation-failed` | Field, query, or payload validation failures (`ApiValidationErrorResponse`). |
| `400` | `INVALID_REQUEST` | `https://todo-app.contracts/errors/invalid-request` | Malformed request syntax or invalid non-field request parameters. |
| `401` | `UNAUTHORIZED` | `https://todo-app.contracts/errors/unauthorized` | Authentication is required or credentials/tokens are invalid or expired. |
| `403` | `FORBIDDEN` | `https://todo-app.contracts/errors/forbidden` | CSRF validation or permission check failed. |
| `404` | `TODO_NOT_FOUND` | `https://todo-app.contracts/errors/not-found` | No todo exists with the requested `id`. |
| `415` | `UNSUPPORTED_MEDIA_TYPE` | `https://todo-app.contracts/errors/unsupported-media-type` | Request body is not `application/json`. |
| `429` | `RATE_LIMIT_EXCEEDED` | `https://todo-app.contracts/errors/rate-limit-exceeded` | Too many authentication requests within the configured window. |
| `500` | `INTERNAL_SERVER_ERROR` | `https://todo-app.contracts/errors/internal-server-error` | Unhandled server exception (stack traces are never exposed). |
