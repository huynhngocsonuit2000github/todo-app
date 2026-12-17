import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { of, throwError } from 'rxjs';

import { IssueCommentDto, IssueDto, IssueLinkDto } from '../../../../core/models/issue.models';
import { ProjectDto, ProjectMemberDto } from '../../../../core/models/project.models';
import { AuthService } from '../../../../core/services/auth.service';
import { IssueService } from '../../../../core/services/issue.service';
import { ProjectService } from '../../../../core/services/project.service';
import { ProjectIssuesShellComponent } from './project-issues-shell.component';

describe('ProjectIssuesShellComponent', () => {
  const mockProject: ProjectDto = {
    id: 1,
    name: 'Core Platform',
    key: 'CORE',
    description: null,
    status: 'active',
    currentUserRole: 'owner',
    memberCount: 1,
    createdByUserId: 'u1',
    createdAtUtc: '2026-12-17T00:00:00Z',
    updatedAtUtc: '2026-12-17T00:00:00Z',
    archivedAtUtc: null,
  };

  const mockMembers: ProjectMemberDto[] = [
    {
      id: 10,
      projectId: 1,
      userId: 'u1',
      email: 'owner@example.com',
      displayName: 'Owner User',
      role: 'owner',
      joinedAtUtc: '2026-12-17T00:00:00Z',
      updatedAtUtc: '2026-12-17T00:00:00Z',
    },
  ];

  const mockIssues: IssueDto[] = [
    {
      id: 100,
      projectId: 1,
      issueNumber: 1,
      key: 'CORE-1',
      type: 'task',
      title: 'Setup Issue Tracking',
      description: 'Initial task',
      status: 'toDo',
      priority: 'medium',
      reporterUserId: 'u1',
      reporterDisplayName: 'Owner User',
      assigneeUserId: 'u1',
      assigneeDisplayName: 'Owner User',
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
  ];

  let issueServiceSpy: jasmine.SpyObj<IssueService>;
  let projectServiceSpy: jasmine.SpyObj<ProjectService>;

  beforeEach(async () => {
    projectServiceSpy = jasmine.createSpyObj('ProjectService', ['getProject', 'getMembers']);
    projectServiceSpy.getProject.and.returnValue(of(mockProject));
    projectServiceSpy.getMembers.and.returnValue(of(mockMembers));

    issueServiceSpy = jasmine.createSpyObj('IssueService', [
      'getIssues',
      'getIssueHistory',
      'getIssueLinks',
      'createIssueLink',
      'deleteIssueLink',
      'createIssue',
      'updateIssue',
      'archiveIssue',
      'getIssueComments',
      'createIssueComment',
      'updateIssueComment',
      'deleteIssueComment',
    ]);
    issueServiceSpy.getIssues.and.returnValue(of(mockIssues));
    issueServiceSpy.getIssueHistory.and.returnValue(of([]));
    issueServiceSpy.getIssueLinks.and.returnValue(of([]));
    issueServiceSpy.getIssueComments.and.returnValue(of([]));

    await TestBed.configureTestingModule({
      imports: [ProjectIssuesShellComponent],
      providers: [
        { provide: ProjectService, useValue: projectServiceSpy },
        { provide: IssueService, useValue: issueServiceSpy },
        {
          provide: AuthService,
          useValue: {
            currentUser: () => ({ id: 'u1', email: 'owner@example.com', displayName: 'Owner User' }),
          },
        },
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ projectId: '1' }) } },
        },
      ],
    }).compileComponents();
  });

  it('loads project, members, and issues on init', () => {
    const fixture = TestBed.createComponent(ProjectIssuesShellComponent);
    fixture.detectChanges();

    expect(projectServiceSpy.getProject).toHaveBeenCalledWith(1);
    expect(projectServiceSpy.getMembers).toHaveBeenCalledWith(1);
    expect(issueServiceSpy.getIssues).toHaveBeenCalled();
    expect(fixture.componentInstance.issues().length).toBe(1);
    expect(fixture.componentInstance.issues()[0].key).toBe('CORE-1');
  });

  it('validates required title before creating issue', () => {
    const fixture = TestBed.createComponent(ProjectIssuesShellComponent);
    fixture.detectChanges();

    const component = fixture.componentInstance;
    component.openCreateForm();
    component.formTitle = '   ';
    component.saveIssue();

    expect(component.errorMessage()).toBe('Issue title is required.');
    expect(issueServiceSpy.createIssue).not.toHaveBeenCalled();
  });

  it('loads issue links and displays unfinished blocker count', () => {
    const mockLinks: IssueLinkDto[] = [
      {
        id: 1,
        projectId: 1,
        sourceIssueId: 101,
        targetIssueId: 100,
        relationType: 'isBlockedBy',
        linkedIssueId: 101,
        linkedIssueKey: 'CORE-2',
        linkedIssueTitle: 'Blocker task',
        linkedIssueStatus: 'inProgress',
        linkedIssueType: 'task',
        isUnfinishedBlocker: true,
        createdAtUtc: '2026-12-17T00:00:00Z',
      },
    ];
    issueServiceSpy.getIssueLinks.and.returnValue(of(mockLinks));

    const fixture = TestBed.createComponent(ProjectIssuesShellComponent);
    fixture.detectChanges();

    const component = fixture.componentInstance;
    component.selectIssue(mockIssues[0]);
    fixture.detectChanges();

    expect(issueServiceSpy.getIssueLinks).toHaveBeenCalledWith(1, 100);
    expect(component.unfinishedBlockerCount()).toBe(1);
    const badge = fixture.nativeElement.querySelector('[data-testid="unfinished-blocker-badge"]');
    expect(badge?.textContent).toContain('Blocked by 1 unfinished');
  });

  it('displays error message when creating an invalid link fails', () => {
    issueServiceSpy.createIssueLink.and.returnValue(
      throwError(() => ({ error: { detail: 'Adding this blocking link would create a dependency cycle.' } })),
    );

    const fixture = TestBed.createComponent(ProjectIssuesShellComponent);
    fixture.detectChanges();

    const component = fixture.componentInstance;
    component.selectIssue(mockIssues[0]);
    component.linkType = 'blocks';
    component.linkTargetIssueId = 101;
    component.addIssueLink();

    expect(component.linkErrorMessage()).toBe('Adding this blocking link would create a dependency cycle.');
  });

  it('hides link mutation controls for viewer role', () => {
    projectServiceSpy.getProject.and.returnValue(
      of({ ...mockProject, currentUserRole: 'viewer' }),
    );

    const fixture = TestBed.createComponent(ProjectIssuesShellComponent);
    fixture.detectChanges();

    const component = fixture.componentInstance;
    component.selectIssue(mockIssues[0]);
    fixture.detectChanges();

    expect(component.canEdit()).toBeFalse();
    const addButton = fixture.nativeElement.querySelector('button[type="submit"]');
    expect(addButton).toBeNull();
  });

  it('renders comments with mentions and posts a new comment', () => {
    const mockComment: IssueCommentDto = {
      id: 50,
      issueId: 100,
      projectId: 1,
      authorUserId: 'u1',
      authorDisplayName: 'Owner User',
      body: 'Looks good to me',
      mentions: [{ userId: 'u1', displayName: 'Owner User', email: 'owner@example.com' }],
      isEdited: false,
      version: 1,
      createdAtUtc: '2026-12-17T01:00:00Z',
      updatedAtUtc: null,
    };
    issueServiceSpy.getIssueComments.and.returnValue(of([mockComment]));
    issueServiceSpy.createIssueComment.and.returnValue(of(mockComment));

    const fixture = TestBed.createComponent(ProjectIssuesShellComponent);
    fixture.detectChanges();

    const component = fixture.componentInstance;
    component.selectIssue(mockIssues[0]);
    fixture.detectChanges();

    const commentEl = fixture.nativeElement.querySelector('[data-testid="issue-comment"]');
    expect(commentEl?.textContent).toContain('Looks good to me');
    expect(commentEl?.textContent).toContain('@Owner User');

    component.newCommentBody = 'Follow up';
    component.toggleMention('u1');
    component.addComment();

    expect(issueServiceSpy.createIssueComment).toHaveBeenCalledWith(1, 100, {
      body: 'Follow up',
      mentionedUserIds: ['u1'],
    });
  });
});
