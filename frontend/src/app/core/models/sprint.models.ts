import { IssueDto } from './issue.models';

export type SprintStatus = 'Planned' | 'Active' | 'Completed';

export interface SprintDto {
  id: number;
  projectId: number;
  name: string;
  goal: string | null;
  status: SprintStatus;
  startDateUtc: string | null;
  endDateUtc: string | null;
  startedAtUtc: string | null;
  completedAtUtc: string | null;
  version: number;
  createdAtUtc: string;
  updatedAtUtc: string;
  totalIssueCount: number;
  completedIssueCount: number;
}

export interface SprintWithIssuesDto {
  sprint: SprintDto;
  issues: IssueDto[];
}

export interface BacklogResponseDto {
  backlogIssues: IssueDto[];
  sprints: SprintWithIssuesDto[];
}

export interface CreateSprintRequest {
  name: string;
  goal?: string | null;
  startDateUtc?: string | null;
  endDateUtc?: string | null;
}

export interface UpdateSprintRequest {
  name: string;
  goal?: string | null;
  startDateUtc?: string | null;
  endDateUtc?: string | null;
}

export interface StartSprintRequest {
  startDateUtc?: string | null;
  endDateUtc?: string | null;
}

export interface CompleteSprintRequest {
  targetSprintId?: number | null;
}

export interface ReorderIssuesRequest {
  orderedIssueIds: number[];
}

export interface MoveIssueToSprintRequest {
  sprintId: number | null;
  targetOrder?: number | null;
}
