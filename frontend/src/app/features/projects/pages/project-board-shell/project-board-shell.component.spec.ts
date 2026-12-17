import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';

import { IssueDto, ProjectBoardDto } from '../../../../core/models/issue.models';
import { ProjectDto, ProjectMemberDto } from '../../../../core/models/project.models';
import { SprintDto } from '../../../../core/models/sprint.models';
import { IssueService } from '../../../../core/services/issue.service';
import { ProjectService } from '../../../../core/services/project.service';
import { SprintService } from '../../../../core/services/sprint.service';
import { ProjectBoardShellComponent } from './project-board-shell.component';

describe('ProjectBoardShellComponent', () => {
  let fixture: ComponentFixture<ProjectBoardShellComponent>;
  let component: ProjectBoardShellComponent;

  let issueServiceSpy: jasmine.SpyObj<IssueService>;
  let projectServiceSpy: jasmine.SpyObj<ProjectService>;
  let sprintServiceSpy: jasmine.SpyObj<SprintService>;

  const mockProject: ProjectDto = {
    id: 10,
    name: 'Alpha Project',
    key: 'ALP',
    description: null,
    status: 'active',
    currentUserRole: 'member',
    memberCount: 2,
    createdByUserId: 'u1',
    createdAtUtc: '2026-12-17T00:00:00Z',
    updatedAtUtc: '2026-12-17T00:00:00Z',
    archivedAtUtc: null,
  };

  const mockMembers: ProjectMemberDto[] = [
    {
      id: 1,
      projectId: 10,
      userId: 'u1',
      email: 'alice@example.com',
      displayName: 'Alice',
      role: 'member',
      joinedAtUtc: '2026-12-17T00:00:00Z',
      updatedAtUtc: '2026-12-17T00:00:00Z',
    },
  ];

  const mockSprints: SprintDto[] = [
    {
      id: 5,
      projectId: 10,
      name: 'Sprint 1',
      goal: null,
      status: 'Active',
      startDateUtc: null,
      endDateUtc: null,
      startedAtUtc: '2026-12-17T00:00:00Z',
      completedAtUtc: null,
      version: 1,
      createdAtUtc: '2026-12-17T00:00:00Z',
      updatedAtUtc: '2026-12-17T00:00:00Z',
      totalIssueCount: 2,
      completedIssueCount: 0,
    },
  ];

  const todoIssue: IssueDto = {
    id: 101,
    projectId: 10,
    issueNumber: 1,
    key: 'ALP-1',
    type: 'task',
    title: 'Implement board',
    description: null,
    status: 'toDo',
    priority: 'high',
    reporterUserId: 'u1',
    reporterDisplayName: 'Alice',
    assigneeUserId: 'u1',
    assigneeDisplayName: 'Alice',
    parentIssueId: null,
    parentIssueKey: null,
    deadlineUtc: null,
    storyPoints: 3,
    isArchived: false,
    archivedAtUtc: null,
    version: 1,
    createdAtUtc: '2026-12-17T00:00:00Z',
    updatedAtUtc: '2026-12-17T00:00:00Z',
  };

  const mockBoard: ProjectBoardDto = {
    projectId: 10,
    sprintId: 5,
    sprintName: 'Sprint 1',
    sprintStatus: 'active',
    toDo: [todoIssue],
    inProgress: [],
    done: [],
  };

  beforeEach(async () => {
    issueServiceSpy = jasmine.createSpyObj<IssueService>('IssueService', [
      'getBoard',
      'updateIssueStatus',
    ]);
    projectServiceSpy = jasmine.createSpyObj<ProjectService>('ProjectService', [
      'getProject',
      'getMembers',
    ]);
    sprintServiceSpy = jasmine.createSpyObj<SprintService>('SprintService', ['getSprints']);

    projectServiceSpy.getProject.and.returnValue(of(mockProject));
    projectServiceSpy.getMembers.and.returnValue(of(mockMembers));
    sprintServiceSpy.getSprints.and.returnValue(of(mockSprints));
    issueServiceSpy.getBoard.and.returnValue(of(mockBoard));

    await TestBed.configureTestingModule({
      imports: [ProjectBoardShellComponent],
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
        { provide: IssueService, useValue: issueServiceSpy },
        { provide: ProjectService, useValue: projectServiceSpy },
        { provide: SprintService, useValue: sprintServiceSpy },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(ProjectBoardShellComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should render board columns and issues', () => {
    const text = fixture.nativeElement.textContent as string;
    expect(text).toContain('To Do');
    expect(text).toContain('In Progress');
    expect(text).toContain('Done');
    expect(text).toContain('ALP-1');
    expect(text).toContain('Implement board');
  });

  it('should move issue to new status and update board', () => {
    const updatedIssue: IssueDto = { ...todoIssue, status: 'inProgress', version: 2 };
    issueServiceSpy.updateIssueStatus.and.returnValue(of(updatedIssue));

    component.moveIssueToStatus(todoIssue, 'inProgress');
    fixture.detectChanges();

    expect(issueServiceSpy.updateIssueStatus).toHaveBeenCalledWith(10, 101, {
      status: 'inProgress',
      version: 1,
    });
    expect(component.board()?.toDo.length).toBe(0);
    expect(component.board()?.inProgress.length).toBe(1);
    expect(component.board()?.inProgress[0].version).toBe(2);
  });

  it('should revert optimistic move and refresh board on failed write', () => {
    issueServiceSpy.updateIssueStatus.and.returnValue(
      throwError(() => ({ error: { message: 'Version conflict' } }))
    );
    const initialCalls = issueServiceSpy.getBoard.calls.count();

    component.moveIssueToStatus(todoIssue, 'done');
    fixture.detectChanges();

    expect(component.errorMessage()).toContain('Version conflict');
    expect(issueServiceSpy.getBoard.calls.count()).toBeGreaterThan(initialCalls);
    expect(component.board()?.toDo.length).toBe(1);
  });

  it('should pass filter parameters to getBoard', () => {
    component.typeFilter = 'task';
    component.priorityFilter = 'high';
    component.assigneeFilter = 'u1';
    component.loadBoard();

    expect(issueServiceSpy.getBoard).toHaveBeenCalledWith(10, {
      sprintId: 5,
      search: '',
      assigneeUserId: 'u1',
      type: 'task',
      priority: 'high',
    });
  });

  it('should disable status controls for viewer role', () => {
    component.project.set({ ...mockProject, currentUserRole: 'viewer' });
    fixture.detectChanges();

    const selectEl = fixture.nativeElement.querySelector('#status-select-101');
    expect(selectEl).toBeNull();
  });
});
