import { TestBed } from '@angular/core/testing';

import type { TodoStatisticsDto } from '../../../../core/models/todo.models';
import { TodoStatisticsPanelComponent } from './todo-statistics-panel.component';

describe('TodoStatisticsPanelComponent', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TodoStatisticsPanelComponent],
    }).compileComponents();
  });

  it('renders all 8 statistic cards with default zero values when statistics is null', () => {
    const fixture = TestBed.createComponent(TodoStatisticsPanelComponent);
    fixture.detectChanges();

    const cards = fixture.nativeElement.querySelectorAll('.stat-card') as NodeListOf<HTMLElement>;
    expect(cards.length).toBe(8);
    expect(cards[0].querySelector('.stat-value')?.textContent?.trim()).toBe('0');
    expect(cards[7].querySelector('.stat-value')?.textContent?.trim()).toBe('0%');
  });

  it('renders counts and completion rate from TodoStatisticsDto', () => {
    const stats: TodoStatisticsDto = {
      totalCount: 10,
      completedCount: 4,
      activeCount: 6,
      overdueCount: 2,
      dueTodayCount: 1,
      upcomingCount: 3,
      noDeadlineCount: 4,
      completionRate: 40,
      computedAtUtc: '2026-12-13T08:00:00Z',
    };

    const fixture = TestBed.createComponent(TodoStatisticsPanelComponent);
    fixture.componentRef.setInput('statistics', stats);
    fixture.detectChanges();

    const getValue = (statId: string): string | undefined =>
      fixture.nativeElement
        .querySelector(`[data-stat-id="${statId}"] .stat-value`)
        ?.textContent?.trim();

    expect(getValue('total')).toBe('10');
    expect(getValue('active')).toBe('6');
    expect(getValue('completed')).toBe('4');
    expect(getValue('overdue')).toBe('2');
    expect(getValue('dueToday')).toBe('1');
    expect(getValue('upcoming')).toBe('3');
    expect(getValue('noDeadline')).toBe('4');
    expect(getValue('completionRate')).toBe('40%');
  });

  it('displays loading and error states when provided', () => {
    const fixture = TestBed.createComponent(TodoStatisticsPanelComponent);
    fixture.componentRef.setInput('loading', true);
    fixture.componentRef.setInput('errorMessage', 'Failed to load');
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('[role="status"]')?.textContent?.trim()).toContain(
      'Loading statistics...'
    );
    expect(compiled.querySelector('[role="alert"]')?.textContent?.trim()).toBe('Failed to load');
  });
});
