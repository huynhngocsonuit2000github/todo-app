import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { environment } from '../../../environments/environment';
import { IssueDto } from '../models/issue.models';
import {
  BacklogResponseDto,
  CompleteSprintRequest,
  CreateSprintRequest,
  MoveIssueToSprintRequest,
  ReorderIssuesRequest,
  SprintDto,
  SprintWithIssuesDto,
  StartSprintRequest,
  UpdateSprintRequest,
} from '../models/sprint.models';

@Injectable({
  providedIn: 'root',
})
export class SprintService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl.replace(/\/+$/, '')}/api/projects`;

  getBacklog(projectId: number): Observable<BacklogResponseDto> {
    return this.http.get<BacklogResponseDto>(`${this.baseUrl}/${projectId}/backlog`);
  }

  getSprints(projectId: number): Observable<SprintDto[]> {
    return this.http.get<SprintDto[]>(`${this.baseUrl}/${projectId}/sprints`);
  }

  getSprint(projectId: number, sprintId: number): Observable<SprintWithIssuesDto> {
    return this.http.get<SprintWithIssuesDto>(`${this.baseUrl}/${projectId}/sprints/${sprintId}`);
  }

  createSprint(projectId: number, request: CreateSprintRequest): Observable<SprintDto> {
    return this.http.post<SprintDto>(`${this.baseUrl}/${projectId}/sprints`, request);
  }

  updateSprint(projectId: number, sprintId: number, request: UpdateSprintRequest): Observable<SprintDto> {
    return this.http.put<SprintDto>(`${this.baseUrl}/${projectId}/sprints/${sprintId}`, request);
  }

  startSprint(projectId: number, sprintId: number, request: StartSprintRequest = {}): Observable<SprintDto> {
    return this.http.post<SprintDto>(`${this.baseUrl}/${projectId}/sprints/${sprintId}/start`, request);
  }

  completeSprint(projectId: number, sprintId: number, request: CompleteSprintRequest = {}): Observable<SprintDto> {
    return this.http.post<SprintDto>(`${this.baseUrl}/${projectId}/sprints/${sprintId}/complete`, request);
  }

  reorderBacklog(projectId: number, request: ReorderIssuesRequest): Observable<IssueDto[]> {
    return this.http.put<IssueDto[]>(`${this.baseUrl}/${projectId}/backlog/reorder`, request);
  }

  reorderSprintIssues(projectId: number, sprintId: number, request: ReorderIssuesRequest): Observable<IssueDto[]> {
    return this.http.put<IssueDto[]>(`${this.baseUrl}/${projectId}/sprints/${sprintId}/reorder`, request);
  }

  moveIssueToSprint(
    projectId: number,
    issueId: number,
    request: MoveIssueToSprintRequest
  ): Observable<IssueDto> {
    return this.http.put<IssueDto>(`${this.baseUrl}/${projectId}/issues/${issueId}/sprint`, request);
  }
}
