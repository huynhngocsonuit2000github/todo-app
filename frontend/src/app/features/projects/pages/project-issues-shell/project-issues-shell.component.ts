import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';

import {
  CreateIssueRequest,
  IssueDto,
  IssueHistoryDto,
  IssuePriority,
  IssueStatus,
  IssueType,
  UpdateIssueRequest,
} from '../../../../core/models/issue.models';
import { ProjectDto, ProjectMemberDto } from '../../../../core/models/project.models';
import { IssueService } from '../../../../core/services/issue.service';
import { ProjectService } from '../../../../core/services/project.service';

@Component({
  selector: 'app-project-issues-shell',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <div class="mx-auto max-w-7xl px-4 py-6 sm:px-6 lg:px-8">
      <div class="mb-6 flex flex-wrap items-center justify-between gap-4">
        <div>
          <a routerLink="/projects" class="text-sm font-medium text-indigo-600 hover:text-indigo-500">
            &larr; Back to Projects
          </a>
          <h1 class="mt-1 text-2xl font-bold tracking-tight">
            {{ project()?.name ?? 'Project' }} &mdash; Issues
          </h1>
          @if (project()) {
            <p class="text-sm text-gray-500">Key: {{ project()!.key }} &bull; Role: {{ project()!.currentUserRole }}</p>
          }
        </div>
        @if (canEdit()) {
          <button
            type="button"
            (click)="openCreateForm()"
            class="rounded-md bg-indigo-600 px-4 py-2 text-sm font-semibold text-white shadow-sm hover:bg-indigo-500"
          >
            New Issue
          </button>
        }
      </div>

      @if (errorMessage()) {
        <div class="mb-4 rounded-md border border-red-200 bg-red-50 p-3 text-sm text-red-700" role="alert">
          {{ errorMessage() }}
        </div>
      }

      <!-- Filters -->
      <div class="mb-6 grid grid-cols-1 gap-3 rounded-lg border border-gray-200 bg-white p-4 shadow-sm sm:grid-cols-2 lg:grid-cols-5">
        <input
          type="search"
          [(ngModel)]="searchTerm"
          (ngModelChange)="loadIssues()"
          placeholder="Search key, title, description..."
          aria-label="Search issues"
          class="rounded-md border border-gray-300 px-3 py-2 text-sm"
        />
        <select [(ngModel)]="filterType" (ngModelChange)="loadIssues()" aria-label="Filter by type" class="rounded-md border border-gray-300 px-3 py-2 text-sm">
          <option value="">All Types</option>
          <option value="epic">Epic</option>
          <option value="story">Story</option>
          <option value="task">Task</option>
          <option value="bug">Bug</option>
          <option value="subtask">Subtask</option>
        </select>
        <select [(ngModel)]="filterStatus" (ngModelChange)="loadIssues()" aria-label="Filter by status" class="rounded-md border border-gray-300 px-3 py-2 text-sm">
          <option value="">All Statuses</option>
          <option value="toDo">To Do</option>
          <option value="inProgress">In Progress</option>
          <option value="done">Done</option>
        </select>
        <select [(ngModel)]="filterAssignee" (ngModelChange)="loadIssues()" aria-label="Filter by assignee" class="rounded-md border border-gray-300 px-3 py-2 text-sm">
          <option value="">All Assignees</option>
          <option value="unassigned">Unassigned</option>
          @for (member of members(); track member.userId) {
            <option [value]="member.userId">{{ member.displayName }}</option>
          }
        </select>
        <label class="flex items-center gap-2 text-sm text-gray-700">
          <input type="checkbox" [(ngModel)]="includeArchived" (ngModelChange)="loadIssues()" />
          Include archived
        </label>
      </div>

      <div class="grid grid-cols-1 gap-6 lg:grid-cols-3">
        <!-- Issue List -->
        <div class="lg:col-span-2">
          @if (loading()) {
            <p class="text-sm text-gray-500">Loading issues...</p>
          } @else if (issues().length === 0) {
            <div class="rounded-lg border border-dashed border-gray-300 p-8 text-center text-sm text-gray-500">
              No issues match the current filters.
            </div>
          } @else {
            <div class="divide-y divide-gray-200 overflow-hidden rounded-lg border border-gray-200 bg-white shadow-sm">
              @for (issue of issues(); track issue.id) {
                <button
                  type="button"
                  (click)="selectIssue(issue)"
                  class="flex w-full items-center justify-between gap-4 px-4 py-3 text-left hover:bg-gray-50"
                  [class.bg-indigo-50]="selectedIssue()?.id === issue.id"
                >
                  <div class="min-w-0 flex-1">
                    <div class="flex items-center gap-2 text-xs text-gray-500">
                      <span class="font-mono font-semibold text-indigo-700">{{ issue.key }}</span>
                      <span class="rounded bg-gray-100 px-1.5 py-0.5 uppercase">{{ issue.type }}</span>
                      @if (issue.parentIssueKey) {
                        <span>&larr; {{ issue.parentIssueKey }}</span>
                      }
                      @if (issue.isArchived) {
                        <span class="rounded bg-amber-100 px-1.5 py-0.5 text-amber-800">Archived</span>
                      }
                    </div>
                    <p class="mt-1 truncate text-sm font-medium text-gray-900">{{ issue.title }}</p>
                  </div>
                  <div class="flex shrink-0 items-center gap-2 text-xs">
                    <span class="rounded-full bg-gray-100 px-2.5 py-1 font-medium text-gray-700">{{ issue.status }}</span>
                    <span class="text-gray-500">{{ issue.assigneeDisplayName ?? 'Unassigned' }}</span>
                  </div>
                </button>
              }
            </div>
          }
        </div>

        <!-- Detail / Form Panel -->
        <div class="rounded-lg border border-gray-200 bg-white p-4 shadow-sm">
          @if (showForm()) {
            <h2 class="mb-4 text-lg font-semibold">{{ editingIssue() ? 'Edit ' + editingIssue()!.key : 'Create Issue' }}</h2>
            <form (ngSubmit)="saveIssue()" class="space-y-3">
              <div>
                <label class="block text-xs font-medium text-gray-700">Type</label>
                <select [(ngModel)]="formType" name="type" class="mt-1 w-full rounded-md border border-gray-300 px-3 py-2 text-sm">
                  <option value="epic">Epic</option>
                  <option value="story">Story</option>
                  <option value="task">Task</option>
                  <option value="bug">Bug</option>
                  <option value="subtask">Subtask</option>
                </select>
              </div>
              <div>
                <label class="block text-xs font-medium text-gray-700">Title</label>
                <input type="text" [(ngModel)]="formTitle" name="title" required maxlength="200" class="mt-1 w-full rounded-md border border-gray-300 px-3 py-2 text-sm" />
              </div>
              <div>
                <label class="block text-xs font-medium text-gray-700">Description</label>
                <textarea [(ngModel)]="formDescription" name="description" rows="3" maxlength="4000" class="mt-1 w-full rounded-md border border-gray-300 px-3 py-2 text-sm"></textarea>
              </div>
              <div class="grid grid-cols-2 gap-3">
                <div>
                  <label class="block text-xs font-medium text-gray-700">Status</label>
                  <select [(ngModel)]="formStatus" name="status" class="mt-1 w-full rounded-md border border-gray-300 px-3 py-2 text-sm">
                    <option value="toDo">To Do</option>
                    <option value="inProgress">In Progress</option>
                    <option value="done">Done</option>
                  </select>
                </div>
                <div>
                  <label class="block text-xs font-medium text-gray-700">Priority</label>
                  <select [(ngModel)]="formPriority" name="priority" class="mt-1 w-full rounded-md border border-gray-300 px-3 py-2 text-sm">
                    <option value="low">Low</option>
                    <option value="medium">Medium</option>
                    <option value="high">High</option>
                    <option value="critical">Critical</option>
                  </select>
                </div>
              </div>
              <div>
                <label class="block text-xs font-medium text-gray-700">Assignee</label>
                <select [(ngModel)]="formAssigneeUserId" name="assigneeUserId" class="mt-1 w-full rounded-md border border-gray-300 px-3 py-2 text-sm">
                  <option [ngValue]="null">Unassigned</option>
                  @for (member of members(); track member.userId) {
                    <option [ngValue]="member.userId">{{ member.displayName }} ({{ member.role }})</option>
                  }
                </select>
              </div>
              <div>
                <label class="block text-xs font-medium text-gray-700">Parent Issue</label>
                <select [(ngModel)]="formParentIssueId" name="parentIssueId" class="mt-1 w-full rounded-md border border-gray-300 px-3 py-2 text-sm">
                  <option [ngValue]="null">None</option>
                  @for (candidate of eligibleParents(); track candidate.id) {
                    <option [ngValue]="candidate.id">{{ candidate.key }} &mdash; {{ candidate.title }}</option>
                  }
                </select>
              </div>
              <div>
                <label class="block text-xs font-medium text-gray-700">Story Points</label>
                <input type="number" [(ngModel)]="formStoryPoints" name="storyPoints" min="0" max="100" class="mt-1 w-full rounded-md border border-gray-300 px-3 py-2 text-sm" />
              </div>
              <div class="flex justify-end gap-2 pt-2">
                <button type="button" (click)="cancelForm()" class="rounded-md border border-gray-300 px-3 py-1.5 text-sm">Cancel</button>
                <button type="submit" class="rounded-md bg-indigo-600 px-3 py-1.5 text-sm font-semibold text-white">Save</button>
              </div>
            </form>
          } @else if (selectedIssue()) {
            <div class="space-y-3">
              <div class="flex items-start justify-between gap-2">
                <div>
                  <span class="font-mono text-xs font-semibold text-indigo-700">{{ selectedIssue()!.key }}</span>
                  <h2 class="text-lg font-semibold">{{ selectedIssue()!.title }}</h2>
                </div>
                @if (canEdit() && !selectedIssue()!.isArchived) {
                  <div class="flex gap-2">
                    <button type="button" (click)="openEditForm(selectedIssue()!)" class="rounded border border-gray-300 px-2.5 py-1 text-xs font-medium">Edit</button>
                    <button type="button" (click)="archiveSelected()" class="rounded border border-amber-300 bg-amber-50 px-2.5 py-1 text-xs font-medium text-amber-800">Archive</button>
                  </div>
                }
              </div>
              <p class="text-sm text-gray-700 whitespace-pre-wrap">{{ selectedIssue()!.description || 'No description provided.' }}</p>
              <dl class="grid grid-cols-2 gap-2 border-t border-gray-100 pt-3 text-xs">
                <dt class="text-gray-500">Type</dt><dd class="font-medium uppercase">{{ selectedIssue()!.type }}</dd>
                <dt class="text-gray-500">Status</dt><dd class="font-medium">{{ selectedIssue()!.status }}</dd>
                <dt class="text-gray-500">Priority</dt><dd class="font-medium uppercase">{{ selectedIssue()!.priority }}</dd>
                <dt class="text-gray-500">Reporter</dt><dd class="font-medium">{{ selectedIssue()!.reporterDisplayName }}</dd>
                <dt class="text-gray-500">Assignee</dt><dd class="font-medium">{{ selectedIssue()!.assigneeDisplayName ?? 'Unassigned' }}</dd>
                <dt class="text-gray-500">Story Points</dt><dd class="font-medium">{{ selectedIssue()!.storyPoints ?? '—' }}</dd>
              </dl>
              <div class="border-t border-gray-100 pt-3">
                <h3 class="mb-2 text-xs font-semibold uppercase tracking-wide text-gray-500">History</h3>
                @for (entry of history(); track entry.id) {
                  <div class="mb-1.5 text-xs text-gray-600">
                    <span class="font-medium text-gray-900">{{ entry.actorDisplayName }}</span>
                    {{ entry.action }}
                    @if (entry.fieldName) {
                      <span>({{ entry.fieldName }}: {{ entry.oldValue ?? 'none' }} &rarr; {{ entry.newValue ?? 'none' }})</span>
                    }
                  </div>
                }
              </div>
            </div>
          } @else {
            <p class="text-sm text-gray-500">Select an issue to view details or create a new issue.</p>
          }
        </div>
      </div>
    </div>
  `,
})
export class ProjectIssuesShellComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly projectService = inject(ProjectService);
  private readonly issueService = inject(IssueService);

  readonly projectId = signal<number>(0);
  readonly project = signal<ProjectDto | null>(null);
  readonly members = signal<ProjectMemberDto[]>([]);
  readonly issues = signal<IssueDto[]>([]);
  readonly selectedIssue = signal<IssueDto | null>(null);
  readonly history = signal<IssueHistoryDto[]>([]);
  readonly loading = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);

  readonly showForm = signal<boolean>(false);
  readonly editingIssue = signal<IssueDto | null>(null);

  readonly canEdit = computed(() => {
    const role = this.project()?.currentUserRole;
    return role === 'owner' || role === 'admin' || role === 'member';
  });

  readonly eligibleParents = computed(() => {
    const currentId = this.editingIssue()?.id;
    return this.issues().filter((i) => i.id !== currentId && !i.isArchived);
  });

  searchTerm = '';
  filterType: IssueType | '' = '';
  filterStatus: IssueStatus | '' = '';
  filterAssignee = '';
  includeArchived = false;

  formType: IssueType = 'task';
  formTitle = '';
  formDescription = '';
  formStatus: IssueStatus = 'toDo';
  formPriority: IssuePriority = 'medium';
  formAssigneeUserId: string | null = null;
  formParentIssueId: number | null = null;
  formStoryPoints: number | null = null;

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('projectId'));
    if (!Number.isFinite(id) || id <= 0) {
      this.errorMessage.set('Invalid project ID.');
      return;
    }

    this.projectId.set(id);
    this.projectService.getProject(id).subscribe({
      next: (proj) => this.project.set(proj),
      error: () => this.errorMessage.set('Project could not be loaded.'),
    });
    this.projectService.getMembers(id).subscribe({
      next: (members) => this.members.set(members),
    });
    this.loadIssues();
  }

  loadIssues(): void {
    const id = this.projectId();
    if (!id) {
      return;
    }

    this.loading.set(true);
    this.issueService
      .getIssues(id, {
        search: this.searchTerm,
        type: this.filterType,
        status: this.filterStatus,
        assigneeUserId: this.filterAssignee,
        includeArchived: this.includeArchived,
      })
      .subscribe({
        next: (list) => {
          this.issues.set(list);
          this.loading.set(false);
        },
        error: () => {
          this.errorMessage.set('Failed to load issues.');
          this.loading.set(false);
        },
      });
  }

  selectIssue(issue: IssueDto): void {
    this.showForm.set(false);
    this.selectedIssue.set(issue);
    this.issueService.getIssueHistory(this.projectId(), issue.id).subscribe({
      next: (entries) => this.history.set(entries),
    });
  }

  openCreateForm(): void {
    this.editingIssue.set(null);
    this.formType = 'task';
    this.formTitle = '';
    this.formDescription = '';
    this.formStatus = 'toDo';
    this.formPriority = 'medium';
    this.formAssigneeUserId = null;
    this.formParentIssueId = null;
    this.formStoryPoints = null;
    this.errorMessage.set(null);
    this.showForm.set(true);
  }

  openEditForm(issue: IssueDto): void {
    this.editingIssue.set(issue);
    this.formType = issue.type;
    this.formTitle = issue.title;
    this.formDescription = issue.description ?? '';
    this.formStatus = issue.status;
    this.formPriority = issue.priority;
    this.formAssigneeUserId = issue.assigneeUserId;
    this.formParentIssueId = issue.parentIssueId;
    this.formStoryPoints = issue.storyPoints;
    this.errorMessage.set(null);
    this.showForm.set(true);
  }

  cancelForm(): void {
    this.showForm.set(false);
    this.editingIssue.set(null);
  }

  saveIssue(): void {
    const title = this.formTitle.trim();
    if (!title) {
      this.errorMessage.set('Issue title is required.');
      return;
    }

    const editing = this.editingIssue();
    if (editing) {
      const request: UpdateIssueRequest = {
        type: this.formType,
        title,
        description: this.formDescription.trim() || null,
        status: this.formStatus,
        priority: this.formPriority,
        assigneeUserId: this.formAssigneeUserId,
        parentIssueId: this.formParentIssueId,
        storyPoints: this.formStoryPoints,
        version: editing.version,
      };
      this.issueService.updateIssue(this.projectId(), editing.id, request).subscribe({
        next: (updated) => {
          this.showForm.set(false);
          this.loadIssues();
          this.selectIssue(updated);
        },
        error: (err) => this.errorMessage.set(err?.error?.detail ?? 'Failed to update issue.'),
      });
    } else {
      const request: CreateIssueRequest = {
        type: this.formType,
        title,
        description: this.formDescription.trim() || null,
        status: this.formStatus,
        priority: this.formPriority,
        assigneeUserId: this.formAssigneeUserId,
        parentIssueId: this.formParentIssueId,
        storyPoints: this.formStoryPoints,
      };
      this.issueService.createIssue(this.projectId(), request).subscribe({
        next: (created) => {
          this.showForm.set(false);
          this.loadIssues();
          this.selectIssue(created);
        },
        error: (err) => this.errorMessage.set(err?.error?.detail ?? 'Failed to create issue.'),
      });
    }
  }

  archiveSelected(): void {
    const issue = this.selectedIssue();
    if (!issue) {
      return;
    }
    this.issueService.archiveIssue(this.projectId(), issue.id, issue.version).subscribe({
      next: (archived) => {
        this.loadIssues();
        this.selectIssue(archived);
      },
      error: (err) => this.errorMessage.set(err?.error?.detail ?? 'Failed to archive issue.'),
    });
  }
}
