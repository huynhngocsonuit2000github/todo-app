import { ChangeDetectionStrategy, Component } from '@angular/core';
import { TODO_VALIDATION_LIMITS } from '../../../core/contracts/todo-contracts';

interface WorkspaceSlotSummary {
  label: string;
  detail: string;
}

@Component({
  selector: 'app-todos-shell',
  standalone: true,
  templateUrl: './todos-shell.component.html',
  styleUrl: './todos-shell.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodosShellComponent {
  readonly validationLimits = TODO_VALIDATION_LIMITS;

  readonly workspaceSlots: readonly WorkspaceSlotSummary[] = [
    {
      label: 'Task Lifecycle',
      detail: 'Create, edit, complete, and remove todos with UTC deadline tracking.',
    },
    {
      label: 'Search & Filters',
      detail: 'Filter by completion status, deadline window, and sort order.',
    },
    {
      label: 'Validation Limits',
      detail: `Titles support ${this.validationLimits.titleMinLength}–${this.validationLimits.titleMaxLength} characters; descriptions up to ${this.validationLimits.descriptionMaxLength}.`,
    },
  ];
}
