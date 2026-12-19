import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';

import { ProjectMemberDto } from '../../../../core/models/project.models';
import { ProjectDashboardReportDto } from '../../../../core/models/project-report.models';
import { ProjectReportService } from '../../../../core/services/project-report.service';
import { ProjectService } from '../../../../core/services/project.service';
import { ProjectReportsShellComponent } from './project-reports-shell.component';

describe('ProjectReportsShellComponent', () => {
  let fixture: ComponentFixture<ProjectReportsShellComponent>;
  let component: ProjectReportsShellComponent;
  let reportServiceSpy: jasmine.SpyObj<ProjectReportService>;
  let projectServiceSpy: jasmine.SpyObj<ProjectService>;

  const mockMembers: ProjectMemberDto[] = [
    {
      id: 1,
      projectId: 10,
      userId: 'u1',
      email: 'alice@example.com',
      displayName: 'Alice Owner',
      role: 'owner',
      joinedAtUtc: '2026-12-17T00:00:00Z',
      updatedAtUtc: '2026-12-17T00:00:00Z',
    },
    {
      id: 2,
      projectId: 10,
      userId: 'u2',
      email: 'bob@example.com',
      displayName: 'Bob Dev',
      role: 'member',
      joinedAtUtc: '2026-12-17T00:00:00Z',
      updatedAtUtc: '2026-12-17T00:00:00Z',
    },
  ];

  const populatedDashboard: ProjectDashboardReportDto = {
    projectId: 10,
    projectKey: 'ALP',
    projectName: 'Alpha Platform',
    projectStatus: 'active',
    currentUserRole: 'viewer',
    memberCount: 2,
    activeSprintId: 20,
    selectedSprintId: null,
    selectedAssigneeUserId: null,
    projectProgress: {
      totalIssueCount: 4,
      toDoCount: 2,
      inProgressCount: 1,
      doneCount: 1,
      openIssueCount: 3,
      completedIssueCount: 1,
      archivedIssueCount: 1,
      backlogIssueCount: 1,
      unassignedIssueCount: 1,
      completionRate: 25,
      totalStoryPoints: 8,
      completedStoryPoints: 5,
      remainingStoryPoints: 3,
      storyPointCompletionRate: 62.5,
      estimatedIssueCount: 2,
      unestimatedIssueCount: 2,
      epicCount: 0,
      storyCount: 1,
      taskCount: 2,
      bugCount: 1,
      subtaskCount: 0,
    },
    sprints: [
      {
        sprintId: 20,
        projectId: 10,
        name: 'Sprint 2',
        goal: 'Delivery wave',
        status: 'active',
        startDateUtc: '2026-12-18T00:00:00Z',
        endDateUtc: '2026-12-25T00:00:00Z',
        startedAtUtc: '2026-12-18T00:00:00Z',
        completedAtUtc: null,
        isHistoricalScope: false,
        totalIssueCount: 3,
        toDoCount: 1,
        inProgressCount: 1,
        doneCount: 1,
        openIssueCount: 2,
        completedIssueCount: 1,
        rolledOverIssueCount: 0,
        completionRate: 33.33,
        totalStoryPoints: 8,
        completedStoryPoints: 5,
        remainingStoryPoints: 3,
        storyPointCompletionRate: 62.5,
        estimatedIssueCount: 2,
        unestimatedIssueCount: 1,
      },
      {
        sprintId: 19,
        projectId: 10,
        name: 'Sprint 1',
        goal: 'Bootstrap',
        status: 'completed',
        startDateUtc: '2026-12-10T00:00:00Z',
        endDateUtc: '2026-12-17T00:00:00Z',
        startedAtUtc: '2026-12-10T00:00:00Z',
        completedAtUtc: '2026-12-17T00:00:00Z',
        isHistoricalScope: true,
        totalIssueCount: 3,
        toDoCount: 1,
        inProgressCount: 1,
        doneCount: 1,
        openIssueCount: 2,
        completedIssueCount: 1,
        rolledOverIssueCount: 2,
        completionRate: 33.33,
        totalStoryPoints: 8,
        completedStoryPoints: 5,
        remainingStoryPoints: 3,
        storyPointCompletionRate: 62.5,
        estimatedIssueCount: 2,
        unestimatedIssueCount: 1,
      },
    ],
    selectedSprint: null,
    workload: {
      projectId: 10,
      sprintId: null,
      sprintName: null,
      assigneeFilter: null,
      totalOpenIssueCount: 3,
      totalOpenStoryPoints: 3,
      totalEstimatedOpenIssueCount: 1,
      totalUnestimatedOpenIssueCount: 2,
      members: [
        {
          userId: 'u2',
          displayName: 'Bob Dev',
          email: 'bob@example.com',
          role: 'member',
          openIssueCount: 2,
          toDoCount: 1,
          inProgressCount: 1,
          doneIssueCount: 0,
          openStoryPoints: 3,
          estimatedOpenIssueCount: 1,
          unestimatedOpenIssueCount: 1,
          openIssueShareRate: 66.67,
          openStoryPointShareRate: 100,
        },
        {
          userId: 'u1',
          displayName: 'Alice Owner',
          email: 'alice@example.com',
          role: 'owner',
          openIssueCount: 0,
          toDoCount: 0,
          inProgressCount: 0,
          doneIssueCount: 1,
          openStoryPoints: 0,
          estimatedOpenIssueCount: 0,
          unestimatedOpenIssueCount: 0,
          openIssueShareRate: 0,
          openStoryPointShareRate: 0,
        },
      ],
      unassigned: {
        openIssueCount: 1,
        toDoCount: 1,
        inProgressCount: 0,
        doneIssueCount: 0,
        openStoryPoints: 0,
        estimatedOpenIssueCount: 0,
        unestimatedOpenIssueCount: 1,
        openIssueShareRate: 33.33,
        openStoryPointShareRate: 0,
      },
    },
    computedAtUtc: '2026-12-19T09:00:00Z',
  };

  beforeEach(async () => {
    reportServiceSpy = jasmine.createSpyObj<ProjectReportService>('ProjectReportService', [
      'getDashboard',
    ]);
    projectServiceSpy = jasmine.createSpyObj<ProjectService>('ProjectService', ['getMembers']);

    reportServiceSpy.getDashboard.and.returnValue(of(populatedDashboard));
    projectServiceSpy.getMembers.and.returnValue(of(mockMembers));

    await TestBed.configureTestingModule({
      imports: [ProjectReportsShellComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              paramMap: convertToParamMap({ projectId: '10' }),
              queryParamMap: convertToParamMap({}),
            },
          },
        },
        { provide: ProjectReportService, useValue: reportServiceSpy },
        { provide: ProjectService, useValue: projectServiceSpy },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(ProjectReportsShellComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('renders project progress, historical sprint progress, member workload, and unassigned row', () => {
    const host = fixture.nativeElement as HTMLElement;
    const text = host.textContent ?? '';

    expect(text).toContain('Alpha Platform');
    expect(host.querySelector('[data-testid="kpi-total-issues"]')?.textContent?.trim()).toBe('4');
    expect(host.querySelector('[data-testid="kpi-completion-rate"]')?.textContent?.trim()).toBe('25%');
    expect(host.querySelector('[data-testid="kpi-story-points"]')?.textContent?.trim()).toBe('5 / 8');
    expect(text).toContain('1 archived excluded');
    expect(text).toContain('Historical Scope');
    expect(text).toContain('2 rolled over');
    expect(text).toContain('Bob Dev');
    expect(host.querySelector('[data-testid="unassigned-workload-row"]')?.textContent).toContain(
      'No estimates'
    );
  });

  it('refetches dashboard when sprint scope or assignee filter changes and supports reset', () => {
    component.selectedSprintId = 20;
    component.selectedAssigneeUserId = 'u2';
    component.onFilterChanged();

    expect(reportServiceSpy.getDashboard).toHaveBeenCalledWith(10, {
      sprintId: 20,
      assigneeUserId: 'u2',
    });

    component.resetFilters();

    expect(component.selectedSprintId).toBeNull();
    expect(component.selectedAssigneeUserId).toBe('');
    expect(reportServiceSpy.getDashboard).toHaveBeenCalledWith(10, {
      sprintId: null,
      assigneeUserId: null,
    });
  });

  it('updates displayed progress and workload when refreshed after board or sprint mutations', () => {
    const updatedDashboard: ProjectDashboardReportDto = {
      ...populatedDashboard,
      projectProgress: {
        ...populatedDashboard.projectProgress,
        inProgressCount: 0,
        doneCount: 2,
        openIssueCount: 2,
        completedIssueCount: 2,
        completionRate: 50,
        completedStoryPoints: 8,
        remainingStoryPoints: 0,
        storyPointCompletionRate: 100,
      },
      workload: {
        ...populatedDashboard.workload,
        totalOpenIssueCount: 2,
        totalOpenStoryPoints: 0,
      },
    };
    reportServiceSpy.getDashboard.and.returnValue(of(updatedDashboard));

    const refreshBtn = fixture.nativeElement.querySelector(
      '[data-testid="refresh-reports-btn"]'
    ) as HTMLButtonElement;
    refreshBtn.click();
    fixture.detectChanges();

    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('[data-testid="kpi-completion-rate"]')?.textContent?.trim()).toBe('50%');
    expect(host.querySelector('[data-testid="kpi-story-points"]')?.textContent?.trim()).toBe('8 / 8');
    expect(host.querySelector('[data-testid="workload-totals"]')?.textContent).toContain('2 open issues');
  });

  it('renders empty project and missing estimates states cleanly without errors', () => {
    const emptyDashboard: ProjectDashboardReportDto = {
      ...populatedDashboard,
      activeSprintId: null,
      sprints: [],
      projectProgress: {
        totalIssueCount: 0,
        toDoCount: 0,
        inProgressCount: 0,
        doneCount: 0,
        openIssueCount: 0,
        completedIssueCount: 0,
        archivedIssueCount: 0,
        backlogIssueCount: 0,
        unassignedIssueCount: 0,
        completionRate: 0,
        totalStoryPoints: 0,
        completedStoryPoints: 0,
        remainingStoryPoints: 0,
        storyPointCompletionRate: 0,
        estimatedIssueCount: 0,
        unestimatedIssueCount: 0,
        epicCount: 0,
        storyCount: 0,
        taskCount: 0,
        bugCount: 0,
        subtaskCount: 0,
      },
      workload: {
        projectId: 10,
        sprintId: null,
        sprintName: null,
        assigneeFilter: null,
        totalOpenIssueCount: 0,
        totalOpenStoryPoints: 0,
        totalEstimatedOpenIssueCount: 0,
        totalUnestimatedOpenIssueCount: 0,
        members: [],
        unassigned: {
          openIssueCount: 0,
          toDoCount: 0,
          inProgressCount: 0,
          doneIssueCount: 0,
          openStoryPoints: 0,
          estimatedOpenIssueCount: 0,
          unestimatedOpenIssueCount: 0,
          openIssueShareRate: 0,
          openStoryPointShareRate: 0,
        },
      },
    };
    reportServiceSpy.getDashboard.and.returnValue(of(emptyDashboard));

    component.loadDashboard();
    fixture.detectChanges();

    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('[data-testid="empty-project-state"]')).not.toBeNull();
    expect(host.querySelector('[data-testid="empty-sprints-state"]')).not.toBeNull();
    expect(host.querySelector('[data-testid="empty-workload-note"]')).not.toBeNull();
    expect(host.querySelector('[data-testid="kpi-story-points"]')?.textContent?.trim()).toBe(
      'Not estimated'
    );
  });

  it('displays error banner when loading dashboard fails', () => {
    reportServiceSpy.getDashboard.and.returnValue(
      throwError(() => ({ error: { detail: 'Project was not found.' } }))
    );

    component.loadDashboard();
    fixture.detectChanges();

    const errorBanner = fixture.nativeElement.querySelector('[data-testid="reports-error"]');
    expect(errorBanner?.textContent).toContain('Project was not found.');
  });
});
