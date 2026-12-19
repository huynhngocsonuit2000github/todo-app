import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';

import {
  ProjectDto,
  ProjectMemberDto,
  ProjectRole,
} from '../../../../core/models/project.models';
import { ProjectService } from '../../../../core/services/project.service';

@Component({
  selector: 'app-projects-shell',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <section class="projects-shell">
      <header class="projects-header">
        <div>
          <h1>Projects</h1>
          <p class="subtitle">Private project workspaces and role-based member access.</p>
        </div>
        <label class="archive-toggle">
          <input
            type="checkbox"
            [ngModel]="includeArchived()"
            (ngModelChange)="toggleIncludeArchived($event)"
          />
          Show archived
        </label>
      </header>

      @if (errorMessage()) {
        <div class="alert alert-error" role="alert">{{ errorMessage() }}</div>
      }

      <div class="projects-grid">
        <aside class="projects-sidebar">
          <form class="card create-form" (ngSubmit)="createProject()">
            <h2>New Project</h2>
            <label>
              <span>Name</span>
              <input
                type="text"
                name="createName"
                [(ngModel)]="createName"
                placeholder="e.g. Core Platform"
                required
                maxlength="120"
              />
            </label>
            <label>
              <span>Key</span>
              <input
                type="text"
                name="createKey"
                [(ngModel)]="createKey"
                placeholder="e.g. CORE"
                required
                maxlength="16"
              />
            </label>
            <label>
              <span>Description</span>
              <textarea
                name="createDescription"
                [(ngModel)]="createDescription"
                rows="2"
                maxlength="2000"
                placeholder="Optional project summary"
              ></textarea>
            </label>
            <button type="submit" [disabled]="saving()">Create Project</button>
          </form>

          <div class="card project-list">
            <h2>Your Projects ({{ projects().length }})</h2>
            @if (loading()) {
              <p class="muted">Loading projects...</p>
            } @else if (projects().length === 0) {
              <p class="muted">No projects found.</p>
            } @else {
              <ul>
                @for (project of projects(); track project.id) {
                  <li>
                    <button
                      type="button"
                      class="project-item"
                      [class.selected]="selectedProject()?.id === project.id"
                      (click)="selectProject(project)"
                    >
                      <span class="project-key">{{ project.key }}</span>
                      <span class="project-name">{{ project.name }}</span>
                      <span class="badge">{{ project.currentUserRole }}</span>
                      @if (project.status === 'archived') {
                        <span class="badge archived">archived</span>
                      }
                    </button>
                  </li>
                }
              </ul>
            }
          </div>
        </aside>

        <main class="project-detail" data-design-region="primaryCard">
          @if (selectedProject(); as project) {
            <div class="card">
              <div class="detail-header">
                <div>
                  <span class="project-key">{{ project.key }}</span>
                  <h2>{{ project.name }}</h2>
                  <p class="muted">
                    Role: <strong>{{ project.currentUserRole }}</strong> · Status:
                    <strong>{{ project.status }}</strong>
                  </p>
                </div>
                @if (canManageSelected()) {
                  <div class="actions">
                    @if (project.status === 'active') {
                      <button type="button" class="secondary" (click)="archiveSelected()" [disabled]="saving()">
                        Archive
                      </button>
                    } @else {
                      <button type="button" class="secondary" (click)="restoreSelected()" [disabled]="saving()">
                        Restore
                      </button>
                    }
                  </div>
                }
              </div>

              <nav class="workspace-links" aria-label="Selected project views">
                <a class="workspace-link" [routerLink]="['/projects', project.id, 'reports']">
                  Dashboard &amp; Reports
                </a>
                <a class="workspace-link" [routerLink]="['/projects', project.id, 'issues']">
                  Issues
                </a>
                <a class="workspace-link" [routerLink]="['/projects', project.id, 'backlog']">
                  Backlog &amp; Sprints
                </a>
                <a class="workspace-link" [routerLink]="['/projects', project.id, 'board']">
                  Board
                </a>
              </nav>

              @if (canEditSelected()) {
                <form class="edit-form" (ngSubmit)="saveProject()">
                  <label>
                    <span>Project Name</span>
                    <input type="text" name="editName" [(ngModel)]="editName" required maxlength="120" />
                  </label>
                  <label>
                    <span>Description</span>
                    <textarea
                      name="editDescription"
                      [(ngModel)]="editDescription"
                      rows="3"
                      maxlength="2000"
                    ></textarea>
                  </label>
                  <button type="submit" [disabled]="saving()">Save Changes</button>
                </form>
              } @else if (project.description) {
                <p class="description">{{ project.description }}</p>
              }
            </div>

            <div class="card members-card">
              <h3>Members ({{ members().length }})</h3>

              @if (canEditSelected()) {
                <form class="add-member-form" (ngSubmit)="addMember()">
                  <input
                    type="email"
                    name="memberEmail"
                    [(ngModel)]="memberEmail"
                    placeholder="user@example.com"
                    required
                  />
                  <select name="memberRole" [(ngModel)]="memberRole">
                    <option value="admin">Admin</option>
                    <option value="member">Member</option>
                    <option value="viewer">Viewer</option>
                  </select>
                  <button type="submit" [disabled]="saving()">Add Member</button>
                </form>
              }

              <ul class="member-list">
                @for (member of members(); track member.id) {
                  <li class="member-row">
                    <div>
                      <strong>{{ member.displayName || member.email }}</strong>
                      <span class="muted">{{ member.email }}</span>
                    </div>
                    <div class="member-actions">
                      @if (canEditSelected() && member.role !== 'owner') {
                        <select
                          [ngModel]="member.role"
                          (ngModelChange)="changeMemberRole(member, $event)"
                          [disabled]="saving()"
                        >
                          <option value="admin">Admin</option>
                          <option value="member">Member</option>
                          <option value="viewer">Viewer</option>
                        </select>
                        <button
                          type="button"
                          class="danger"
                          (click)="removeMember(member)"
                          [disabled]="saving()"
                        >
                          Remove
                        </button>
                      } @else {
                        <span class="badge">{{ member.role }}</span>
                      }
                    </div>
                  </li>
                }
              </ul>
            </div>
          } @else {
            <div class="card empty-state">
              <h2 style="margin:0;font-size:1.125rem">Project Management Workspace</h2>
              <p class="muted" style="margin:0">Select a project from the left or create a new project to organize Epics, Stories, Tasks, Bugs, Sprints, and Kanban boards.</p>
              <div class="workspace-capabilities">
                <div class="cap-item">
                  <strong>Issues &amp; Hierarchy</strong>
                  <span class="muted">Track Epics, Stories, Tasks, Bugs, and Subtasks with comments &amp; dependencies.</span>
                </div>
                <div class="cap-item">
                  <strong>Backlog &amp; Sprints</strong>
                  <span class="muted">Prioritize backlog items, plan sprints, and roll over unfinished work cleanly.</span>
                </div>
                <div class="cap-item">
                  <strong>Kanban &amp; Reports</strong>
                  <span class="muted">Filter by assignee, priority, or type and monitor sprint progress in real time.</span>
                </div>
              </div>
            </div>
          }
        </main>
      </div>
    </section>
  `,
  styles: `
    .projects-shell {
      display: flex;
      flex-direction: column;
      gap: 1.25rem;
      padding: 1.25rem;
    }
    .projects-header {
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 1rem;
      flex-wrap: wrap;
    }
    .projects-grid {
      display: grid;
      grid-template-columns: minmax(260px, 340px) 1fr;
      gap: 1.25rem;
      align-items: start;
    }
    @media (max-width: 860px) {
      .projects-grid {
        grid-template-columns: 1fr;
      }
    }
    .card {
      background: var(--bg-surface);
      border: 1px solid var(--border-color);
      border-radius: var(--radius-lg, 0.75rem);
      padding: 1.125rem;
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
      box-shadow: var(--shadow-sm);
    }
    .workspace-capabilities {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
      gap: 0.75rem;
      margin-top: 0.35rem;
    }
    .cap-item {
      padding: 0.85rem;
      border-radius: 0.625rem;
      border: 1px solid var(--border-color);
      background: var(--bg-subtle);
      display: flex;
      flex-direction: column;
      gap: 0.25rem;
      font-size: 0.875rem;
    }
    .workspace-links {
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem;
    }
    .workspace-link {
      display: inline-flex;
      align-items: center;
      padding: 0.35rem 0.7rem;
      border-radius: 0.45rem;
      border: 1px solid var(--border-color, #cbd5e1);
      color: var(--accent-primary, #2563eb);
      font-size: 0.85rem;
      font-weight: 600;
      text-decoration: none;
    }
    .workspace-link:hover {
      background: var(--accent-soft, #eff6ff);
    }
    .projects-sidebar,
    .project-detail {
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
    .create-form label,
    .edit-form label {
      display: flex;
      flex-direction: column;
      gap: 0.25rem;
      font-size: 0.875rem;
    }
    input,
    textarea,
    select {
      padding: 0.5rem 0.65rem;
      border-radius: 0.5rem;
      border: 1px solid var(--border-strong, var(--border-color));
      background: var(--bg-surface-elevated, var(--bg-surface));
      color: var(--text-primary);
    }
    button {
      padding: 0.5rem 0.9rem;
      border-radius: 0.5rem;
      border: none;
      cursor: pointer;
      background: var(--accent-primary, #2563eb);
      color: #fff;
      font-weight: 500;
    }
    button.secondary {
      background: var(--surface-muted, #475569);
    }
    button.danger {
      background: #dc2626;
    }
    .project-list ul,
    .member-list {
      list-style: none;
      padding: 0;
      margin: 0;
      display: flex;
      flex-direction: column;
      gap: 0.5rem;
    }
    .project-item {
      width: 100%;
      display: flex;
      align-items: center;
      gap: 0.5rem;
      text-align: left;
      background: transparent;
      color: inherit;
      border: 1px solid var(--border-subtle, #e2e8f0);
    }
    .project-item.selected {
      border-color: var(--accent-primary, #2563eb);
    }
    .project-key {
      font-family: monospace;
      font-weight: 700;
      font-size: 0.8rem;
      padding: 0.15rem 0.4rem;
      border-radius: 0.35rem;
      background: rgba(37, 99, 235, 0.12);
    }
    .badge {
      margin-left: auto;
      font-size: 0.75rem;
      text-transform: capitalize;
      padding: 0.15rem 0.45rem;
      border-radius: 999px;
      border: 1px solid var(--border-subtle, #cbd5e1);
    }
    .detail-header,
    .member-row {
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 0.75rem;
      flex-wrap: wrap;
    }
    .add-member-form {
      display: flex;
      gap: 0.5rem;
      flex-wrap: wrap;
    }
    .member-actions {
      display: flex;
      gap: 0.5rem;
      align-items: center;
    }
    .alert-error {
      padding: 0.75rem 1rem;
      border-radius: 0.5rem;
      background: rgba(220, 38, 38, 0.12);
      color: #b91c1c;
    }
    .muted {
      opacity: 0.75;
      font-size: 0.875rem;
    }
  `,
})
export class ProjectsShellComponent implements OnInit {
  private readonly projectService = inject(ProjectService);

  readonly projects = signal<ProjectDto[]>([]);
  readonly selectedProject = signal<ProjectDto | null>(null);
  readonly members = signal<ProjectMemberDto[]>([]);
  readonly loading = signal(false);
  readonly saving = signal(false);
  readonly includeArchived = signal(false);
  readonly errorMessage = signal<string | null>(null);

  readonly canManageSelected = computed(() => {
    const project = this.selectedProject();
    return project !== null && (project.currentUserRole === 'owner' || project.currentUserRole === 'admin');
  });

  readonly canEditSelected = computed(() => {
    const project = this.selectedProject();
    return this.canManageSelected() && project?.status === 'active';
  });

  createName = '';
  createKey = '';
  createDescription = '';

  editName = '';
  editDescription = '';

  memberEmail = '';
  memberRole: Exclude<ProjectRole, 'owner'> = 'member';

  ngOnInit(): void {
    this.loadProjects();
  }

  toggleIncludeArchived(value: boolean): void {
    this.includeArchived.set(value);
    this.loadProjects();
  }

  loadProjects(): void {
    this.loading.set(true);
    this.errorMessage.set(null);
    this.projectService.getProjects(this.includeArchived()).subscribe({
      next: (items) => {
        this.projects.set(items);
        this.loading.set(false);
        const current = this.selectedProject();
        if (current) {
          const updated = items.find((p) => p.id === current.id) ?? null;
          if (updated) {
            this.selectProject(updated);
          } else {
            this.selectedProject.set(null);
            this.members.set([]);
          }
        }
      },
      error: () => {
        this.loading.set(false);
        this.errorMessage.set('Failed to load projects.');
      },
    });
  }

  selectProject(project: ProjectDto): void {
    this.selectedProject.set(project);
    this.editName = project.name;
    this.editDescription = project.description ?? '';
    this.loadMembers(project.id);
  }

  createProject(): void {
    if (!this.createName.trim() || !this.createKey.trim()) {
      return;
    }

    this.saving.set(true);
    this.errorMessage.set(null);
    this.projectService
      .createProject({
        name: this.createName.trim(),
        key: this.createKey.trim().toUpperCase(),
        description: this.createDescription.trim() || null,
      })
      .subscribe({
        next: (created) => {
          this.createName = '';
          this.createKey = '';
          this.createDescription = '';
          this.saving.set(false);
          this.projects.update((list) => [...list, created]);
          this.selectProject(created);
        },
        error: (err) => {
          this.saving.set(false);
          this.errorMessage.set(err?.error?.detail ?? 'Failed to create project.');
        },
      });
  }

  saveProject(): void {
    const project = this.selectedProject();
    if (!project || !this.editName.trim()) {
      return;
    }

    this.saving.set(true);
    this.errorMessage.set(null);
    this.projectService
      .updateProject(project.id, {
        name: this.editName.trim(),
        description: this.editDescription.trim() || null,
      })
      .subscribe({
        next: (updated) => {
          this.saving.set(false);
          this.replaceProject(updated);
        },
        error: (err) => {
          this.saving.set(false);
          this.errorMessage.set(err?.error?.detail ?? 'Failed to update project.');
        },
      });
  }

  archiveSelected(): void {
    const project = this.selectedProject();
    if (!project) {
      return;
    }

    this.saving.set(true);
    this.projectService.archiveProject(project.id).subscribe({
      next: (updated) => {
        this.saving.set(false);
        this.replaceProject(updated);
      },
      error: (err) => {
        this.saving.set(false);
        this.errorMessage.set(err?.error?.detail ?? 'Failed to archive project.');
      },
    });
  }

  restoreSelected(): void {
    const project = this.selectedProject();
    if (!project) {
      return;
    }

    this.saving.set(true);
    this.projectService.restoreProject(project.id).subscribe({
      next: (updated) => {
        this.saving.set(false);
        this.replaceProject(updated);
      },
      error: (err) => {
        this.saving.set(false);
        this.errorMessage.set(err?.error?.detail ?? 'Failed to restore project.');
      },
    });
  }

  addMember(): void {
    const project = this.selectedProject();
    if (!project || !this.memberEmail.trim()) {
      return;
    }

    this.saving.set(true);
    this.errorMessage.set(null);
    this.projectService
      .addMember(project.id, {
        email: this.memberEmail.trim(),
        role: this.memberRole,
      })
      .subscribe({
        next: (added) => {
          this.saving.set(false);
          this.memberEmail = '';
          this.members.update((list) => [...list, added]);
        },
        error: (err) => {
          this.saving.set(false);
          this.errorMessage.set(err?.error?.detail ?? 'Failed to add member.');
        },
      });
  }

  changeMemberRole(member: ProjectMemberDto, role: Exclude<ProjectRole, 'owner'>): void {
    const project = this.selectedProject();
    if (!project) {
      return;
    }

    this.saving.set(true);
    this.projectService.updateMemberRole(project.id, member.id, { role }).subscribe({
      next: (updated) => {
        this.saving.set(false);
        this.members.update((list) => list.map((m) => (m.id === updated.id ? updated : m)));
      },
      error: (err) => {
        this.saving.set(false);
        this.errorMessage.set(err?.error?.detail ?? 'Failed to update member role.');
      },
    });
  }

  removeMember(member: ProjectMemberDto): void {
    const project = this.selectedProject();
    if (!project) {
      return;
    }

    this.saving.set(true);
    this.projectService.removeMember(project.id, member.id).subscribe({
      next: () => {
        this.saving.set(false);
        this.members.update((list) => list.filter((m) => m.id !== member.id));
      },
      error: (err) => {
        this.saving.set(false);
        this.errorMessage.set(err?.error?.detail ?? 'Failed to remove member.');
      },
    });
  }

  private loadMembers(projectId: number): void {
    this.projectService.getMembers(projectId).subscribe({
      next: (items) => this.members.set(items),
      error: () => this.members.set([]),
    });
  }

  private replaceProject(updated: ProjectDto): void {
    this.selectedProject.set(updated);
    this.projects.update((list) => list.map((p) => (p.id === updated.id ? updated : p)));
  }
}
