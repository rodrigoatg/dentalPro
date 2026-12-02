import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { AdminApiService } from '../core/admin/admin-api.service';
import { AuthService } from '../core/auth/auth.service';
import { AdminPage } from './admin-page';

describe('AdminPage user administration', () => {
  const users = [
    { id: '1', userName: 'ana.dentist', email: 'ana@example.test', firstName: 'Ana', lastName: 'Perez', isActive: true, roles: ['Dentist'], createdAt: '2026-01-01' },
    { id: '2', userName: 'bob.reception', email: 'bob@example.test', firstName: 'Roberto', lastName: 'Lopez', isActive: true, roles: ['Receptionist'], createdAt: '2026-01-02' },
  ];
  let api: any;
  let fixture: ComponentFixture<AdminPage>;
  let page: any;
  let permissions: Set<string>;

  beforeEach(() => {
    permissions = new Set(['users.view', 'users.profile.manage', 'users.roles.manage', 'users.status.manage', 'roles.view', 'permissions.view']);
    api = {
      listUsers: vi.fn().mockReturnValue(of(users)), createUser: vi.fn(), updateUser: vi.fn(),
      setUserRoles: vi.fn().mockReturnValue(of(users[0])), setUserStatus: vi.fn().mockReturnValue(of(users[0])),
      listRoles: vi.fn().mockReturnValue(of([{ id: 'r1', name: 'Dentist' }, { id: 'r2', name: 'Receptionist' }])),
      listPermissions: vi.fn().mockReturnValue(of([])),
      getRolePermissions: vi.fn().mockReturnValue(of({ roleId: 'r1', roleName: 'Dentist', catalog: [], assignedCodes: [] })),
      setRolePermissions: vi.fn().mockReturnValue(of({ roleId: 'r1', roleName: 'Dentist', catalog: [], assignedCodes: [] })),
    };
    TestBed.configureTestingModule({
      imports: [AdminPage],
      providers: [
        { provide: AdminApiService, useValue: api },
        { provide: AuthService, useValue: { hasPermission: (code: string) => permissions.has(code) } },
      ],
    });
    fixture = TestBed.createComponent(AdminPage);
    page = fixture.componentInstance as any;
    fixture.detectChanges();
  });

  it('shows an Edit button on every row for profile managers and opens the selected account', () => {
    const headings = Array.from(fixture.nativeElement.querySelectorAll('th')).map((node: any) => node.textContent.trim());
    expect(headings).toContain('ACCIONES');
    const editButtons = Array.from(fixture.nativeElement.querySelectorAll('tbody button')).filter((button: any) => button.textContent.trim() === 'Editar') as HTMLButtonElement[];
    expect(editButtons).toHaveLength(2);
    editButtons[1].click();
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Editar usuario');
    expect(page.editForm.getRawValue()).toMatchObject({ userName: 'bob.reception', email: 'bob@example.test', firstName: 'Roberto', lastName: 'Lopez' });
    expect(fixture.nativeElement.querySelector('input[formControlName="userName"]').readOnly).toBe(true);
    expect(fixture.nativeElement.querySelector('input[formControlName="password"]')).toBeNull();
  });

  it('saves through the update endpoint, cancel leaves the account unchanged, and API errors stay in the modal', () => {
    page.openEditForm(users[0]);
    page.editForm.controls.firstName.setValue('Changed');
    page.userFormVisible.set(false);
    expect(api.updateUser).not.toHaveBeenCalled();
    expect(page.users()[0].firstName).toBe('Ana');

    page.openEditForm(users[0]);
    api.updateUser.mockReturnValue(of({ ...users[0], firstName: 'Changed' }));
    page.saveUser();
    expect(api.updateUser).toHaveBeenCalledWith('1', expect.objectContaining({
      email: 'ana@example.test', firstName: 'Ana', lastName: 'Perez', roles: ['Dentist'], isActive: true,
    }));

    page.openEditForm(users[0]);
    api.updateUser.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 409, error: { title: 'Last administrator cannot be deactivated.' } })));
    page.saveUser();
    fixture.detectChanges();
    expect(page.userFormVisible()).toBe(true);
    expect(fixture.nativeElement.querySelector('[role="alert"]').textContent).toContain('Last administrator cannot be deactivated.');
  });

  it('searches partial, case-insensitive username, name, surname and email and clears the filter', () => {
    for (const query of ['ANA.DEN', 'aNa', 'PERE', 'EXAMPLE.TEST']) {
      page.searchText.set(query);
      expect(page.visibleUsers().length).toBeGreaterThan(0);
    }
    page.searchText.set('missing');
    expect(page.visibleUsers()).toEqual([]);
    page.searchText.set('');
    expect(page.visibleUsers().length).toBe(2);
  });

  it('shows password requirements, keeps creation open on backend error and closes on success', () => {
    page.openCreateForm();
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Mínimo 6 caracteres');
    page.createForm.setValue({ userName: 'new.user', email: '', firstName: 'New', lastName: 'User', password: 'weak' });
    expect(page.createForm.controls.password.invalid).toBe(true);
    page.createForm.controls.password.setValue('Strong-Password-42!');
    api.createUser.mockReturnValue(throwError(() => new HttpErrorResponse({
      status: 400, error: { title: 'Password rejected by server' },
    })));
    page.createUser();
    expect(page.userFormVisible()).toBe(true);
    expect(page.modalError()).toBe('Password rejected by server');

    api.createUser.mockReturnValue(of({ ...users[0], id: '3', userName: 'new.user' }));
    page.createUser();
    expect(page.userFormVisible()).toBe(false);
  });
});
