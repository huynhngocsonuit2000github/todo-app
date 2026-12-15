import { TestBed } from '@angular/core/testing';

import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import { TodoMockService } from '../../../../core/services/todo-mock.service';
import { WorkspaceStateService } from '../../../../core/services/workspace-state.service';
import { StatisticsShellComponent } from './statistics-shell.component';

describe('StatisticsShellComponent', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [StatisticsShellComponent],
      providers: [
        {
          provide: TODO_API_SERVICE,
          useExisting: TodoMockService,
        },
      ],
    }).compileComponents();
  });

  it('renders the Statistics heading and all metric placeholder cards', () => {
    const fixture = TestBed.createComponent(StatisticsShellComponent);
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;

    expect(compiled.querySelector('#statistics-heading')?.textContent?.trim()).toBe('Statistics');
    expect(compiled.querySelectorAll('.stat-card').length).toBe(8);
  });

  it('clears statistics on logout and reloads when switching accounts', () => {
    const mockService = TestBed.inject(TodoMockService);
    const workspaceState = TestBed.inject(WorkspaceStateService);
    workspaceState.syncUser('user-a');

    const fixture = TestBed.createComponent(StatisticsShellComponent);
    fixture.detectChanges();

    expect(fixture.componentInstance.statistics()?.totalCount).toBe(6);

    workspaceState.clearWorkspaceState();
    fixture.detectChanges();
    expect(fixture.componentInstance.statistics()).toBeNull();

    mockService.clear();
    workspaceState.syncUser('user-b');
    fixture.detectChanges();
    expect(fixture.componentInstance.statistics()?.totalCount).toBe(0);
  });
});
