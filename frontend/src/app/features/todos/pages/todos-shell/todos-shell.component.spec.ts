import { TestBed } from '@angular/core/testing';

import { TodosShellComponent } from './todos-shell.component';

describe('TodosShellComponent', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TodosShellComponent],
    }).compileComponents();
  });

  it('renders the Todos workspace heading and capability slots', () => {
    const fixture = TestBed.createComponent(TodosShellComponent);
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;

    expect(compiled.querySelector('#todos-heading')?.textContent?.trim()).toBe('Todos');
    expect(compiled.querySelectorAll('.slot-item').length).toBe(3);
  });
});
