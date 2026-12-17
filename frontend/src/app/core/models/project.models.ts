export type ProjectStatus = 'active' | 'archived';

export type ProjectRole = 'owner' | 'admin' | 'member' | 'viewer';

export interface ProjectDto {
  id: number;
  name: string;
  key: string;
  description: string | null;
  status: ProjectStatus;
  currentUserRole: ProjectRole;
  memberCount: number;
  createdByUserId: string;
  createdAtUtc: string;
  updatedAtUtc: string;
  archivedAtUtc: string | null;
}

export interface CreateProjectRequest {
  name: string;
  key: string;
  description?: string | null;
}

export interface UpdateProjectRequest {
  name: string;
  description?: string | null;
}

export interface ProjectMemberDto {
  id: number;
  projectId: number;
  userId: string;
  email: string;
  displayName: string;
  role: ProjectRole;
  joinedAtUtc: string;
  updatedAtUtc: string;
}

export interface AddProjectMemberRequest {
  email: string;
  role: Exclude<ProjectRole, 'owner'>;
}

export interface UpdateProjectMemberRoleRequest {
  role: Exclude<ProjectRole, 'owner'>;
}
