import { TestBed } from '@angular/core/testing';

import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import { TodoMockService } from '../../../../core/services/todo-mock.service';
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
});
