/**
 * Shared TypeScript API contracts for the TodoApp Angular frontend and typed mock service.
 * Mirrors contracts/openapi.yaml and backend/TodoApp.Api/Contracts/.
 */

export const TODO_API_ROUTES = {
  healthPlain: '/health',
  health: '/api/health',
  todos: '/api/todos',
  todoById: (id: number): string => `/api/todos/${id}`,
  todoCompletion: (id: number): string => `/api/todos/${id}/completion`,
  todoStatus: (id: number): string => `/api/todos/${id}/status`,
  subtasks: (todoId: number): string => `/api/todos/${todoId}/subtasks`,
  subtaskById: (todoId: number, subtaskId: number): string => `/api/todos/${todoId}/subtasks/${subtaskId}`,
  subtaskCompletion: (todoId: number, subtaskId: number): string => `/api/todos/${todoId}/subtasks/${subtaskId}/completion`,
  statistics: '/api/todos/statistics',
  categories: '/api/categories',
  categoryById: (id: number): string => `/api/categories/${id}`,
  tags: '/api/tags',
  tagById: (id: number): string => `/api/tags/${id}`,
  authRegister: '/api/auth/register',
  authLogin: '/api/auth/login',
  authRefresh: '/api/auth/refresh',
  authLogout: '/api/auth/logout',
  authMe: '/api/auth/me',
  accountMe: '/api/account/me',
  accountProfile: '/api/account/profile',
  accountChangePassword: '/api/account/change-password',
  projectDashboardReport: (projectId: number): string => `/api/projects/${projectId}/reports/dashboard`,
  projectSprintReport: (projectId: number, sprintId: number): string =>
    `/api/projects/${projectId}/reports/sprints/${sprintId}`,
  projectWorkloadReport: (projectId: number): string => `/api/projects/${projectId}/reports/workload`,
} as const;

export const TODO_VALIDATION_LIMITS = {
  minId: 1,
  titleMinLength: 1,
  titleMaxLength: 200,
  descriptionMaxLength: 2000,
  searchMaxLength: 200,
  categoryNameMinLength: 1,
  categoryNameMaxLength: 100,
  tagNameMinLength: 1,
  tagNameMaxLength: 100,
  colorMaxLength: 20,
  emailMaxLength: 256,
  displayNameMaxLength: 100,
  phoneNumberMaxLength: 32,
  passwordMinLength: 8,
  passwordMaxLength: 128,
} as const;

export const API_ERROR_CODES = {
  validationError: 'VALIDATION_ERROR',
  invalidRequest: 'INVALID_REQUEST',
  todoNotFound: 'TODO_NOT_FOUND',
  subtaskNotFound: 'SUBTASK_NOT_FOUND',
  categoryNotFound: 'CATEGORY_NOT_FOUND',
  tagNotFound: 'TAG_NOT_FOUND',
  conflict: 'CONFLICT',
  unauthorized: 'UNAUTHORIZED',
  forbidden: 'FORBIDDEN',
  rateLimitExceeded: 'RATE_LIMIT_EXCEEDED',
  unsupportedMediaType: 'UNSUPPORTED_MEDIA_TYPE',
  internalServerError: 'INTERNAL_SERVER_ERROR',
} as const;

export type ApiErrorCode = (typeof API_ERROR_CODES)[keyof typeof API_ERROR_CODES];

export const API_ERROR_TYPES = {
  validationFailed: 'https://todo-app.contracts/errors/validation-failed',
  invalidRequest: 'https://todo-app.contracts/errors/invalid-request',
  notFound: 'https://todo-app.contracts/errors/not-found',
  conflict: 'https://todo-app.contracts/errors/conflict',
  unauthorized: 'https://todo-app.contracts/errors/unauthorized',
  forbidden: 'https://todo-app.contracts/errors/forbidden',
  rateLimitExceeded: 'https://todo-app.contracts/errors/rate-limit-exceeded',
  unsupportedMediaType: 'https://todo-app.contracts/errors/unsupported-media-type',
  internalServerError: 'https://todo-app.contracts/errors/internal-server-error',
} as const;

export type TodoCompletionFilter = 'all' | 'active' | 'completed';

export type TodoPriority = 'low' | 'medium' | 'high';

export type TodoStatus = 'todo' | 'inProgress' | 'done';

export type TodoPriorityFilter = 'all' | TodoPriority;

export type TodoDeadlineFilter =
  | 'all'
  | 'overdue'
  | 'dueToday'
  | 'upcoming'
  | 'hasDeadline'
  | 'none';

export type TodoDeadlineStatus =
  | 'none'
  | 'completed'
  | 'overdue'
  | 'dueToday'
  | 'upcoming';

export type TodoSortField =
  | 'createdAt'
  | 'deadline'
  | 'title'
  | 'isCompleted'
  | 'priority';

export type SortDirection = 'asc' | 'desc';

/** ISO-8601 UTC date-time string (e.g. "2026-12-20T18:00:00.000Z"). */
export type IsoUtcDateTimeString = string;

export interface HealthStatusResponse {
  status: string;
  application: string;
  timestampUtc: IsoUtcDateTimeString;
}

export interface RegisterRequest {
  email: string;
  password: string;
  rememberMe?: boolean;
}

export interface LoginRequest {
  email: string;
  password: string;
  rememberMe?: boolean;
}

export interface AuthUserDto {
  id: string;
  email: string;
}

export interface AuthSessionResponse {
  accessToken: string;
  tokenType: 'Bearer';
  expiresAtUtc: IsoUtcDateTimeString;
  sessionExpiresAtUtc: IsoUtcDateTimeString;
  rememberMe: boolean;
  user: AuthUserDto;
}

export interface AccountProfileDto {
  id: string;
  email: string;
  displayName: string;
  phoneNumber: string | null;
  createdAtUtc: IsoUtcDateTimeString;
  activeSessionCount: number;
}

export interface UpdateProfileRequest {
  displayName?: string | null;
  email?: string | null;
  phoneNumber?: string | null;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
  rememberMe?: boolean;
}

export interface ChangePasswordResponse {
  message: string;
  revokedSessionCount: number;
  session: AuthSessionResponse;
}

export interface CategoryDto {
  id: number;
  name: string;
  color: string;
}

export interface CreateCategoryRequest {
  name: string;
  color: string;
}

export interface UpdateCategoryRequest {
  name: string;
  color: string;
}

export interface TagDto {
  id: number;
  name: string;
  color: string;
}

export interface CreateTagRequest {
  name: string;
  color: string;
}

export interface UpdateTagRequest {
  name: string;
  color: string;
}

export interface TodoItemDto {
  id: number;
  title: string;
  description: string;
  isCompleted: boolean;
  createdAt: IsoUtcDateTimeString;
  deadline: IsoUtcDateTimeString | null;
  priority: TodoPriority;
  status?: TodoStatus;
  categoryId?: number | null;
  category?: CategoryDto | null;
  tags?: TagDto[];
}

export interface CreateTodoRequest {
  title: string;
  description?: string | null;
  deadline?: IsoUtcDateTimeString | null;
  priority?: TodoPriority | null;
  status?: TodoStatus | null;
  categoryId?: number | null;
  tagIds?: number[];
}

export interface UpdateTodoRequest {
  title: string;
  description?: string | null;
  isCompleted: boolean;
  deadline?: IsoUtcDateTimeString | null;
  priority?: TodoPriority | null;
  status?: TodoStatus | null;
  categoryId?: number | null;
  tagIds?: number[];
}

export interface UpdateTodoCompletionRequest {
  isCompleted: boolean;
}

export interface UpdateTodoStatusRequest {
  status: TodoStatus;
}

export interface SubtaskItemDto {
  id: number;
  todoId: number;
  title: string;
  isCompleted: boolean;
}

export interface CreateSubtaskRequest {
  title: string;
}

export interface UpdateSubtaskRequest {
  title: string;
  isCompleted: boolean;
}

export interface UpdateSubtaskCompletionRequest {
  isCompleted: boolean;
}

export interface SubtaskListResponse {
  items: SubtaskItemDto[];
  totalCount: number;
  completedCount: number;
  completionPercentage: number;
}

export interface TodoQueryParameters {
  search?: string;
  status?: TodoCompletionFilter;
  priority?: TodoPriorityFilter;
  deadline?: TodoDeadlineFilter;
  deadlineFrom?: IsoUtcDateTimeString;
  deadlineTo?: IsoUtcDateTimeString;
  sortBy?: TodoSortField;
  sortDirection?: SortDirection;
  categoryId?: number | null;
  tagId?: number | null;
}

export interface TodoListResponse {
  items: TodoItemDto[];
  totalCount: number;
}

export interface TodoStatisticsDto {
  totalCount: number;
  completedCount: number;
  activeCount: number;
  overdueCount: number;
  dueTodayCount: number;
  upcomingCount: number;
  noDeadlineCount: number;
  completionRate: number;
  computedAtUtc: IsoUtcDateTimeString;
}

export interface ApiErrorResponse {
  type: string;
  title: string;
  status: number;
  detail?: string | null;
  instance?: string | null;
  errorCode?: ApiErrorCode | string | null;
  traceId?: string | null;
}

export interface ApiValidationErrorResponse extends ApiErrorResponse {
  errors: Record<string, string[]>;
}

/**
 * Classifies a todo item's deadline state using the shared UTC deadline convention.
 * Matches backend TodoDeadlineConventions.ComputeDeadlineStatus.
 */
export function computeTodoDeadlineStatus(
  deadline: IsoUtcDateTimeString | null,
  isCompleted: boolean,
  nowUtc: Date = new Date()
): TodoDeadlineStatus {
  if (deadline === null) {
    return 'none';
  }

  const deadlineMs = Date.parse(deadline);
  if (Number.isNaN(deadlineMs)) {
    return 'none';
  }

  if (isCompleted) {
    return 'completed';
  }

  const nowMs = nowUtc.getTime();
  if (deadlineMs < nowMs) {
    return 'overdue';
  }

  const startOfNextUtcDayMs = Date.UTC(
    nowUtc.getUTCFullYear(),
    nowUtc.getUTCMonth(),
    nowUtc.getUTCDate() + 1
  );

  return deadlineMs < startOfNextUtcDayMs ? 'dueToday' : 'upcoming';
}

export type ProjectReportStatus = 'active' | 'archived';

export type ProjectReportRole = 'owner' | 'admin' | 'member' | 'viewer';

export type SprintReportStatus = 'planned' | 'active' | 'completed';

export interface ProjectProgressMetricsDto {
  totalIssueCount: number;
  toDoCount: number;
  inProgressCount: number;
  doneCount: number;
  openIssueCount: number;
  completedIssueCount: number;
  archivedIssueCount: number;
  backlogIssueCount: number;
  unassignedIssueCount: number;
  completionRate: number;
  totalStoryPoints: number;
  completedStoryPoints: number;
  remainingStoryPoints: number;
  storyPointCompletionRate: number;
  estimatedIssueCount: number;
  unestimatedIssueCount: number;
  epicCount: number;
  storyCount: number;
  taskCount: number;
  bugCount: number;
  subtaskCount: number;
}

export interface SprintProgressReportDto {
  sprintId: number;
  projectId: number;
  name: string;
  goal: string | null;
  status: SprintReportStatus;
  startDateUtc: IsoUtcDateTimeString | null;
  endDateUtc: IsoUtcDateTimeString | null;
  startedAtUtc: IsoUtcDateTimeString | null;
  completedAtUtc: IsoUtcDateTimeString | null;
  isHistoricalScope: boolean;
  totalIssueCount: number;
  toDoCount: number;
  inProgressCount: number;
  doneCount: number;
  openIssueCount: number;
  completedIssueCount: number;
  rolledOverIssueCount: number;
  completionRate: number;
  totalStoryPoints: number;
  completedStoryPoints: number;
  remainingStoryPoints: number;
  storyPointCompletionRate: number;
  estimatedIssueCount: number;
  unestimatedIssueCount: number;
}

export interface MemberWorkloadDto {
  userId: string;
  displayName: string;
  email: string;
  role: ProjectReportRole;
  openIssueCount: number;
  toDoCount: number;
  inProgressCount: number;
  doneIssueCount: number;
  openStoryPoints: number;
  estimatedOpenIssueCount: number;
  unestimatedOpenIssueCount: number;
  openIssueShareRate: number;
  openStoryPointShareRate: number;
}

export interface UnassignedWorkloadDto {
  openIssueCount: number;
  toDoCount: number;
  inProgressCount: number;
  doneIssueCount: number;
  openStoryPoints: number;
  estimatedOpenIssueCount: number;
  unestimatedOpenIssueCount: number;
  openIssueShareRate: number;
  openStoryPointShareRate: number;
}

export interface ProjectWorkloadSummaryDto {
  projectId: number;
  sprintId: number | null;
  sprintName: string | null;
  assigneeFilter: string | null;
  totalOpenIssueCount: number;
  totalOpenStoryPoints: number;
  totalEstimatedOpenIssueCount: number;
  totalUnestimatedOpenIssueCount: number;
  members: MemberWorkloadDto[];
  unassigned: UnassignedWorkloadDto;
}

export interface ProjectDashboardReportDto {
  projectId: number;
  projectKey: string;
  projectName: string;
  projectStatus: ProjectReportStatus;
  currentUserRole: ProjectReportRole;
  memberCount: number;
  activeSprintId: number | null;
  selectedSprintId: number | null;
  selectedAssigneeUserId: string | null;
  projectProgress: ProjectProgressMetricsDto;
  sprints: SprintProgressReportDto[];
  selectedSprint: SprintProgressReportDto | null;
  workload: ProjectWorkloadSummaryDto;
  computedAtUtc: IsoUtcDateTimeString;
}
