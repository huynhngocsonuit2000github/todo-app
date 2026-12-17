import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { environment } from '../../../environments/environment';
import {
  AddProjectMemberRequest,
  CreateProjectRequest,
  ProjectDto,
  ProjectMemberDto,
  UpdateProjectMemberRoleRequest,
  UpdateProjectRequest,
} from '../models/project.models';

@Injectable({
  providedIn: 'root',
})
export class ProjectService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl.replace(/\/+$/, '')}/api/projects`;

  getProjects(includeArchived = false): Observable<ProjectDto[]> {
    const params = new HttpParams().set('includeArchived', String(includeArchived));
    return this.http.get<ProjectDto[]>(this.baseUrl, { params });
  }

  getProject(projectId: number): Observable<ProjectDto> {
    return this.http.get<ProjectDto>(`${this.baseUrl}/${projectId}`);
  }

  createProject(request: CreateProjectRequest): Observable<ProjectDto> {
    return this.http.post<ProjectDto>(this.baseUrl, request);
  }

  updateProject(projectId: number, request: UpdateProjectRequest): Observable<ProjectDto> {
    return this.http.put<ProjectDto>(`${this.baseUrl}/${projectId}`, request);
  }

  archiveProject(projectId: number): Observable<ProjectDto> {
    return this.http.post<ProjectDto>(`${this.baseUrl}/${projectId}/archive`, {});
  }

  restoreProject(projectId: number): Observable<ProjectDto> {
    return this.http.post<ProjectDto>(`${this.baseUrl}/${projectId}/restore`, {});
  }

  getMembers(projectId: number): Observable<ProjectMemberDto[]> {
    return this.http.get<ProjectMemberDto[]>(`${this.baseUrl}/${projectId}/members`);
  }

  addMember(projectId: number, request: AddProjectMemberRequest): Observable<ProjectMemberDto> {
    return this.http.post<ProjectMemberDto>(`${this.baseUrl}/${projectId}/members`, request);
  }

  updateMemberRole(
    projectId: number,
    memberId: number,
    request: UpdateProjectMemberRoleRequest
  ): Observable<ProjectMemberDto> {
    return this.http.patch<ProjectMemberDto>(
      `${this.baseUrl}/${projectId}/members/${memberId}`,
      request
    );
  }

  removeMember(projectId: number, memberId: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${projectId}/members/${memberId}`);
  }
}
