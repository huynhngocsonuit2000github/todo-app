import { CommonModule } from '@angular/common';
import { Component, DestroyRef, OnInit, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Subscription, forkJoin } from 'rxjs';

import { CategoryDto, TagDto, TodoApiError } from '../../../../core/models/todo.models';
import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import { WorkspaceStateService } from '../../../../core/services/workspace-state.service';
import { AccountManagementComponent } from '../../../account/components/account-management/account-management.component';

@Component({
  selector: 'app-settings-shell',
  standalone: true,
  imports: [CommonModule, FormsModule, AccountManagementComponent],
  templateUrl: './settings-shell.component.html',
  styleUrl: './settings-shell.component.css',
})
export class SettingsShellComponent implements OnInit {
  private readonly todoApi = inject(TODO_API_SERVICE);
  private readonly workspaceState = inject(WorkspaceStateService);
  private readonly destroyRef = inject(DestroyRef);
  private loadSubscription: Subscription | null = null;

  readonly categories = signal<CategoryDto[]>([]);
  readonly tags = signal<TagDto[]>([]);
  readonly loading = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);

  newCategoryName = '';
  newCategoryColor = '#3b82f6';
  editingCategoryId = signal<number | null>(null);
  editCategoryName = '';
  editCategoryColor = '#3b82f6';

  newTagName = '';
  newTagColor = '#10b981';
  editingTagId = signal<number | null>(null);
  editTagName = '';
  editTagColor = '#10b981';

  constructor() {
    let lastGeneration = this.workspaceState.sessionGeneration();
    effect(() => {
      const currentGeneration = this.workspaceState.sessionGeneration();
      if (currentGeneration === lastGeneration) {
        return;
      }

      lastGeneration = currentGeneration;
      this.resetWorkspaceViewState();
      if (this.workspaceState.activeUserId() !== null) {
        this.loadAll();
      }
    });
  }

  ngOnInit(): void {
    this.destroyRef.onDestroy(() => {
      this.loadSubscription?.unsubscribe();
    });
    this.loadAll();
  }

  private resetWorkspaceViewState(): void {
    this.loadSubscription?.unsubscribe();
    this.categories.set([]);
    this.tags.set([]);
    this.editingCategoryId.set(null);
    this.editingTagId.set(null);
    this.newCategoryName = '';
    this.editCategoryName = '';
    this.newTagName = '';
    this.editTagName = '';
    this.errorMessage.set(null);
    this.loading.set(false);
  }

  loadAll(): void {
    this.loadSubscription?.unsubscribe();
    const requestGen = this.workspaceState.sessionGeneration();
    this.loading.set(true);
    this.errorMessage.set(null);

    this.loadSubscription = forkJoin({
      categories: this.todoApi.listCategories(),
      tags: this.todoApi.listTags(),
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ categories, tags }) => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.categories.set(categories);
          this.tags.set(tags);
          this.loading.set(false);
        },
        error: () => {
          if (requestGen !== this.workspaceState.sessionGeneration()) {
            return;
          }
          this.errorMessage.set('Failed to load categories and tags.');
          this.loading.set(false);
        },
      });
  }

  createCategory(): void {
    const name = this.newCategoryName.trim();
    if (!name) return;

    this.todoApi.createCategory({ name, color: this.newCategoryColor }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (created) => {
        this.categories.update((items) => [...items, created]);
        this.newCategoryName = '';
        this.errorMessage.set(null);
      },
      error: (error: unknown) => this.errorMessage.set(error instanceof TodoApiError ? error.message : 'Failed to create category.'),
    });
  }

  startEditCategory(category: CategoryDto): void {
    this.editingCategoryId.set(category.id);
    this.editCategoryName = category.name;
    this.editCategoryColor = category.color;
  }

  cancelEditCategory(): void {
    this.editingCategoryId.set(null);
  }

  saveCategory(id: number): void {
    const name = this.editCategoryName.trim();
    if (!name) return;

    this.todoApi.updateCategory(id, { name, color: this.editCategoryColor }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (updated) => {
        this.categories.update((items) =>
          items.map((item) => (item.id === id ? updated : item))
        );
        this.editingCategoryId.set(null);
        this.errorMessage.set(null);
      },
      error: (error: unknown) => this.errorMessage.set(error instanceof TodoApiError ? error.message : 'Failed to update category.'),
    });
  }

  deleteCategory(id: number): void {
    this.todoApi.deleteCategory(id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.categories.update((items) => items.filter((item) => item.id !== id));
        this.errorMessage.set(null);
      },
      error: (error: unknown) => this.errorMessage.set(error instanceof TodoApiError ? error.message : 'Failed to delete category.'),
    });
  }

  createTag(): void {
    const name = this.newTagName.trim();
    if (!name) return;

    this.todoApi.createTag({ name, color: this.newTagColor }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (created) => {
        this.tags.update((items) => [...items, created]);
        this.newTagName = '';
        this.errorMessage.set(null);
      },
      error: (error: unknown) => this.errorMessage.set(error instanceof TodoApiError ? error.message : 'Failed to create tag.'),
    });
  }

  startEditTag(tag: TagDto): void {
    this.editingTagId.set(tag.id);
    this.editTagName = tag.name;
    this.editTagColor = tag.color;
  }

  cancelEditTag(): void {
    this.editingTagId.set(null);
  }

  saveTag(id: number): void {
    const name = this.editTagName.trim();
    if (!name) return;

    this.todoApi.updateTag(id, { name, color: this.editTagColor }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (updated) => {
        this.tags.update((items) =>
          items.map((item) => (item.id === id ? updated : item))
        );
        this.editingTagId.set(null);
        this.errorMessage.set(null);
      },
      error: (error: unknown) => this.errorMessage.set(error instanceof TodoApiError ? error.message : 'Failed to update tag.'),
    });
  }

  deleteTag(id: number): void {
    this.todoApi.deleteTag(id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.tags.update((items) => items.filter((item) => item.id !== id));
        this.errorMessage.set(null);
      },
      error: (error: unknown) => this.errorMessage.set(error instanceof TodoApiError ? error.message : 'Failed to delete tag.'),
    });
  }
}
