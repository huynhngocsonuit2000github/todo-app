import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject, signal } from '@angular/core';

const WORKSPACE_STORAGE_PREFIXES = ['todoapp.workspace.', 'todoapp.cache.', 'todoapp.user.'];

/**
 * Coordinates clearing of per-user cached workspace state across logout and account switches.
 */
@Injectable({
  providedIn: 'root',
})
export class WorkspaceStateService {
  private readonly document = inject(DOCUMENT);
  private readonly platformId = inject(PLATFORM_ID);
  private readonly resetHandlers = new Set<() => void>();

  private readonly activeUserIdSignal = signal<string | null>(null);
  private readonly sessionGenerationSignal = signal<number>(0);

  readonly activeUserId = this.activeUserIdSignal.asReadonly();
  readonly sessionGeneration = this.sessionGenerationSignal.asReadonly();

  registerResetHandler(handler: () => void): () => void {
    this.resetHandlers.add(handler);
    return () => {
      this.resetHandlers.delete(handler);
    };
  }

  syncUser(userId: string | null): void {
    const normalizedUserId =
      userId !== null && userId.trim().length > 0 ? userId.trim() : null;

    if (normalizedUserId === this.activeUserIdSignal()) {
      return;
    }

    this.invokeResetHandlers();
    this.clearStoredWorkspaceState();
    this.activeUserIdSignal.set(normalizedUserId);
    this.sessionGenerationSignal.update((generation) => generation + 1);
  }

  clearWorkspaceState(): void {
    this.invokeResetHandlers();
    this.clearStoredWorkspaceState();
    this.activeUserIdSignal.set(null);
    this.sessionGenerationSignal.update((generation) => generation + 1);
  }

  private invokeResetHandlers(): void {
    for (const handler of this.resetHandlers) {
      handler();
    }
  }

  private clearStoredWorkspaceState(): void {
    if (!isPlatformBrowser(this.platformId)) {
      return;
    }

    const win = this.document?.defaultView;
    if (!win) {
      return;
    }

    this.clearPrefixedStorage(win.localStorage);
    this.clearPrefixedStorage(win.sessionStorage);
  }

  private clearPrefixedStorage(storage: Storage | undefined): void {
    if (!storage) {
      return;
    }

    try {
      const keysToRemove: string[] = [];
      for (let i = 0; i < storage.length; i++) {
        const key = storage.key(i);
        if (
          key !== null &&
          WORKSPACE_STORAGE_PREFIXES.some((prefix) => key.startsWith(prefix))
        ) {
          keysToRemove.push(key);
        }
      }

      for (const key of keysToRemove) {
        storage.removeItem(key);
      }
    } catch {
      // Ignore storage access errors in restricted browser contexts.
    }
  }
}
