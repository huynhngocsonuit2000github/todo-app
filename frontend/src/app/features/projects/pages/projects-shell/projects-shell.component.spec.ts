import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';

import { ProjectDto, ProjectMemberDto } from '../../../../core/models/project.models';
import { ProjectService } from '../../../../core/services/project.service';
import { ProjectsShellComponent } from './projects-shell.component';

describe('ProjectsShellComponent', () => {
  let fixture: ComponentFixture<ProjectsShellComponent>;
  let component: ProjectsShellComponent;
  let projectServiceSpy: jasmine.SpyObj<ProjectService>;

  const ownerProject: ProjectDto = {
    id: 1,
    name: 'Core Platform',
    key: 'CORE',
    description: 'Main workspace',
    status: 'active',
    currentUserRole: 'owner',
    memberCount: 2,
    createdByUserId: 'user-1',
    createdAtUtc: '2026-12-17T10:00:00Z',
    updatedAtUtc: '2026-12-17T10:00:00Z',
    archivedAtUtc: null,
  };

  const viewerProject: ProjectDto = {
    ...ownerProject,
    id: 2,
    name: 'Read Only Project',
    key: 'READ',
    currentUserRole: 'viewer',
  };

  const sampleMembers: ProjectMemberDto[] = [
    {
      id: 10,
      projectId: 1,
      userId: 'user-1',
      email: 'owner@example.com',
      displayName: 'Owner',
      role: 'owner',
      joinedAtUtc: '2026-12-17T10:00:00Z',
      updatedAtUtc: '2026-12-17T10:00:00Z',
    },
    {
      id: 11,
      projectId: 1,
      userId: 'user-2',
      email: 'member@example.com',
      displayName: 'Member',
      role: 'member',
      joinedAtUtc: '2026-12-17T10:05:00Z',
      updatedAtUtc: '2026-12-17T10:05:00Z',
    },
  ];

  beforeEach(async () => {
    projectServiceSpy = jasmine.createSpyObj<ProjectService>('ProjectService', [
      'getProjects',
      'getProject',
      'createProject',
      'updateProject',
      'archiveProject',
      'restoreProject',
      'getMembers',
      'addMember',
      'updateMemberRole',
      'removeMember',
    ]);

    projectServiceSpy.getProjects.and.returnValue(of([ownerProject, viewerProject]));
    projectServiceSpy.getMembers.and.returnValue(of(sampleMembers));
    projectServiceSpy.createProject.and.returnValue(of(ownerProject));
    projectServiceSpy.archiveProject.and.returnValue(
      of({ ...ownerProject, status: 'archived', archivedAtUtc: '2026-12-17T12:00:00Z' })
    );

    await TestBed.configureTestingModule({
      imports: [ProjectsShellComponent],
      providers: [provideRouter([]), { provide: ProjectService, useValue: projectServiceSpy }],
    }).compileComponents();

    fixture = TestBed.createComponent(ProjectsShellComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('loads projects on init', () => {
    expect(projectServiceSpy.getProjects).toHaveBeenCalledWith(false);
    expect(component.projects().length).toBe(2);
  });

  it('allows owner to edit and manage members, but restricts viewer', () => {
    component.selectProject(ownerProject);
    fixture.detectChanges();
    expect(component.canManageSelected()).toBeTrue();
    expect(component.canEditSelected()).toBeTrue();

    component.selectProject(viewerProject);
    fixture.detectChanges();
    expect(component.canManageSelected()).toBeFalse();
    expect(component.canEditSelected()).toBeFalse();
  });

  it('archives selected project when owner triggers archive', () => {
    component.selectProject(ownerProject);
    component.archiveSelected();

    expect(projectServiceSpy.archiveProject).toHaveBeenCalledWith(1);
    expect(component.selectedProject()?.status).toBe('archived');
    expect(component.canEditSelected()).toBeFalse();
  });
});
