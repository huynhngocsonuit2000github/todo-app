import { CommonModule } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';

import { ProjectMemberDto } from '../../../../core/models/project.models';
import {
  ProjectDashboardReportDto,
  SprintProgressReportDto,
} from '../../../../core/models/project-report.models';
import { ProjectReportService } from '../../../../core/services/project-report.service';
import { ProjectService } from '../../../../core/services/project.service';

@Component({
  selector: 'app-project-reports-shell',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  templateUrl: './project-reports-shell.component.html',
  styleUrl: './project-reports-shell.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProjectReportsShellComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly reportService = inject(ProjectReportService);
  private readonly projectService = inject(ProjectService);

  readonly projectId = signal<number>(0);
  readonly dashboard = signal<ProjectDashboardReportDto | null>(null);
  readonly members = signal<ProjectMemberDto[]>([]);
  readonly isLoading = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);

  selectedSprintId: number | null = null;
  selectedAssigneeUserId = '';

  hasActiveFilters(): boolean {
    return this.selectedSprintId !== null || this.selectedAssigneeUserId.trim().length > 0;
  }

  readonly isProjectEmpty = computed(() => {
    const report = this.dashboard();
    if (!report) {
      return false;
    }
    return (
      report.projectProgress.totalIssueCount === 0 &&
      report.projectProgress.archivedIssueCount === 0 &&
      report.sprints.length === 0
    );
  });

  readonly showUnassignedRow = computed(() => {
    const filter = this.dashboard()?.workload.assigneeFilter;
    return !filter || filter === 'unassigned';
  });

  ngOnInit(): void {
    const idParam = Number(this.route.snapshot.paramMap.get('projectId'));
    if (!Number.isInteger(idParam) || idParam <= 0) {
      this.errorMessage.set('Invalid project identifier.');
      return;
    }

    const sprintQueryParam = this.route.snapshot.queryParamMap.get('sprintId');
    if (sprintQueryParam) {
      const parsedSprintId = Number(sprintQueryParam);
      if (Number.isInteger(parsedSprintId) && parsedSprintId > 0) {
        this.selectedSprintId = parsedSprintId;
      }
    }

    const assigneeQueryParam = this.route.snapshot.queryParamMap.get('assigneeUserId');
    if (assigneeQueryParam && assigneeQueryParam.trim().length > 0) {
      this.selectedAssigneeUserId = assigneeQueryParam.trim();
    }

    this.projectId.set(idParam);
    this.loadMembers();
    this.loadDashboard();
  }

  loadMembers(): void {
    const id = this.projectId();
    if (id <= 0) {
      return;
    }

    this.projectService.getMembers(id).subscribe({
      next: (members) => this.members.set(members),
      error: () => {
        // Dashboard request handles primary authorization/error display.
      },
    });
  }

  loadDashboard(): void {
    const id = this.projectId();
    if (id <= 0) {
      return;
    }

    this.isLoading.set(true);
    this.errorMessage.set(null);

    this.reportService
      .getDashboard(id, {
        sprintId: this.selectedSprintId,
        assigneeUserId: this.selectedAssigneeUserId || null,
      })
      .subscribe({
        next: (report) => {
          this.dashboard.set(report);
          this.isLoading.set(false);
        },
        error: (err) => {
          this.isLoading.set(false);
          this.errorMessage.set(
            err?.error?.detail ??
              err?.error?.title ??
              err?.error?.message ??
              'Unable to load project reports. Verify you have access to this project.'
          );
        },
      });
  }

  onFilterChanged(): void {
    this.loadDashboard();
  }

  focusSprint(sprintId: number): void {
    this.selectedSprintId = this.selectedSprintId === sprintId ? null : sprintId;
    this.loadDashboard();
  }

  resetFilters(): void {
    this.selectedSprintId = null;
    this.selectedAssigneeUserId = '';
    this.loadDashboard();
  }

  formatSprintStatus(status: string): string {
    switch (status.toLowerCase()) {
      case 'active':
        return 'Active';
      case 'completed':
        return 'Completed';
      default:
        return 'Planned';
    }
  }

  clampPercentage(value: number): number {
    if (!Number.isFinite(value) || value < 0) {
      return 0;
    }
    return value > 100 ? 100 : value;
  }

  isSprintFocused(sprint: SprintProgressReportDto): boolean {
    return this.selectedSprintId === sprint.sprintId;
  }
}
