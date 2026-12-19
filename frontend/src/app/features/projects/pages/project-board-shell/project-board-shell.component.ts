import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';

import {
  IssueDto,
  IssuePriority,
  IssueStatus,
  IssueType,
  ProjectBoardDto,
} from '../../../../core/models/issue.models';
import { ProjectDto, ProjectMemberDto } from '../../../../core/models/project.models';
import { SprintDto } from '../../../../core/models/sprint.models';
import { IssueService } from '../../../../core/services/issue.service';
import { ProjectService } from '../../../../core/services/project.service';
import { SprintService } from '../../../../core/services/sprint.service';

interface BoardColumn {
  status: IssueStatus;
  label: string;
}

@Component({
  selector: 'app-project-board-shell',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <div class="mx-auto max-w-7xl px-4 py-6 sm:px-6 lg:px-8">
      <header class="mb-6 flex flex-wrap items-center justify-between gap-4">
        <div>
          <div class="flex flex-wrap items-center gap-3 text-sm font-medium text-indigo-600">
            <a [routerLink]="['/projects', projectId(), 'issues']" class="hover:text-indigo-500">
              &larr; Issues
            </a>
            <span aria-hidden="true" class="text-gray-300">|</span>
            <a [routerLink]="['/projects', projectId(), 'backlog']" class="hover:text-indigo-500">
              Backlog &amp; Sprints
            </a>
            <span aria-hidden="true" class="text-gray-300">|</span>
            <a [routerLink]="['/projects', projectId(), 'reports']" class="hover:text-indigo-500">
              Dashboard &amp; Reports
            </a>
          </div>
          <h1 class="mt-1 text-2xl font-bold tracking-tight">
            {{ project()?.name ?? 'Project' }} &mdash; Kanban Board
          </h1>
          @if (project()) {
            <p class="text-sm text-gray-500">
              Key: {{ project()!.key }} &bull; Role: {{ project()!.currentUserRole }}
              @if (board()?.sprintName) {
                &bull; Sprint: {{ board()!.sprintName }} ({{ board()!.sprintStatus }})
              }
            </p>
          }
        </div>

        <button
          type="button"
          (click)="loadBoard()"
          [disabled]="isLoading()"
          class="rounded-md border border-gray-300 bg-white px-3 py-2 text-sm font-medium text-gray-700 shadow-sm hover:bg-gray-50 disabled:opacity-50"
        >
          {{ isLoading() ? 'Refreshing...' : 'Refresh Board' }}
        </button>
      </header>

      @if (errorMessage()) {
        <div
          class="mb-4 rounded-md border border-red-200 bg-red-50 p-3 text-sm text-red-700"
          role="alert"
        >
          {{ errorMessage() }}
        </div>
      }

      <!-- Scope & Filters -->
      <section
        aria-label="Board filters"
        class="mb-6 grid grid-cols-1 gap-3 rounded-lg border border-gray-200 bg-white p-4 shadow-sm sm:grid-cols-2 lg:grid-cols-5"
      >
        <label class="flex flex-col text-xs font-medium text-gray-600">
          Board Scope
          <select
            [(ngModel)]="selectedSprintId"
            (ngModelChange)="loadBoard()"
            name="sprintScope"
            class="mt-1 rounded-md border border-gray-300 px-2.5 py-1.5 text-sm text-gray-900"
          >
            <option [ngValue]="null">All Project Issues</option>
            @for (sprint of sprints(); track sprint.id) {
              <option [ngValue]="sprint.id">
                {{ sprint.name }} ({{ sprint.status }})
              </option>
            }
          </select>
        </label>

        <label class="flex flex-col text-xs font-medium text-gray-600">
          Search
          <input
            type="search"
            [(ngModel)]="searchTerm"
            (ngModelChange)="loadBoard()"
            name="search"
            placeholder="Key or title..."
            class="mt-1 rounded-md border border-gray-300 px-2.5 py-1.5 text-sm text-gray-900"
          />
        </label>

        <label class="flex flex-col text-xs font-medium text-gray-600">
          Assignee
          <select
            [(ngModel)]="assigneeFilter"
            (ngModelChange)="loadBoard()"
            name="assigneeFilter"
            class="mt-1 rounded-md border border-gray-300 px-2.5 py-1.5 text-sm text-gray-900"
          >
            <option value="">All Assignees</option>
            <option value="unassigned">Unassigned</option>
            @for (member of members(); track member.userId) {
              <option [value]="member.userId">{{ member.displayName }}</option>
            }
          </select>
        </label>

        <label class="flex flex-col text-xs font-medium text-gray-600">
          Type
          <select
            [(ngModel)]="typeFilter"
            (ngModelChange)="loadBoard()"
            name="typeFilter"
            class="mt-1 rounded-md border border-gray-300 px-2.5 py-1.5 text-sm text-gray-900"
          >
            <option value="">All Types</option>
            <option value="epic">Epic</option>
            <option value="story">Story</option>
            <option value="task">Task</option>
            <option value="bug">Bug</option>
            <option value="subtask">Subtask</option>
          </select>
        </label>

        <label class="flex flex-col text-xs font-medium text-gray-600">
          Priority
          <select
            [(ngModel)]="priorityFilter"
            (ngModelChange)="loadBoard()"
            name="priorityFilter"
            class="mt-1 rounded-md border border-gray-300 px-2.5 py-1.5 text-sm text-gray-900"
          >
            <option value="">All Priorities</option>
            <option value="low">Low</option>
            <option value="medium">Medium</option>
            <option value="high">High</option>
            <option value="critical">Critical</option>
          </select>
        </label>
      </section>

      <!-- Kanban Columns -->
      <div class="grid grid-cols-1 gap-4 md:grid-cols-3">
        @for (col of columns; track col.status) {
          <section
            [attr.aria-label]="col.label + ' column'"
            [attr.data-column-status]="col.status"
            (dragover)="onDragOver($event, col.status)"
            (dragleave)="onDragLeave(col.status)"
            (drop)="onDrop($event, col.status)"
            class="flex min-h-[24rem] flex-col rounded-lg border border-gray-200 bg-gray-50 p-3 transition-colors"
            [class.ring-2]="dragOverStatus() === col.status"
            [class.ring-indigo-500]="dragOverStatus() === col.status"
          >
            <div class="mb-3 flex items-center justify-between">
              <h2 class="text-sm font-semibold uppercase tracking-wide text-gray-700">
                {{ col.label }}
              </h2>
              <span class="rounded-full bg-gray-200 px-2 py-0.5 text-xs font-semibold text-gray-700">
                {{ getColumnIssues(col.status).length }}
              </span>
            </div>

            <div class="flex flex-1 flex-col gap-2.5">
              @for (issue of getColumnIssues(col.status); track issue.id) {
                <article
                  [attr.draggable]="canEdit()"
                  (dragstart)="onDragStart($event, issue)"
                  (dragend)="onDragEnd()"
                  class="rounded-md border border-gray-200 bg-white p-3 shadow-sm transition-shadow hover:shadow"
                  [class.opacity-50]="draggedIssueId() === issue.id"
                >
                  <div class="mb-1.5 flex items-center justify-between gap-2 text-xs text-gray-500">
                    <span class="font-mono font-semibold text-indigo-600">{{ issue.key }}</span>
                    <span class="rounded bg-gray-100 px-1.5 py-0.5 capitalize">{{ issue.type }}</span>
                  </div>

                  <h3 class="mb-2 text-sm font-medium text-gray-900">{{ issue.title }}</h3>

                  <div class="mb-2 flex flex-wrap items-center justify-between gap-2 text-xs text-gray-500">
                    <span class="capitalize">Priority: {{ issue.priority }}</span>
                    <span>{{ issue.assigneeDisplayName ?? 'Unassigned' }}</span>
                  </div>

                  @if (canEdit()) {
                    <div class="mt-2 border-t border-gray-100 pt-2">
                      <label class="sr-only" [attr.for]="'status-select-' + issue.id">
                        Change status for {{ issue.key }}
                      </label>
                      <select
                        [id]="'status-select-' + issue.id"
                        [ngModel]="issue.status"
                        (ngModelChange)="moveIssueToStatus(issue, $event)"
                        [disabled]="updatingIssueId() === issue.id"
                        class="w-full rounded border border-gray-300 bg-white px-2 py-1 text-xs text-gray-700"
                      >
                        @for (option of columns; track option.status) {
                          <option [value]="option.status">{{ option.label }}</option>
                        }
                      </select>
                    </div>
                  }
                </article>
              } @empty {
                <p class="py-8 text-center text-xs text-gray-400">
                  No issues in {{ col.label }}
                </p>
              }
            </div>
          </section>
        }
      </div>
    </div>
  `,
})
export class ProjectBoardShellComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly projectService = inject(ProjectService);
  private readonly issueService = inject(IssueService);
  private readonly sprintService = inject(SprintService);

  readonly projectId = signal<number>(0);
  readonly project = signal<ProjectDto | null>(null);
  readonly members = signal<ProjectMemberDto[]>([]);
  readonly sprints = signal<SprintDto[]>([]);
  readonly board = signal<ProjectBoardDto | null>(null);

  readonly isLoading = signal(false);
  readonly errorMessage = signal<string | null>(null);
  readonly draggedIssueId = signal<number | null>(null);
  readonly dragOverStatus = signal<IssueStatus | null>(null);
  readonly updatingIssueId = signal<number | null>(null);

  selectedSprintId: number | null = null;
  searchTerm = '';
  assigneeFilter = '';
  typeFilter: IssueType | '' = '';
  priorityFilter: IssuePriority | '' = '';

  readonly columns: readonly BoardColumn[] = [
    { status: 'toDo', label: 'To Do' },
    { status: 'inProgress', label: 'In Progress' },
    { status: 'done', label: 'Done' },
  ];

  readonly canEdit = computed(() => {
    const role = this.project()?.currentUserRole;
    return role === 'owner' || role === 'admin' || role === 'member';
  });

  ngOnInit(): void {
    const idParam = Number(this.route.snapshot.paramMap.get('projectId'));
    const sprintParam = this.route.snapshot.queryParamMap.get('sprintId');
    if (sprintParam) {
      const parsed = Number(sprintParam);
      if (Number.isFinite(parsed) && parsed > 0) {
        this.selectedSprintId = parsed;
      }
    }

    if (Number.isFinite(idParam) && idParam > 0) {
      this.projectId.set(idParam);
      this.loadProjectContext(idParam);
      this.loadBoard();
    }
  }

  getColumnIssues(status: IssueStatus): IssueDto[] {
    const current = this.board();
    if (!current) {
      return [];
    }
    switch (status) {
      case 'toDo':
        return current.toDo;
      case 'inProgress':
        return current.inProgress;
      case 'done':
        return current.done;
    }
  }

  loadProjectContext(projectId: number): void {
    this.projectService.getProject(projectId).subscribe({
      next: (proj) => this.project.set(proj),
      error: () => this.errorMessage.set('Failed to load project details.'),
    });

    this.projectService.getMembers(projectId).subscribe({
      next: (members) => this.members.set(members),
      error: () => {
        // Non-blocking for board rendering
      },
    });

    this.sprintService.getSprints(projectId).subscribe({
      next: (sprints) => {
        this.sprints.set(sprints);
        if (this.selectedSprintId === null) {
          const active = sprints.find((s) => s.status === 'Active');
          if (active) {
            this.selectedSprintId = active.id;
            this.loadBoard();
          }
        }
      },
      error: () => {
        // Non-blocking
      },
    });
  }

  loadBoard(clearError = true): void {
    const id = this.projectId();
    if (!id) {
      return;
    }

    this.isLoading.set(true);
    if (clearError) {
      this.errorMessage.set(null);
    }

    this.issueService
      .getBoard(id, {
        sprintId: this.selectedSprintId,
        search: this.searchTerm,
        assigneeUserId: this.assigneeFilter || undefined,
        type: this.typeFilter,
        priority: this.priorityFilter,
      })
      .subscribe({
        next: (board) => {
          this.board.set(board);
          this.isLoading.set(false);
        },
        error: (err) => {
          this.errorMessage.set(err?.error?.message ?? 'Failed to load project board.');
          this.isLoading.set(false);
        },
      });
  }

  onDragStart(event: DragEvent, issue: IssueDto): void {
    if (!this.canEdit()) {
      event.preventDefault();
      return;
    }
    this.draggedIssueId.set(issue.id);
    if (event.dataTransfer) {
      event.dataTransfer.effectAllowed = 'move';
      event.dataTransfer.setData('text/plain', String(issue.id));
    }
  }

  onDragEnd(): void {
    this.draggedIssueId.set(null);
    this.dragOverStatus.set(null);
  }

  onDragOver(event: DragEvent, status: IssueStatus): void {
    if (!this.canEdit()) {
      return;
    }
    event.preventDefault();
    if (event.dataTransfer) {
      event.dataTransfer.dropEffect = 'move';
    }
    this.dragOverStatus.set(status);
  }

  onDragLeave(status: IssueStatus): void {
    if (this.dragOverStatus() === status) {
      this.dragOverStatus.set(null);
    }
  }

  onDrop(event: DragEvent, targetStatus: IssueStatus): void {
    event.preventDefault();
    this.dragOverStatus.set(null);

    if (!this.canEdit()) {
      return;
    }

    const issueId = this.draggedIssueId() ?? Number(event.dataTransfer?.getData('text/plain'));
    this.draggedIssueId.set(null);

    if (!issueId) {
      return;
    }

    const issue = this.findIssueById(issueId);
    if (issue && issue.status !== targetStatus) {
      this.moveIssueToStatus(issue, targetStatus);
    }
  }

  moveIssueToStatus(issue: IssueDto, targetStatus: IssueStatus): void {
    if (!this.canEdit() || issue.status === targetStatus) {
      return;
    }

    const snapshot = this.board();
    if (!snapshot) {
      return;
    }

    this.errorMessage.set(null);
    this.updatingIssueId.set(issue.id);

    // Optimistic update
    this.board.set(this.applyOptimisticMove(snapshot, issue, targetStatus));

    this.issueService
      .updateIssueStatus(this.projectId(), issue.id, {
        status: targetStatus,
        version: issue.version,
      })
      .subscribe({
        next: (updated) => {
          this.updatingIssueId.set(null);
          const current = this.board();
          if (current) {
            this.board.set(this.replaceIssueInBoard(current, updated));
          }
        },
        error: (err) => {
          this.updatingIssueId.set(null);
          // Revert optimistic move and refresh board to stay synchronized
          this.board.set(snapshot);
          this.errorMessage.set(
            err?.error?.message ?? 'Failed to move issue. Board has been refreshed.'
          );
          this.loadBoard(false);
        },
      });
  }

  private findIssueById(issueId: number): IssueDto | undefined {
    const current = this.board();
    if (!current) {
      return undefined;
    }
    return (
      current.toDo.find((i) => i.id === issueId) ??
      current.inProgress.find((i) => i.id === issueId) ??
      current.done.find((i) => i.id === issueId)
    );
  }

  private applyOptimisticMove(
    board: ProjectBoardDto,
    issue: IssueDto,
    targetStatus: IssueStatus
  ): ProjectBoardDto {
    const moved: IssueDto = { ...issue, status: targetStatus };
    const toDo = board.toDo.filter((i) => i.id !== issue.id);
    const inProgress = board.inProgress.filter((i) => i.id !== issue.id);
    const done = board.done.filter((i) => i.id !== issue.id);

    if (targetStatus === 'toDo') {
      toDo.unshift(moved);
    } else if (targetStatus === 'inProgress') {
      inProgress.unshift(moved);
    } else {
      done.unshift(moved);
    }

    return { ...board, toDo, inProgress, done };
  }

  private replaceIssueInBoard(board: ProjectBoardDto, updated: IssueDto): ProjectBoardDto {
    const replace = (list: IssueDto[]) => list.map((i) => (i.id === updated.id ? updated : i));
    return {
      ...board,
      toDo: replace(board.toDo),
      inProgress: replace(board.inProgress),
      done: replace(board.done),
    };
  }
}
