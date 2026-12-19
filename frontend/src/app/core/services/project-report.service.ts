import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { environment } from '../../../environments/environment';
import {
  ProjectDashboardReportDto,
  ProjectReportFilter,
  ProjectWorkloadSummaryDto,
  SprintProgressReportDto,
} from '../models/project-report.models';

@Injectable({
  providedIn: 'root',
})
export class ProjectReportService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl.replace(/\/+$/, '')}/api/projects`;

  getDashboard(
    projectId: number,
    filter?: ProjectReportFilter
  ): Observable<ProjectDashboardReportDto> {
    const params = this.buildFilterParams(filter);
    return this.http.get<ProjectDashboardReportDto>(
      `${this.baseUrl}/${projectId}/reports/dashboard`,
      { params }
    );
  }

  getSprintReport(projectId: number, sprintId: number): Observable<SprintProgressReportDto> {
    return this.http.get<SprintProgressReportDto>(
      `${this.baseUrl}/${projectId}/reports/sprints/${sprintId}`
    );
  }

  getWorkload(
    projectId: number,
    filter?: ProjectReportFilter
  ): Observable<ProjectWorkloadSummaryDto> {
    const params = this.buildFilterParams(filter);
    return this.http.get<ProjectWorkloadSummaryDto>(
      `${this.baseUrl}/${projectId}/reports/workload`,
      { params }
    );
  }

  private buildFilterParams(filter?: ProjectReportFilter): HttpParams {
    let params = new HttpParams();
    if (filter?.sprintId != null) {
      params = params.set('sprintId', String(filter.sprintId));
    }
    if (filter?.assigneeUserId && filter.assigneeUserId.trim().length > 0) {
      params = params.set('assigneeUserId', filter.assigneeUserId.trim());
    }
    return params;
  }
}
