import {
  ChangeDetectionStrategy,
  Component,
  EventEmitter,
  Input,
  OnChanges,
  Output,
  SimpleChanges,
  inject,
  signal,
} from '@angular/core';
import {
  AbstractControl,
  FormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  ValidatorFn,
} from '@angular/forms';

import {
  CategoryDto,
  CreateTodoRequest,
  IsoUtcDateTimeString,
  TODO_PRIORITIES,
  TODO_VALIDATION_LIMITS,
  TagDto,
  TodoFormValue,
  TodoItem,
  TodoItemDto,
  TodoPriority,
  UpdateTodoRequest,
  parseIso8601Utc,
  toCreateTodoRequest,
  toUpdateTodoRequest,
} from '../../../../core/models/todo.models';

export type TodoFormEditableItem = TodoItem | TodoItemDto;

export type TodoFormSubmitEvent =
  | {
      readonly mode: 'create';
      readonly todoId: null;
      readonly createRequest: CreateTodoRequest;
      readonly formValue: TodoFormValue;
    }
  | {
      readonly mode: 'edit';
      readonly todoId: number;
      readonly updateRequest: UpdateTodoRequest;
      readonly formValue: TodoFormValue & { isCompleted: boolean };
    };

const LOCAL_DATETIME_REGEX =
  /^(\d{4})-(\d{2})-(\d{2})[Tt](\d{2}):(\d{2})(?::(\d{2}))?$/;

let nextFormInstanceId = 0;

/**
 * Formats a Date or ISO-8601 UTC timestamp as a local `datetime-local` input string (`YYYY-MM-DDTHH:mm`).
 */
export function formatDateTimeLocalValue(
  value: Date | IsoUtcDateTimeString | null | undefined
): string {
  if (value === null || value === undefined || value === '') {
    return '';
  }

  const date =
    value instanceof Date
      ? value
      : (parseIso8601Utc(value) ?? new Date(value));

  if (Number.isNaN(date.getTime())) {
    return '';
  }

  const year = String(date.getFullYear()).padStart(4, '0');
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  const hours = String(date.getHours()).padStart(2, '0');
  const minutes = String(date.getMinutes()).padStart(2, '0');

  return `${year}-${month}-${day}T${hours}:${minutes}`;
}

/**
 * Parses a local `datetime-local` string, ISO-8601 UTC/offset string, or Date into a valid Date.
 */
export function parseDeadlineInput(
  raw: string | Date | null | undefined
): Date | null {
  if (raw === null || raw === undefined) {
    return null;
  }

  if (raw instanceof Date) {
    return Number.isNaN(raw.getTime()) ? null : raw;
  }

  const trimmed = raw.trim();
  if (trimmed.length === 0) {
    return null;
  }

  const utcParsed = parseIso8601Utc(trimmed);
  if (utcParsed !== null) {
    return utcParsed;
  }

  const match = LOCAL_DATETIME_REGEX.exec(trimmed);
  if (match === null) {
    return null;
  }

  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  const hour = Number(match[4]);
  const minute = Number(match[5]);
  const second = match[6] ? Number(match[6]) : 0;

  if (month < 1 || month > 12 || day < 1 || day > 31) {
    return null;
  }

  if (hour > 23 || minute > 59 || second > 59) {
    return null;
  }

  const parsed = new Date(year, month - 1, day, hour, minute, second, 0);
  if (
    Number.isNaN(parsed.getTime()) ||
    parsed.getFullYear() !== year ||
    parsed.getMonth() !== month - 1 ||
    parsed.getDate() !== day ||
    parsed.getHours() !== hour ||
    parsed.getMinutes() !== minute ||
    parsed.getSeconds() !== second
  ) {
    return null;
  }

  return parsed;
}

function trimmedRequiredValidator(
  control: AbstractControl<string>
): ValidationErrors | null {
  const value = typeof control.value === 'string' ? control.value : '';
  return value.trim().length >= TODO_VALIDATION_LIMITS.titleMinLength
    ? null
    : { required: true };
}

function trimmedMaxLengthValidator(maxLength: number): ValidatorFn {
  return (control: AbstractControl<string>): ValidationErrors | null => {
    const value = typeof control.value === 'string' ? control.value : '';
    const trimmedLength = value.trim().length;
    return trimmedLength > maxLength
      ? {
          maxlength: {
            requiredLength: maxLength,
            actualLength: trimmedLength,
          },
        }
      : null;
  };
}

function optionalDeadlineValidator(
  control: AbstractControl<string | Date | null>
): ValidationErrors | null {
  const raw = control.value;
  if (raw === null || raw === undefined) {
    return null;
  }

  if (typeof raw === 'string' && raw.trim().length === 0) {
    return null;
  }

  return parseDeadlineInput(raw) !== null ? null : { invalidDeadline: true };
}

/**
 * Reusable standalone reactive form component for creating and editing Todo items.
 */
@Component({
  selector: 'app-todo-form',
  standalone: true,
  imports: [ReactiveFormsModule],
  templateUrl: './todo-form.component.html',
  styleUrl: './todo-form.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TodoFormComponent implements OnChanges {
  private readonly fb = inject(FormBuilder);
  readonly instanceId = ++nextFormInstanceId;

  @Input() todo: TodoFormEditableItem | null = null;
  @Input() categories: readonly CategoryDto[] = [];
  @Input() tags: readonly TagDto[] = [];
  @Input() defaultDeadline: Date | IsoUtcDateTimeString | null = null;
  @Input() submitting = false;
  @Input() serverError: string | null = null;
  @Input() fieldErrors: Record<string, string[]> | null = null;

  readonly selectedCategoryId = signal<number | null>(null);
  readonly selectedTagIds = signal<number[]>([]);

  @Output() readonly save = new EventEmitter<TodoFormSubmitEvent>();
  @Output() readonly cancelled = new EventEmitter<void>();

  readonly validationLimits = TODO_VALIDATION_LIMITS;
  readonly priorityOptions = TODO_PRIORITIES;
  readonly priorityLabels: Record<TodoPriority, string> = {
    low: 'Low',
    medium: 'Medium',
    high: 'High',
  };
  readonly submitted = signal(false);

  readonly form = this.fb.group({
    title: this.fb.nonNullable.control('', [
      trimmedRequiredValidator,
      trimmedMaxLengthValidator(TODO_VALIDATION_LIMITS.titleMaxLength),
    ]),
    description: this.fb.nonNullable.control('', [
      trimmedMaxLengthValidator(TODO_VALIDATION_LIMITS.descriptionMaxLength),
    ]),
    priority: this.fb.nonNullable.control<TodoPriority>('medium'),
    deadline: this.fb.control<string | Date | null>('', [
      optionalDeadlineValidator,
    ]),
    isCompleted: this.fb.nonNullable.control(false),
  });

  readonly titleInputId = `todo-title-${this.instanceId}`;
  readonly titleHintId = `todo-title-hint-${this.instanceId}`;
  readonly titleErrorId = `todo-title-error-${this.instanceId}`;
  readonly descriptionInputId = `todo-description-${this.instanceId}`;
  readonly descriptionHintId = `todo-description-hint-${this.instanceId}`;
  readonly descriptionErrorId = `todo-description-error-${this.instanceId}`;
  readonly priorityInputId = `todo-priority-${this.instanceId}`;
  readonly priorityErrorId = `todo-priority-error-${this.instanceId}`;
  readonly deadlineInputId = `todo-deadline-${this.instanceId}`;
  readonly deadlineHintId = `todo-deadline-hint-${this.instanceId}`;
  readonly deadlineErrorId = `todo-deadline-error-${this.instanceId}`;
  readonly completedInputId = `todo-completed-${this.instanceId}`;

  get isEditMode(): boolean {
    return this.todo !== null;
  }

  get titleLength(): number {
    return this.form.controls.title.value.trim().length;
  }

  get descriptionLength(): number {
    return this.form.controls.description.value.trim().length;
  }

  get hasDeadlineValue(): boolean {
    const raw = this.form.controls.deadline.value;
    if (raw === null || raw === undefined) {
      return false;
    }
    return typeof raw === 'string' ? raw.trim().length > 0 : true;
  }

  get titleErrors(): string[] {
    return this.collectFieldErrors('title', () => {
      const errors = this.form.controls.title.errors;
      if (!errors) {
        return [];
      }
      if (errors['required']) {
        return ['Title is required.'];
      }
      if (errors['maxlength']) {
        return [
          `Title must be between ${this.validationLimits.titleMinLength} and ${this.validationLimits.titleMaxLength} characters.`,
        ];
      }
      return [];
    });
  }

  get descriptionErrors(): string[] {
    return this.collectFieldErrors('description', () => {
      const errors = this.form.controls.description.errors;
      if (!errors) {
        return [];
      }
      if (errors['maxlength']) {
        return [
          `Description must not exceed ${this.validationLimits.descriptionMaxLength} characters.`,
        ];
      }
      return [];
    });
  }

  get selectedPriority(): TodoPriority {
    return this.form.controls.priority.value;
  }

  get priorityErrors(): string[] {
    return this.collectFieldErrors('priority', () => []);
  }

  get deadlineErrors(): string[] {
    return this.collectFieldErrors('deadline', () => {
      const errors = this.form.controls.deadline.errors;
      if (!errors) {
        return [];
      }
      if (errors['invalidDeadline']) {
        return ['Deadline must be a valid date and time.'];
      }
      return [];
    });
  }

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['todo']) {
      this.syncFormWithTodo(this.todo);
    } else if (changes['defaultDeadline'] && this.todo === null) {
      this.form.controls.deadline.setValue(
        formatDateTimeLocalValue(this.defaultDeadline)
      );
      if (this.form.pristine) {
        this.form.controls.deadline.markAsPristine();
        this.form.controls.deadline.markAsUntouched();
      }
    }
  }

  /**
   * Resets form controls to empty defaults (create mode) or the current todo values (edit mode).
   */
  resetForm(): void {
    this.syncFormWithTodo(this.todo);
  }

  onCategoryChange(event: Event): void {
    const raw = (event.target as HTMLSelectElement).value;
    this.selectedCategoryId.set(raw ? Number(raw) : null);
    this.form.markAsDirty();
  }

  toggleTag(tagId: number): void {
    this.selectedTagIds.update((current) =>
      current.includes(tagId)
        ? current.filter((id) => id !== tagId)
        : [...current, tagId]
    );
    this.form.markAsDirty();
  }

  clearDeadline(): void {
    this.form.controls.deadline.setValue('');
    this.form.controls.deadline.markAsDirty();
    this.form.controls.deadline.markAsTouched();
  }

  onCancel(): void {
    this.syncFormWithTodo(this.todo);
    this.cancelled.emit();
  }

  onSubmit(): void {
    this.submitted.set(true);
    this.form.markAllAsTouched();

    if (this.submitting || this.form.invalid) {
      return;
    }

    const raw = this.form.getRawValue();
    const parsedDeadline = parseDeadlineInput(raw.deadline);
    const formValue: TodoFormValue = {
      title: raw.title,
      description: raw.description,
      deadline: parsedDeadline,
      priority: raw.priority,
      isCompleted: raw.isCompleted,
    };

    if (this.todo !== null) {
      this.save.emit({
        mode: 'edit',
        todoId: this.todo.id,
        updateRequest: toUpdateTodoRequest({
          title: formValue.title,
          description: formValue.description,
          deadline: formValue.deadline,
          priority: raw.priority,
          isCompleted: raw.isCompleted,
          categoryId: this.selectedCategoryId(),
          tagIds: this.selectedTagIds(),
        }),
        formValue: {
          ...formValue,
          isCompleted: raw.isCompleted,
          categoryId: this.selectedCategoryId(),
          tagIds: this.selectedTagIds(),
        },
      });
      return;
    }

    this.save.emit({
      mode: 'create',
      todoId: null,
      createRequest: toCreateTodoRequest({
        title: formValue.title,
        description: formValue.description,
        deadline: formValue.deadline,
        priority: raw.priority,
        categoryId: this.selectedCategoryId(),
        tagIds: this.selectedTagIds(),
      }),
      formValue: {
        ...formValue,
        categoryId: this.selectedCategoryId(),
        tagIds: this.selectedTagIds(),
      },
    });
  }

  private syncFormWithTodo(todo: TodoFormEditableItem | null): void {
    if (todo === null) {
      this.form.reset({
        title: '',
        description: '',
        priority: 'medium',
        deadline: formatDateTimeLocalValue(this.defaultDeadline),
        isCompleted: false,
      });
      this.selectedCategoryId.set(null);
      this.selectedTagIds.set([]);
    } else {
      this.form.reset({
        title: todo.title,
        description: todo.description ?? '',
        priority: todo.priority ?? 'medium',
        deadline: formatDateTimeLocalValue(todo.deadline),
        isCompleted: todo.isCompleted,
      });
      this.selectedCategoryId.set(todo.categoryId ?? null);
      this.selectedTagIds.set((todo.tags ?? []).map((t) => t.id));
    }

    this.submitted.set(false);
    this.form.markAsPristine();
    this.form.markAsUntouched();
  }

  private collectFieldErrors(
    fieldName: 'title' | 'description' | 'deadline' | 'priority',
    resolveClientErrors: () => string[]
  ): string[] {
    const control = this.form.controls[fieldName];
    const showClientErrors =
      control.invalid && (control.touched || control.dirty || this.submitted());
    const clientMessages = showClientErrors ? resolveClientErrors() : [];

    const pascalKey = fieldName.charAt(0).toUpperCase() + fieldName.slice(1);
    const serverMessages = [
      ...(this.fieldErrors?.[fieldName] ?? []),
      ...(this.fieldErrors?.[pascalKey] ?? []),
    ];

    return Array.from(new Set([...clientMessages, ...serverMessages]));
  }
}
