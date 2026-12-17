import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { environment } from '../../../environments/environment';
import {
  CreateIssueRequest,
  IssueDto,
  IssueHistoryDto,
  IssueListFilter,
  UpdateIssueRequest,
} from '../models/issue.models';

@Injectable({
  providedIn: 'root',
})
export class IssueService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl.replace(/\/+$/, '')}/api/projects`;

  getIssues(projectId: number, filter?: IssueListFilter): Observable<IssueDto[]> {
    let params = new HttpParams();
    if (filter?.search?.trim()) {
      params = params.set('search', filter.search.trim());
    }
    if (filter?.type) {
      params = params.set('type', filter.type);
    }
    if (filter?.status) {
      params = params.set('status', filter.status);
    }
    if (filter?.priority) {
      params = params.set('priority', filter.priority);
    }
    if (filter?.assigneeUserId) {
      params = params.set('assigneeUserId', filter.assigneeUserId);
    }
    if (filter?.parentIssueId != null) {
      params = params.set('parentIssueId', String(filter.parentIssueId));
    }
    if (filter?.includeArchived) {
      params = params.set('includeArchived', 'true');
    }

    return this.http.get<IssueDto[]>(`${this.baseUrl}/${projectId}/issues`, { params });
  }

  getIssue(projectId: number, issueId: number): Observable<IssueDto> {
    return this.http.get<IssueDto>(`${this.baseUrl}/${projectId}/issues/${issueId}`);
  }

  getIssueHistory(projectId: number, issueId: number): Observable<IssueHistoryDto[]> {
    return this.http.get<IssueHistoryDto[]>(`${this.baseUrl}/${projectId}/issues/${issueId}/history`);
  }

  createIssue(projectId: number, request: CreateIssueRequest): Observable<IssueDto> {
    return this.http.post<IssueDto>(`${this.baseUrl}/${projectId}/issues`, request);
  }

  updateIssue(projectId: number, issueId: number, request: UpdateIssueRequest): Observable<IssueDto> {
    return this.http.put<IssueDto>(`${this.baseUrl}/${projectId}/issues/${issueId}`, request);
  }

  archiveIssue(projectId: number, issueId: number, version?: number): Observable<IssueDto> {
    let params = new HttpParams();
    if (version != null) {
      params = params.set('version', String(version));
    }
    return this.http.post<IssueDto>(`${this.baseUrl}/${projectId}/issues/${issueId}/archive`, null, { params });
  }
}
