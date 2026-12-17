export type IssueType = 'epic' | 'story' | 'task' | 'bug' | 'subtask';

export type IssueStatus = 'toDo' | 'inProgress' | 'done';

export type IssuePriority = 'low' | 'medium' | 'high' | 'critical';

export type IssueLinkType = 'blocks' | 'isBlockedBy' | 'relatesTo';

export interface IssueLinkDto {
  id: number;
  projectId: number;
  sourceIssueId: number;
  targetIssueId: number;
  relationType: IssueLinkType;
  linkedIssueId: number;
  linkedIssueKey: string;
  linkedIssueTitle: string;
  linkedIssueStatus: IssueStatus;
  linkedIssueType: IssueType;
  isUnfinishedBlocker: boolean;
  createdAtUtc: string;
}

export interface CreateIssueLinkRequest {
  targetIssueId: number;
  linkType: IssueLinkType;
}

export interface IssueDto {
  id: number;
  projectId: number;
  issueNumber: number;
  key: string;
  type: IssueType;
  title: string;
  description: string | null;
  status: IssueStatus;
  priority: IssuePriority;
  reporterUserId: string;
  reporterDisplayName: string;
  assigneeUserId: string | null;
  assigneeDisplayName: string | null;
  parentIssueId: number | null;
  parentIssueKey: string | null;
  deadlineUtc: string | null;
  storyPoints: number | null;
  isArchived: boolean;
  archivedAtUtc: string | null;
  version: number;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface IssueHistoryDto {
  id: number;
  issueId: number;
  actorUserId: string;
  actorDisplayName: string;
  action: string;
  fieldName: string | null;
  oldValue: string | null;
  newValue: string | null;
  occurredAtUtc: string;
}

export interface CreateIssueRequest {
  type: IssueType;
  title: string;
  description?: string | null;
  status?: IssueStatus;
  priority?: IssuePriority;
  assigneeUserId?: string | null;
  parentIssueId?: number | null;
  deadlineUtc?: string | null;
  storyPoints?: number | null;
}

export interface UpdateIssueRequest {
  type: IssueType;
  title: string;
  description?: string | null;
  status: IssueStatus;
  priority: IssuePriority;
  assigneeUserId?: string | null;
  parentIssueId?: number | null;
  deadlineUtc?: string | null;
  storyPoints?: number | null;
  version?: number;
}

export interface IssueListFilter {
  search?: string;
  type?: IssueType | '';
  status?: IssueStatus | '';
  priority?: IssuePriority | '';
  assigneeUserId?: string;
  parentIssueId?: number | null;
  includeArchived?: boolean;
}

export interface UpdateIssueStatusRequest {
  status: IssueStatus;
  version?: number;
}

export interface ProjectBoardDto {
  projectId: number;
  sprintId: number | null;
  sprintName: string | null;
  sprintStatus: 'planned' | 'active' | 'completed' | null;
  toDo: IssueDto[];
  inProgress: IssueDto[];
  done: IssueDto[];
}

export interface ProjectBoardFilter {
  sprintId?: number | null;
  search?: string;
  type?: IssueType | '';
  priority?: IssuePriority | '';
  assigneeUserId?: string;
  includeArchived?: boolean;
}

export interface IssueCommentMentionDto {
  userId: string;
  displayName: string;
  email: string;
}

export interface IssueCommentDto {
  id: number;
  issueId: number;
  projectId: number;
  authorUserId: string;
  authorDisplayName: string;
  body: string;
  mentions: IssueCommentMentionDto[];
  isEdited: boolean;
  version: number;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface CreateIssueCommentRequest {
  body: string;
  mentionedUserIds?: string[];
}

export interface UpdateIssueCommentRequest {
  body: string;
  mentionedUserIds?: string[];
  version?: number;
}
