import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';

import { AuthService } from '../../../../core/services/auth.service';
import { TODO_API_SERVICE } from '../../../../core/services/todo-api.token';
import { AccountService } from '../../../account/services/account.service';
import { SettingsShellComponent } from './settings-shell.component';

describe('SettingsShellComponent', () => {
  let component: SettingsShellComponent;
  let fixture: ComponentFixture<SettingsShellComponent>;

  const mockAccountService = {
    getProfile: jasmine.createSpy('getProfile').and.returnValue(
      of({
        id: 'user-1',
        email: 'user@example.com',
        displayName: 'Test User',
        phoneNumber: null,
        createdAtUtc: '2026-12-15T08:00:00.000Z',
        activeSessionCount: 1,
      })
    ),
    updateProfile: jasmine.createSpy('updateProfile'),
    changePassword: jasmine.createSpy('changePassword'),
  };

  const mockApi = {
    listCategories: jasmine.createSpy('listCategories').and.returnValue(
      of([{ id: 1, name: 'Work', color: '#3b82f6' }])
    ),
    createCategory: jasmine.createSpy('createCategory').and.returnValue(
      of({ id: 2, name: 'Personal', color: '#10b981' })
    ),
    updateCategory: jasmine.createSpy('updateCategory').and.returnValue(
      of({ id: 1, name: 'Office', color: '#ef4444' })
    ),
    deleteCategory: jasmine.createSpy('deleteCategory').and.returnValue(of(undefined)),
    listTags: jasmine.createSpy('listTags').and.returnValue(
      of([{ id: 1, name: 'Urgent', color: '#ef4444' }])
    ),
    createTag: jasmine.createSpy('createTag').and.returnValue(
      of({ id: 2, name: 'Quick', color: '#f59e0b' })
    ),
    updateTag: jasmine.createSpy('updateTag').and.returnValue(
      of({ id: 1, name: 'Critical', color: '#ef4444' })
    ),
    deleteTag: jasmine.createSpy('deleteTag').and.returnValue(of(undefined)),
  };

  beforeEach(async () => {
    Object.values(mockApi).forEach((spy) => spy.calls.reset());
    mockAccountService.getProfile.calls.reset();

    await TestBed.configureTestingModule({
      imports: [SettingsShellComponent],
      providers: [
        { provide: TODO_API_SERVICE, useValue: mockApi },
        { provide: AccountService, useValue: mockAccountService },
        {
          provide: AuthService,
          useValue: { rememberMe: signal(false).asReadonly() },
        },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(SettingsShellComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create and load account profile, categories, and tags', () => {
    expect(component).toBeTruthy();
    expect(mockAccountService.getProfile).toHaveBeenCalled();
    expect(component.categories().length).toBe(1);
    expect(component.tags().length).toBe(1);
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('app-account-management')
    ).not.toBeNull();
  });

  it('should create a new category', () => {
    component.newCategoryName = 'Personal';
    component.newCategoryColor = '#10b981';
    component.createCategory();
    expect(mockApi.createCategory).toHaveBeenCalledWith({ name: 'Personal', color: '#10b981' });
    expect(component.categories().length).toBe(2);
  });

  it('creates and deletes a tag', () => {
    const fixture = TestBed.createComponent(SettingsShellComponent);
    fixture.detectChanges();
    const component = fixture.componentInstance;

    component.newTagName = 'Urgent';
    component.newTagColor = '#ef4444';
    component.createTag();

    expect(mockApi.createTag).toHaveBeenCalledWith({ name: 'Urgent', color: '#ef4444' });
    expect(component.tags().length).toBe(2);

    component.deleteTag(1);
    expect(mockApi.deleteTag).toHaveBeenCalledWith(1);
    expect(component.tags().length).toBe(1);
  });
});
