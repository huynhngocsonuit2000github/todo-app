import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';

import { IssueDto } from '../../../../core/models/issue.models';
import {
  BacklogResponseDto,
  SprintDto,
  SprintWithIssuesDto,
} from '../../../../core/models/sprint.models';
import { SprintService } from '../../../../core/services/sprint.service';

@Component({
  selector: 'app-project-backlog-shell',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  template: `
    <div class="backlog-shell">
      <header class="backlog-header">
        <div>
          <nav class="backlog-nav" aria-label="Project navigation">
            <a [routerLink]="['/projects', projectId(), 'issues']" class="back-link">
              ← Issues
            </a>
            <a [routerLink]="['/projects', projectId(), 'board']" class="back-link">
              Board
            </a>
            <a [routerLink]="['/projects', projectId(), 'reports']" class="back-link">
              Dashboard &amp; Reports
            </a>
          </nav>
          <h1>Backlog &amp; Sprints</h1>
        </div>
        <button type="button" class="btn-primary" (click)="showCreateSprint.set(!showCreateSprint())">
          {{ showCreateSprint() ? 'Cancel' : '+ Create Sprint' }}
        </button>
      </header>

      @if (errorMessage()) {
        <div class="alert-error" role="alert">{{ errorMessage() }}</div>
      }

      @if (showCreateSprint()) {
        <form class="sprint-form" (ngSubmit)="createSprint()">
          <h2>New Planned Sprint</h2>
          <div class="form-row">
            <label>
              Name
              <input type="text" [(ngModel)]="newSprintName" name="sprintName" required maxlength="120" />
            </label>
            <label>
              Goal
              <input type="text" [(ngModel)]="newSprintGoal" name="sprintGoal" maxlength="1000" />
            </label>
          </div>
          <div class="form-row">
            <label>
              Start Date (UTC)
              <input type="date" [(ngModel)]="newSprintStart" name="sprintStart" />
            </label>
            <label>
              End Date (UTC)
              <input type="date" [(ngModel)]="newSprintEnd" name="sprintEnd" />
            </label>
          </div>
          <button type="submit" class="btn-primary" [disabled]="isSaving()">Create Sprint</button>
        </form>
      }

      @if (isLoading()) {
        <p class="loading-text">Loading backlog and sprints...</p>
      } @else {
        <section class="sprints-section">
          @for (item of sprints(); track item.sprint.id) {
            <article class="sprint-card" [class.active-sprint]="item.sprint.status === 'Active'">
              <div class="sprint-card-header">
                <div>
                  <span class="status-badge">{{ item.sprint.status }}</span>
                  <h3>{{ item.sprint.name }}</h3>
                  @if (item.sprint.goal) {
                    <p class="sprint-goal">{{ item.sprint.goal }}</p>
                  }
                </div>
                <div class="sprint-actions">
                  @if (item.sprint.status === 'Planned') {
                    <button
                      type="button"
                      class="btn-primary"
                      [disabled]="hasActiveSprint() || isSaving()"
                      (click)="startSprint(item.sprint)"
                    >
                      Start Sprint
                    </button>
                  }
                  @if (item.sprint.status === 'Active') {
                    <button
                      type="button"
                      class="btn-secondary"
                      [disabled]="isSaving()"
                      (click)="openCompleteModal(item.sprint)"
                    >
                      Complete Sprint
                    </button>
                  }
                </div>
              </div>

              @if (completingSprintId() === item.sprint.id) {
                <div class="complete-panel">
                  <p>Move unfinished issues to:</p>
                  <select [(ngModel)]="completeTargetSprintId" name="completeTarget">
                    <option [ngValue]="null">Project Backlog</option>
                    @for (planned of plannedSprints(); track planned.id) {
                      <option [ngValue]="planned.id">{{ planned.name }}</option>
                    }
                  </select>
                  <button type="button" class="btn-primary" (click)="confirmCompleteSprint(item.sprint.id)">
                    Confirm Complete
                  </button>
                  <button type="button" class="btn-secondary" (click)="completingSprintId.set(null)">
                    Cancel
                  </button>
                </div>
              }

              <ul class="issue-list">
                @for (issue of item.issues; track issue.id; let idx = $index) {
                  <li class="issue-row">
                    <span class="issue-key">{{ issue.key }}</span>
                    <span class="issue-title">{{ issue.title }}</span>
                    <span class="issue-status">{{ issue.status }}</span>
                    @if (item.sprint.status !== 'Completed') {
                      <div class="row-actions">
                        <button
                          type="button"
                          [disabled]="idx === 0 || isSaving()"
                          (click)="moveIssueOrder(item.issues, idx, -1, item.sprint.id)"
                        >
                          ↑
                        </button>
                        <button
                          type="button"
                          [disabled]="idx === item.issues.length - 1 || isSaving()"
                          (click)="moveIssueOrder(item.issues, idx, 1, item.sprint.id)"
                        >
                          ↓
                        </button>
                        <button
                          type="button"
                          [disabled]="isSaving()"
                          (click)="moveIssueToSprint(issue.id, null)"
                        >
                          To Backlog
                        </button>
                      </div>
                    }
                  </li>
                } @empty {
                  <li class="empty-row">No issues in this sprint.</li>
                }
              </ul>
            </article>
          }
        </section>

        <section class="backlog-section">
          <h2>Project Backlog ({{ backlogIssues().length }})</h2>
          <ul class="issue-list">
            @for (issue of backlogIssues(); track issue.id; let idx = $index) {
              <li class="issue-row">
                <span class="issue-key">{{ issue.key }}</span>
                <span class="issue-title">{{ issue.title }}</span>
                <span class="issue-status">{{ issue.status }}</span>
                <div class="row-actions">
                  <button
                    type="button"
                    [disabled]="idx === 0 || isSaving()"
                    (click)="moveIssueOrder(backlogIssues(), idx, -1, null)"
                  >
                    ↑
                  </button>
                  <button
                    type="button"
                    [disabled]="idx === backlogIssues().length - 1 || isSaving()"
                    (click)="moveIssueOrder(backlogIssues(), idx, 1, null)"
                  >
                    ↓
                  </button>
                  @for (target of assignableSprints(); track target.id) {
                    <button
                      type="button"
                      [disabled]="isSaving()"
                      (click)="moveIssueToSprint(issue.id, target.id)"
                    >
                      → {{ target.name }}
                    </button>
                  }
                </div>
              </li>
            } @empty {
              <li class="empty-row">Backlog is empty.</li>
            }
          </ul>
        </section>
      }
    </div>
  `,
  styles: [
    `
      .backlog-shell {
        max-width: 1100px;
        margin: 0 auto;
        padding: 1.5rem;
        display: flex;
        flex-direction: column;
        gap: 1.25rem;
      }
      .backlog-header {
        display: flex;
        justify-content: space-between;
        align-items: center;
        flex-wrap: wrap;
        gap: 0.75rem;
      }
      .backlog-nav {
        display: flex;
        flex-wrap: wrap;
        gap: 0.75rem;
        margin-bottom: 0.25rem;
        font-size: 0.875rem;
      }
      .sprint-card {
        border: 1px solid var(--border-color, #cbd5e1);
        border-radius: 8px;
        padding: 1rem;
        margin-bottom: 1rem;
      }
      .active-sprint {
        border-color: var(--accent-color, #2563eb);
      }
      .sprint-card-header {
        display: flex;
        justify-content: space-between;
        align-items: flex-start;
        gap: 1rem;
      }
      .issue-list {
        list-style: none;
        padding: 0;
        margin: 0.75rem 0 0;
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
      }
      .issue-row {
        display: flex;
        align-items: center;
        gap: 0.75rem;
        padding: 0.5rem 0.75rem;
        border: 1px solid var(--border-color, #e2e8f0);
        border-radius: 6px;
      }
      .issue-title {
        flex: 1;
      }
      .row-actions {
        display: flex;
        gap: 0.35rem;
      }
      .alert-error {
        padding: 0.75rem;
        border-radius: 6px;
        background: #fee2e2;
        color: #991b1b;
      }
    `,
  ],
})
export class ProjectBacklogShellComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly sprintService = inject(SprintService);

  readonly projectId = signal<number>(0);
  readonly isLoading = signal<boolean>(true);
  readonly isSaving = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);
  readonly backlogIssues = signal<IssueDto[]>([]);
  readonly sprints = signal<SprintWithIssuesDto[]>([]);

  readonly showCreateSprint = signal<boolean>(false);
  readonly completingSprintId = signal<number | null>(null);

  newSprintName = '';
  newSprintGoal = '';
  newSprintStart = '';
  newSprintEnd = '';
  completeTargetSprintId: number | null = null;

  readonly hasActiveSprint = computed(() =>
    this.sprints().some((s) => s.sprint.status === 'Active')
  );

  readonly plannedSprints = computed(() =>
    this.sprints()
      .map((s) => s.sprint)
      .filter((s) => s.status === 'Planned')
  );

  readonly assignableSprints = computed(() =>
    this.sprints()
      .map((s) => s.sprint)
      .filter((s) => s.status !== 'Completed')
  );

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('projectId') ?? 0);
    this.projectId.set(id);
    this.loadBacklog();
  }

  loadBacklog(): void {
    this.isLoading.set(true);
    this.errorMessage.set(null);

    this.sprintService.getBacklog(this.projectId()).subscribe({
      next: (data: BacklogResponseDto) => {
        this.backlogIssues.set(data.backlogIssues);
        this.sprints.set(data.sprints);
        this.isLoading.set(false);
      },
      error: (err) => {
        this.errorMessage.set(err?.error?.detail ?? 'Failed to load backlog and sprints.');
        this.isLoading.set(false);
      },
    });
  }

  createSprint(): void {
    if (!this.newSprintName.trim()) {
      return;
    }

    this.isSaving.set(true);
    this.errorMessage.set(null);

    this.sprintService
      .createSprint(this.projectId(), {
        name: this.newSprintName.trim(),
        goal: this.newSprintGoal.trim() || null,
        startDateUtc: this.newSprintStart ? `${this.newSprintStart}T00:00:00Z` : null,
        endDateUtc: this.newSprintEnd ? `${this.newSprintEnd}T00:00:00Z` : null,
      })
      .subscribe({
        next: () => {
          this.newSprintName = '';
          this.newSprintGoal = '';
          this.newSprintStart = '';
          this.newSprintEnd = '';
          this.showCreateSprint.set(false);
          this.isSaving.set(false);
          this.loadBacklog();
        },
        error: (err) => {
          this.errorMessage.set(err?.error?.detail ?? 'Failed to create sprint.');
          this.isSaving.set(false);
        },
      });
  }

  startSprint(sprint: SprintDto): void {
    this.isSaving.set(true);
    this.errorMessage.set(null);

    this.sprintService.startSprint(this.projectId(), sprint.id, {}).subscribe({
      next: () => {
        this.isSaving.set(false);
        this.loadBacklog();
      },
      error: (err) => {
        this.errorMessage.set(err?.error?.detail ?? 'Failed to start sprint.');
        this.isSaving.set(false);
      },
    });
  }

  openCompleteModal(sprint: SprintDto): void {
    this.completeTargetSprintId = null;
    this.completingSprintId.set(sprint.id);
  }

  confirmCompleteSprint(sprintId: number): void {
    this.isSaving.set(true);
    this.errorMessage.set(null);

    this.sprintService
      .completeSprint(this.projectId(), sprintId, {
        targetSprintId: this.completeTargetSprintId,
      })
      .subscribe({
        next: () => {
          this.completingSprintId.set(null);
          this.isSaving.set(false);
          this.loadBacklog();
        },
        error: (err) => {
          this.errorMessage.set(err?.error?.detail ?? 'Failed to complete sprint.');
          this.isSaving.set(false);
        },
      });
  }

  moveIssueToSprint(issueId: number, sprintId: number | null): void {
    this.isSaving.set(true);
    this.errorMessage.set(null);

    this.sprintService
      .moveIssueToSprint(this.projectId(), issueId, { sprintId })
      .subscribe({
        next: () => {
          this.isSaving.set(false);
          this.loadBacklog();
        },
        error: (err) => {
          this.errorMessage.set(err?.error?.detail ?? 'Failed to move issue.');
          this.isSaving.set(false);
        },
      });
  }

  moveIssueOrder(list: IssueDto[], index: number, delta: number, sprintId: number | null): void {
    const targetIndex = index + delta;
    if (targetIndex < 0 || targetIndex >= list.length) {
      return;
    }

    const reordered = [...list];
    const [moved] = reordered.splice(index, 1);
    reordered.splice(targetIndex, 0, moved);
    const orderedIssueIds = reordered.map((i) => i.id);

    this.isSaving.set(true);
    this.errorMessage.set(null);

    const request$ =
      sprintId === null
        ? this.sprintService.reorderBacklog(this.projectId(), { orderedIssueIds })
        : this.sprintService.reorderSprintIssues(this.projectId(), sprintId, { orderedIssueIds });

    request$.subscribe({
      next: () => {
        this.isSaving.set(false);
        this.loadBacklog();
      },
      error: (err) => {
        this.errorMessage.set(err?.error?.detail ?? 'Failed to reorder issues.');
        this.isSaving.set(false);
      },
    });
  }
}
