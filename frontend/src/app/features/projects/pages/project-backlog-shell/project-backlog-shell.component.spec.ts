import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';

import { BacklogResponseDto } from '../../../../core/models/sprint.models';
import { SprintService } from '../../../../core/services/sprint.service';
import { ProjectBacklogShellComponent } from './project-backlog-shell.component';

describe('ProjectBacklogShellComponent', () => {
  let fixture: ComponentFixture<ProjectBacklogShellComponent>;
  let component: ProjectBacklogShellComponent;
  let sprintServiceSpy: jasmine.SpyObj<SprintService>;

  const mockBacklog: BacklogResponseDto = {
    backlogIssues: [
      {
        id: 1,
        projectId: 10,
        issueNumber: 1,
        key: 'CORE-1',
        type: 'task',
        title: 'Backlog item 1',
        description: null,
        status: 'toDo',
        priority: 'medium',
        reporterUserId: 'u1',
        reporterDisplayName: 'Owner',
        assigneeUserId: null,
        assigneeDisplayName: null,
        parentIssueId: null,
        parentIssueKey: null,
        deadlineUtc: null,
        storyPoints: 3,
        isArchived: false,
        archivedAtUtc: null,
        version: 1,
        createdAtUtc: '2026-12-17T00:00:00Z',
        updatedAtUtc: '2026-12-17T00:00:00Z',
      },
      {
        id: 2,
        projectId: 10,
        issueNumber: 2,
        key: 'CORE-2',
        type: 'bug',
        title: 'Backlog item 2',
        description: null,
        status: 'toDo',
        priority: 'high',
        reporterUserId: 'u1',
        reporterDisplayName: 'Owner',
        assigneeUserId: null,
        assigneeDisplayName: null,
        parentIssueId: null,
        parentIssueKey: null,
        deadlineUtc: null,
        storyPoints: 2,
        isArchived: false,
        archivedAtUtc: null,
        version: 1,
        createdAtUtc: '2026-12-17T00:00:00Z',
        updatedAtUtc: '2026-12-17T00:00:00Z',
      },
    ],
    sprints: [
      {
        sprint: {
          id: 100,
          projectId: 10,
          name: 'Sprint 1',
          goal: 'Initial delivery',
          status: 'Active',
          startDateUtc: '2026-12-17T00:00:00Z',
          endDateUtc: '2026-12-24T00:00:00Z',
          startedAtUtc: '2026-12-17T00:00:00Z',
          completedAtUtc: null,
          version: 1,
          createdAtUtc: '2026-12-17T00:00:00Z',
          updatedAtUtc: '2026-12-17T00:00:00Z',
          totalIssueCount: 0,
          completedIssueCount: 0,
        },
        issues: [],
      },
    ],
  };

  beforeEach(async () => {
    sprintServiceSpy = jasmine.createSpyObj<SprintService>('SprintService', [
      'getBacklog',
      'createSprint',
      'startSprint',
      'completeSprint',
      'reorderBacklog',
      'reorderSprintIssues',
      'moveIssueToSprint',
    ]);

    sprintServiceSpy.getBacklog.and.returnValue(of(mockBacklog));
    sprintServiceSpy.completeSprint.and.returnValue(of(mockBacklog.sprints[0].sprint));
    sprintServiceSpy.reorderBacklog.and.returnValue(of(mockBacklog.backlogIssues));

    await TestBed.configureTestingModule({
      imports: [ProjectBacklogShellComponent],
      providers: [
        provideRouter([]),
        { provide: SprintService, useValue: sprintServiceSpy },
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ projectId: '10' }) } },
        },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(ProjectBacklogShellComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('loads backlog issues and sprints on init', () => {
    expect(sprintServiceSpy.getBacklog).toHaveBeenCalledWith(10);
    expect(component.backlogIssues().length).toBe(2);
    expect(component.sprints().length).toBe(1);
    expect(component.hasActiveSprint()).toBeTrue();
  });

  it('reorders backlog issues when moving an item down', () => {
    component.moveIssueOrder(component.backlogIssues(), 0, 1, null);
    expect(sprintServiceSpy.reorderBacklog).toHaveBeenCalledWith(10, {
      orderedIssueIds: [2, 1],
    });
  });

  it('completes active sprint with selected unfinished issue destination', () => {
    component.openCompleteModal(mockBacklog.sprints[0].sprint);
    component.completeTargetSprintId = null;
    component.confirmCompleteSprint(100);

    expect(sprintServiceSpy.completeSprint).toHaveBeenCalledWith(10, 100, {
      targetSprintId: null,
    });
  });
});
