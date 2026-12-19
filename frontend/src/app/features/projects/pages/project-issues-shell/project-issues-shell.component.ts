import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';

import {
  CreateIssueRequest,
  IssueCommentDto,
  IssueDto,
  IssueHistoryDto,
  IssueLinkDto,
  IssueLinkType,
  IssuePriority,
  IssueStatus,
  IssueType,
  UpdateIssueRequest,
} from '../../../../core/models/issue.models';
import { ProjectDto, ProjectMemberDto } from '../../../../core/models/project.models';
import { AuthService } from '../../../../core/services/auth.service';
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
          <div class="flex flex-wrap items-center gap-3 text-sm font-medium text-indigo-600">
            <a routerLink="/projects" class="hover:text-indigo-500">
              &larr; Back to Projects
            </a>
            <span aria-hidden="true" class="text-gray-300">|</span>
            <a [routerLink]="['/projects', projectId(), 'backlog']" class="hover:text-indigo-500">
              Backlog &amp; Sprints
            </a>
            <span aria-hidden="true" class="text-gray-300">|</span>
            <a [routerLink]="['/projects', projectId(), 'board']" class="hover:text-indigo-500">
              Board
            </a>
            <span aria-hidden="true" class="text-gray-300">|</span>
            <a [routerLink]="['/projects', projectId(), 'reports']" class="hover:text-indigo-500">
              Dashboard &amp; Reports
            </a>
          </div>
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
                <div class="mb-2 flex items-center justify-between">
                  <h3 class="text-xs font-semibold uppercase tracking-wide text-gray-500">Links &amp; Dependencies</h3>
                  @if (unfinishedBlockerCount() > 0) {
                    <span class="rounded-full bg-red-100 px-2 py-0.5 text-[11px] font-semibold text-red-700" data-testid="unfinished-blocker-badge">
                      Blocked by {{ unfinishedBlockerCount() }} unfinished
                    </span>
                  }
                </div>
                @if (linkErrorMessage()) {
                  <div class="mb-2 rounded border border-red-200 bg-red-50 px-2.5 py-1.5 text-xs text-red-700" role="alert">
                    {{ linkErrorMessage() }}
                  </div>
                }
                @for (link of links(); track link.id) {
                  <div class="mb-1.5 flex items-center justify-between gap-2 rounded border border-gray-100 bg-gray-50 px-2.5 py-1.5 text-xs">
                    <div class="min-w-0">
                      <span class="font-medium text-gray-600">{{ formatLinkRelation(link.relationType) }}</span>
                      <span class="ml-1.5 font-mono font-semibold text-indigo-700">{{ link.linkedIssueKey }}</span>
                      <span class="ml-1 text-gray-800">{{ link.linkedIssueTitle }}</span>
                      <span class="ml-1.5 text-[11px] text-gray-500">({{ link.linkedIssueStatus }})</span>
                      @if (link.isUnfinishedBlocker) {
                        <span class="ml-1.5 rounded bg-amber-100 px-1.5 py-0.5 text-[10px] font-semibold text-amber-800">Unfinished blocker</span>
                      }
                    </div>
                    @if (canEdit() && !selectedIssue()!.isArchived) {
                      <button
                        type="button"
                        (click)="removeIssueLink(link.id)"
                        class="shrink-0 text-xs font-medium text-red-600 hover:text-red-800"
                      >
                        Remove
                      </button>
                    }
                  </div>
                } @empty {
                  <p class="mb-2 text-xs text-gray-400">No linked issues.</p>
                }
                @if (canEdit() && !selectedIssue()!.isArchived) {
                  <form (ngSubmit)="addIssueLink()" class="mt-2 flex flex-wrap items-center gap-2">
                    <select [(ngModel)]="linkType" name="linkType" aria-label="Link type" class="rounded border border-gray-300 px-2 py-1 text-xs">
                      <option value="blocks">Blocks</option>
                      <option value="isBlockedBy">Is Blocked By</option>
                      <option value="relatesTo">Relates To</option>
                    </select>
                    <select [(ngModel)]="linkTargetIssueId" name="linkTargetIssueId" aria-label="Target issue" class="min-w-0 flex-1 rounded border border-gray-300 px-2 py-1 text-xs">
                      <option [ngValue]="null">Select issue...</option>
                      @for (candidate of linkableIssues(); track candidate.id) {
                        <option [ngValue]="candidate.id">{{ candidate.key }} &mdash; {{ candidate.title }}</option>
                      }
                    </select>
                    <button
                      type="submit"
                      [disabled]="!linkTargetIssueId"
                      class="rounded bg-indigo-600 px-2.5 py-1 text-xs font-semibold text-white hover:bg-indigo-500 disabled:opacity-50"
                    >
                      Add Link
                    </button>
                  </form>
                }
              </div>
              <div class="border-t border-gray-100 pt-3">
                <h3 class="mb-2 text-xs font-semibold uppercase tracking-wide text-gray-500">Comments</h3>
                @if (commentErrorMessage()) {
                  <div class="mb-2 rounded border border-red-200 bg-red-50 px-2.5 py-1.5 text-xs text-red-700" role="alert">
                    {{ commentErrorMessage() }}
                  </div>
                }
                @for (comment of comments(); track comment.id) {
                  <div class="mb-2 rounded border border-gray-100 bg-gray-50 p-2.5 text-xs" data-testid="issue-comment">
                    <div class="mb-1 flex items-center justify-between gap-2">
                      <div>
                        <span class="font-semibold text-gray-900">{{ comment.authorDisplayName }}</span>
                        <span class="ml-1.5 text-[11px] text-gray-400">{{ comment.createdAtUtc | date:'short' }}</span>
                        @if (comment.isEdited) {
                          <span class="ml-1 text-[10px] italic text-gray-400">(edited)</span>
                        }
                      </div>
                      @if (!selectedIssue()!.isArchived) {
                        <div class="flex gap-2">
                          @if (canEditComment(comment)) {
                            <button type="button" (click)="startEditComment(comment)" class="text-indigo-600 hover:text-indigo-800">Edit</button>
                          }
                          @if (canDeleteComment(comment)) {
                            <button type="button" (click)="deleteComment(comment.id)" class="text-red-600 hover:text-red-800">Delete</button>
                          }
                        </div>
                      }
                    </div>
                    @if (editingCommentId() === comment.id) {
                      <form (ngSubmit)="saveEditComment(comment)" class="mt-1 space-y-2">
                        <textarea
                          [(ngModel)]="editCommentBody"
                          name="editCommentBody"
                          rows="2"
                          required
                          class="w-full rounded border border-gray-300 px-2 py-1 text-xs"
                        ></textarea>
                        <div class="flex gap-2">
                          <button type="submit" class="rounded bg-indigo-600 px-2 py-1 text-xs font-semibold text-white">Save</button>
                          <button type="button" (click)="cancelEditComment()" class="rounded border border-gray-300 px-2 py-1 text-xs">Cancel</button>
                        </div>
                      </form>
                    } @else {
                      <p class="whitespace-pre-wrap text-gray-800">{{ comment.body }}</p>
                      @if (comment.mentions.length > 0) {
                        <div class="mt-1 flex flex-wrap gap-1">
                          @for (mention of comment.mentions; track mention.userId) {
                            <span class="rounded bg-indigo-50 px-1.5 py-0.5 text-[10px] font-medium text-indigo-700">&#64;{{ mention.displayName }}</span>
                          }
                        </div>
                      }
                    }
                  </div>
                } @empty {
                  <p class="mb-2 text-xs text-gray-400">No comments yet.</p>
                }
                @if (canEdit() && !selectedIssue()!.isArchived) {
                  <form (ngSubmit)="addComment()" class="mt-2 space-y-2">
                    <textarea
                      [(ngModel)]="newCommentBody"
                      name="newCommentBody"
                      rows="2"
                      placeholder="Write a comment..."
                      aria-label="New comment"
                      class="w-full rounded border border-gray-300 px-2.5 py-1.5 text-xs"
                    ></textarea>
                    @if (members().length > 0) {
                      <div class="flex flex-wrap items-center gap-1.5 text-[11px]">
                        <span class="text-gray-500">Mention:</span>
                        @for (member of members(); track member.userId) {
                          <label class="inline-flex items-center gap-1 rounded border border-gray-200 px-1.5 py-0.5">
                            <input
                              type="checkbox"
                              [checked]="selectedMentionUserIds().includes(member.userId)"
                              (change)="toggleMention(member.userId)"
                            />
                            <span>{{ member.displayName }}</span>
                          </label>
                        }
                      </div>
                    }
                    <button
                      type="submit"
                      [disabled]="!newCommentBody.trim()"
                      class="rounded bg-indigo-600 px-2.5 py-1 text-xs font-semibold text-white hover:bg-indigo-500 disabled:opacity-50"
                    >
                      Post Comment
                    </button>
                  </form>
                }
              </div>
              <div class="border-t border-gray-100 pt-3">
                <h3 class="mb-2 text-xs font-semibold uppercase tracking-wide text-gray-500">History</h3>
                @for (entry of history(); track entry.id) {
                  <div class="mb-1.5 text-xs text-gray-600" data-testid="issue-history-entry">
                    <span class="font-medium text-gray-900">{{ entry.actorDisplayName }}</span>
                    {{ entry.action }}
                    @if (entry.fieldName) {
                      <span>({{ entry.fieldName }}: {{ entry.oldValue ?? 'none' }} &rarr; {{ entry.newValue ?? 'none' }})</span>
                    }
                    <span class="ml-1 text-[11px] text-gray-400">&bull; {{ entry.occurredAtUtc | date:'short' }}</span>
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
  private readonly authService = inject(AuthService);

  readonly projectId = signal<number>(0);
  readonly project = signal<ProjectDto | null>(null);
  readonly members = signal<ProjectMemberDto[]>([]);
  readonly issues = signal<IssueDto[]>([]);
  readonly selectedIssue = signal<IssueDto | null>(null);
  readonly history = signal<IssueHistoryDto[]>([]);
  readonly links = signal<IssueLinkDto[]>([]);
  readonly comments = signal<IssueCommentDto[]>([]);
  readonly linkErrorMessage = signal<string | null>(null);
  readonly commentErrorMessage = signal<string | null>(null);
  readonly editingCommentId = signal<number | null>(null);
  readonly selectedMentionUserIds = signal<string[]>([]);
  readonly loading = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);

  readonly showForm = signal<boolean>(false);
  readonly editingIssue = signal<IssueDto | null>(null);

  readonly canEdit = computed(() => {
    const role = this.project()?.currentUserRole;
    return role === 'owner' || role === 'admin' || role === 'member';
  });

  readonly canModerate = computed(() => {
    const role = this.project()?.currentUserRole;
    return role === 'owner' || role === 'admin';
  });

  readonly eligibleParents = computed(() => {
    const currentId = this.editingIssue()?.id;
    return this.issues().filter((i) => i.id !== currentId && !i.isArchived);
  });

  readonly linkableIssues = computed(() => {
    const currentId = this.selectedIssue()?.id;
    return this.issues().filter((i) => i.id !== currentId && !i.isArchived);
  });

  readonly unfinishedBlockerCount = computed(
    () => this.links().filter((l) => l.isUnfinishedBlocker).length,
  );

  linkType: IssueLinkType = 'blocks';
  linkTargetIssueId: number | null = null;
  newCommentBody = '';
  editCommentBody = '';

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
    this.linkErrorMessage.set(null);
    this.linkTargetIssueId = null;
    this.commentErrorMessage.set(null);
    this.editingCommentId.set(null);
    this.newCommentBody = '';
    this.selectedMentionUserIds.set([]);
    this.issueService.getIssueHistory(this.projectId(), issue.id).subscribe({
      next: (entries) => this.history.set(entries),
    });
    this.loadIssueLinks(issue.id);
    this.loadIssueComments(issue.id);
  }

  loadIssueComments(issueId: number): void {
    this.issueService.getIssueComments(this.projectId(), issueId).subscribe({
      next: (entries) => this.comments.set(entries),
      error: () => this.comments.set([]),
    });
  }

  canEditComment(comment: IssueCommentDto): boolean {
    const currentUserId = this.authService.currentUser()?.id;
    return this.canEdit() && !!currentUserId && comment.authorUserId === currentUserId;
  }

  canDeleteComment(comment: IssueCommentDto): boolean {
    return this.canEditComment(comment) || this.canModerate();
  }

  toggleMention(userId: string): void {
    const current = this.selectedMentionUserIds();
    if (current.includes(userId)) {
      this.selectedMentionUserIds.set(current.filter((id) => id !== userId));
    } else {
      this.selectedMentionUserIds.set([...current, userId]);
    }
  }

  addComment(): void {
    const issue = this.selectedIssue();
    const body = this.newCommentBody.trim();
    if (!issue || !body) {
      return;
    }

    this.commentErrorMessage.set(null);
    this.issueService
      .createIssueComment(this.projectId(), issue.id, {
        body,
        mentionedUserIds: this.selectedMentionUserIds(),
      })
      .subscribe({
        next: () => {
          this.newCommentBody = '';
          this.selectedMentionUserIds.set([]);
          this.loadIssueComments(issue.id);
          this.issueService.getIssueHistory(this.projectId(), issue.id).subscribe({
            next: (entries) => this.history.set(entries),
          });
        },
        error: (err) => {
          const message = err?.error?.detail ?? err?.error?.title ?? 'Failed to post comment.';
          this.commentErrorMessage.set(message);
        },
      });
  }

  startEditComment(comment: IssueCommentDto): void {
    this.editingCommentId.set(comment.id);
    this.editCommentBody = comment.body;
    this.commentErrorMessage.set(null);
  }

  cancelEditComment(): void {
    this.editingCommentId.set(null);
    this.editCommentBody = '';
  }

  saveEditComment(comment: IssueCommentDto): void {
    const issue = this.selectedIssue();
    const body = this.editCommentBody.trim();
    if (!issue || !body) {
      return;
    }

    this.commentErrorMessage.set(null);
    this.issueService
      .updateIssueComment(this.projectId(), issue.id, comment.id, {
        body,
        mentionedUserIds: comment.mentions.map((m) => m.userId),
        version: comment.version,
      })
      .subscribe({
        next: () => {
          this.editingCommentId.set(null);
          this.editCommentBody = '';
          this.loadIssueComments(issue.id);
          this.issueService.getIssueHistory(this.projectId(), issue.id).subscribe({
            next: (entries) => this.history.set(entries),
          });
        },
        error: (err) => {
          const message = err?.error?.detail ?? err?.error?.title ?? 'Failed to update comment.';
          this.commentErrorMessage.set(message);
        },
      });
  }

  deleteComment(commentId: number): void {
    const issue = this.selectedIssue();
    if (!issue) {
      return;
    }

    this.commentErrorMessage.set(null);
    this.issueService.deleteIssueComment(this.projectId(), issue.id, commentId).subscribe({
      next: () => {
        this.loadIssueComments(issue.id);
        this.issueService.getIssueHistory(this.projectId(), issue.id).subscribe({
          next: (entries) => this.history.set(entries),
        });
      },
      error: (err) => {
        const message = err?.error?.detail ?? err?.error?.title ?? 'Failed to delete comment.';
        this.commentErrorMessage.set(message);
      },
    });
  }

  loadIssueLinks(issueId: number): void {
    this.issueService.getIssueLinks(this.projectId(), issueId).subscribe({
      next: (entries) => this.links.set(entries),
      error: () => this.links.set([]),
    });
  }

  addIssueLink(): void {
    const issue = this.selectedIssue();
    if (!issue || !this.linkTargetIssueId) {
      return;
    }

    this.linkErrorMessage.set(null);
    this.issueService
      .createIssueLink(this.projectId(), issue.id, {
        targetIssueId: this.linkTargetIssueId,
        linkType: this.linkType,
      })
      .subscribe({
        next: () => {
          this.linkTargetIssueId = null;
          this.loadIssueLinks(issue.id);
        },
        error: (err) => {
          const message = err?.error?.detail ?? err?.error?.title ?? 'Failed to create issue link.';
          this.linkErrorMessage.set(message);
        },
      });
  }

  removeIssueLink(linkId: number): void {
    const issue = this.selectedIssue();
    if (!issue) {
      return;
    }

    this.linkErrorMessage.set(null);
    this.issueService.deleteIssueLink(this.projectId(), issue.id, linkId).subscribe({
      next: () => this.loadIssueLinks(issue.id),
      error: (err) => {
        const message = err?.error?.detail ?? err?.error?.title ?? 'Failed to remove issue link.';
        this.linkErrorMessage.set(message);
      },
    });
  }

  formatLinkRelation(relation: IssueLinkType): string {
    switch (relation) {
      case 'blocks':
        return 'Blocks';
      case 'isBlockedBy':
        return 'Is Blocked By';
      case 'relatesTo':
        return 'Relates To';
    }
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
