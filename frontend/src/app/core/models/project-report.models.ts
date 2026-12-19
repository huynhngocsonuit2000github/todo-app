import { ProjectRole, ProjectStatus } from './project.models';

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
  startDateUtc: string | null;
  endDateUtc: string | null;
  startedAtUtc: string | null;
  completedAtUtc: string | null;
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
  role: ProjectRole;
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
  projectStatus: ProjectStatus;
  currentUserRole: ProjectRole;
  memberCount: number;
  activeSprintId: number | null;
  selectedSprintId: number | null;
  selectedAssigneeUserId: string | null;
  projectProgress: ProjectProgressMetricsDto;
  sprints: SprintProgressReportDto[];
  selectedSprint: SprintProgressReportDto | null;
  workload: ProjectWorkloadSummaryDto;
  computedAtUtc: string;
}

export interface ProjectReportFilter {
  sprintId?: number | null;
  assigneeUserId?: string | null;
}
