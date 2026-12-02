import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { signal } from '@angular/core';
import { AuthService } from './core/auth/auth.service';
import { App } from './app';

describe('App', () => {
  let permissions: Set<string>;
  const authMock = {
    isAuthenticated: signal(true),
    user: signal({ id: 'u1', userName: 'ana', email: null, firstName: 'Ana', lastName: 'Dentist', isActive: true, roles: ['Dentist'], effectivePermissions: ['patients.view'] }),
    hasPermission: (code: string) => permissions.has(code),
    authorizationMessage: signal(''),
    dismissAuthorizationMessage: () => undefined,
    logout: () => undefined,
  };

  beforeEach(async () => {
    permissions = new Set(['patients.view']);
    authMock.isAuthenticated.set(true);
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([]), { provide: AuthService, useValue: authMock }],
    }).compileComponents();
  });

  it('should create the application shell', () => {
    const fixture = TestBed.createComponent(App);
    expect(fixture.componentInstance).toBeTruthy();
  });

  it('should render the DentalPro identity and main navigation', () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('.brand')?.textContent).toContain('DentalPro');
    expect(compiled.querySelector('.main-nav')?.textContent).toContain('Pacientes');
  });

  it('shows only the permitted primary destinations and omits unavailable clinical modules', () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const nav = element.querySelector('nav[aria-label="Navegación principal"]')!;
    expect(nav.textContent).toContain('Dashboard');
    expect(nav.textContent).toContain('Pacientes');
    expect(nav.textContent).not.toContain('Agenda');
    expect(nav.textContent).not.toContain('Administración');
    expect(element.querySelector('.admin-nav')).toBeNull();
    expect(element.querySelector('.sidebar')?.textContent).not.toContain('Tratamientos');
    expect(element.querySelector('.sidebar')?.textContent).not.toContain('Odontograma');
  });

  it('shows Administration in its own section for any administrative permission', () => {
    for (const permission of ['users.view', 'roles.view', 'permissions.view']) {
      permissions = new Set([permission]);
      const fixture = TestBed.createComponent(App);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      expect(element.querySelector('.admin-section-label')?.textContent).toContain('ADMINISTRACIÓN');
      expect(element.querySelector('.admin-nav a')?.getAttribute('href')).toBe('/admin');
      expect(element.querySelector('nav[aria-label="Navegación principal"]')?.textContent)
        .not.toContain('Administración');
    }
  });

  it('hides Administration when all administrative permissions are absent', () => {
    permissions = new Set(['patients.view', 'appointments.view']);
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector('.admin-section-label')).toBeNull();
    expect(element.querySelector('.admin-nav')).toBeNull();
    expect(element.querySelector('nav[aria-label="Navegación principal"]')?.textContent).toContain('Agenda');
  });
});
