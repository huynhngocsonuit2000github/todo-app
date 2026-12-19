import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { ProjectReportService } from './project-report.service';

describe('ProjectReportService', () => {
  let service: ProjectReportService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), ProjectReportService],
    });

    service = TestBed.inject(ProjectReportService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('requests dashboard without query params when no filters are supplied', () => {
    service.getDashboard(42).subscribe();

    const req = httpMock.expectOne((request) =>
      request.url.endsWith('/api/projects/42/reports/dashboard')
    );
    expect(req.request.method).toBe('GET');
    expect(req.request.params.keys()).toEqual([]);
    req.flush({});
  });

  it('requests dashboard with sprintId and assigneeUserId query params', () => {
    service.getDashboard(42, { sprintId: 7, assigneeUserId: 'unassigned' }).subscribe();

    const req = httpMock.expectOne((request) =>
      request.url.endsWith('/api/projects/42/reports/dashboard')
    );
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('sprintId')).toBe('7');
    expect(req.request.params.get('assigneeUserId')).toBe('unassigned');
    req.flush({});
  });

  it('requests sprint report for a single sprint', () => {
    service.getSprintReport(42, 9).subscribe();

    const req = httpMock.expectOne((request) =>
      request.url.endsWith('/api/projects/42/reports/sprints/9')
    );
    expect(req.request.method).toBe('GET');
    req.flush({});
  });

  it('requests scoped workload report', () => {
    service.getWorkload(42, { sprintId: 9, assigneeUserId: 'user-1' }).subscribe();

    const req = httpMock.expectOne((request) =>
      request.url.endsWith('/api/projects/42/reports/workload')
    );
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('sprintId')).toBe('9');
    expect(req.request.params.get('assigneeUserId')).toBe('user-1');
    req.flush({});
  });
});
