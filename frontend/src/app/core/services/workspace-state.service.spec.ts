import { TestBed } from '@angular/core/testing';

import { THEME_STORAGE_KEY } from './theme.service';
import { WorkspaceStateService } from './workspace-state.service';

describe('WorkspaceStateService', () => {
  let service: WorkspaceStateService;

  beforeEach(() => {
    window.localStorage.clear();
    window.sessionStorage.clear();

    TestBed.configureTestingModule({});
    service = TestBed.inject(WorkspaceStateService);
  });

  afterEach(() => {
    window.localStorage.clear();
    window.sessionStorage.clear();
  });

  it('clears registered reset handlers and per-user storage on account switch while preserving theme', () => {
    const resetSpy = jasmine.createSpy('resetSpy');
    const unregister = service.registerResetHandler(resetSpy);

    window.localStorage.setItem(THEME_STORAGE_KEY, 'dark');
    window.localStorage.setItem('todoapp.workspace.filter', 'high');
    window.sessionStorage.setItem('todoapp.cache.todos', '[1,2]');
    window.sessionStorage.setItem('todoapp.user.draft', 'secret');

    service.syncUser('user-a');
    expect(service.activeUserId()).toBe('user-a');
    expect(service.sessionGeneration()).toBe(1);
    expect(resetSpy).toHaveBeenCalledTimes(1);
    expect(window.localStorage.getItem(THEME_STORAGE_KEY)).toBe('dark');
    expect(window.localStorage.getItem('todoapp.workspace.filter')).toBeNull();
    expect(window.sessionStorage.getItem('todoapp.cache.todos')).toBeNull();
    expect(window.sessionStorage.getItem('todoapp.user.draft')).toBeNull();

    // Syncing the same user (e.g. token refresh) does not wipe workspace state
    service.syncUser('user-a');
    expect(service.sessionGeneration()).toBe(1);
    expect(resetSpy).toHaveBeenCalledTimes(1);

    // Switching to another user resets state and increments generation
    service.syncUser('user-b');
    expect(service.activeUserId()).toBe('user-b');
    expect(service.sessionGeneration()).toBe(2);
    expect(resetSpy).toHaveBeenCalledTimes(2);

    // Clearing workspace state resets activeUserId to null
    service.clearWorkspaceState();
    expect(service.activeUserId()).toBeNull();
    expect(service.sessionGeneration()).toBe(3);
    expect(resetSpy).toHaveBeenCalledTimes(3);

    unregister();
  });
});
