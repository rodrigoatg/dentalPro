import { Observable, of, Subject } from 'rxjs';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AuthService } from '../core/auth/auth.service';
import { AppointmentsApiService } from '../core/appointments/appointments-api.service';
import { PatientsApiService } from '../core/patients/patients-api.service';
import { PatientListItem } from '../core/patients/patient.models';
import { Agenda } from './agenda';

describe('Agenda', () => {
  const permissions = new Set<string>();
  let currentUserId = 'dentist-1';
  const authMock = {
    hasPermission: (permission: string) => permissions.has(permission),
    user: () => ({ id: currentUserId }),
    canRegisterClinicalAttentionFor: (dentistId: string) =>
      permissions.has('clinical.records.view') && permissions.has('clinical.entries.create') && currentUserId === dentistId,
  };
  let patientSearchCalls: (string | undefined)[];
  let patientDirectory: PatientListItem[];
  let appointmentListCalls: { from: string; to: string; dentistId?: string }[];
  let appointmentListImpl: (from: string, to: string, dentistId?: string) => Observable<any[]>;
  let confirmedAppointmentIds: string[];
  const apiMock = {
    list: (from: string, to: string, dentistId?: string) => {
      appointmentListCalls.push({ from, to, dentistId });
      return appointmentListImpl(from, to, dentistId);
    }, confirm: (id: string) => { confirmedAppointmentIds.push(id); return of({}); },
    dentists: () => of([]), scheduleSettings: () => of({ timeZoneId: 'UTC', defaultAppointmentDurationMinutes: 30, startIncrementMinutes: 15 }),
    schedule: () => of({ id: 's1', timeZoneId: 'UTC', defaultAppointmentDurationMinutes: 30, startIncrementMinutes: 15, weeklyIntervals: [], dateExceptions: [] }),
    availability: () => of({ availableIntervals: [], defaultAppointmentDurationMinutes: 30, startIncrementMinutes: 15 }),
  };
  const patientsMock = {
    list: (search?: string) => {
      patientSearchCalls.push(search);
      return of(search ? patientDirectory : []);
    },
  };

  beforeEach(async () => {
    permissions.clear();
    currentUserId = 'dentist-1';
    patientSearchCalls = [];
    appointmentListCalls = [];
    confirmedAppointmentIds = [];
    appointmentListImpl = () => of([]);
    patientDirectory = [];
    await TestBed.configureTestingModule({
      imports: [Agenda],
      providers: [
        provideRouter([{ path: 'appointments', component: Agenda }]),
        { provide: AuthService, useValue: authMock },
        { provide: AppointmentsApiService, useValue: apiMock },
        { provide: PatientsApiService, useValue: patientsMock },
      ],
    }).compileComponents();
  });

  it('hides creation and schedule administration when effective permissions are absent', () => {
    permissions.add('appointments.view');
    const fixture = TestBed.createComponent(Agenda);
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).not.toContain('Nuevo turno');
    expect(text).not.toContain('Configurar horarios');
  });

  it('shows actions only for effective create and schedule management permissions', () => {
    permissions.add('appointments.view');
    permissions.add('appointments.create');
    permissions.add('appointments.schedule.manage');
    const fixture = TestBed.createComponent(Agenda);
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Nuevo turno');
    expect(text).toContain('Configurar horarios');
  });

  it('reloads the selected period when the patient query filter is removed and preserves the authenticated dentist scope', async () => {
    const appointment = (id: string, patientId: string) => ({
      appointmentId: id, patientId, patientFirstName: 'Ana', patientLastName: 'Paz',
      dentistId: currentUserId, dentistFirstName: 'Eva', dentistLastName: 'Sol',
      startDateTime: '2026-12-14T15:00:00Z', endDateTime: '2026-12-14T15:30:00Z', durationMinutes: 30,
      status: 'Scheduled', notes: null, rescheduledFromAppointmentId: null,
      createdAt: '2026-12-14T12:00:00Z', updatedAt: '2026-12-14T12:00:00Z',
    });
    const allAppointments = [appointment('for-patient-1', 'patient-1'), appointment('for-patient-2', 'patient-2')];
    appointmentListImpl = () => of(allAppointments);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/appointments?patientId=patient-1&view=week', Agenda);
    const component = harness.routeDebugElement!.componentInstance as unknown as {
      weekStart: { set(value: string): void };
      patientFilterId: () => string | null;
      weekDays: () => { appointments: { appointmentId: string }[] }[];
      loadAppointments(): void;
    };
    component.weekStart.set('2026-12-14');
    harness.fixture.detectChanges(false);
    expect(component.patientFilterId()).toBe('patient-1');
    expect(component.weekDays()[0].appointments.map(item => item.appointmentId)).toEqual(['for-patient-1']);
    component.loadAppointments();
    const callCount = appointmentListCalls.length;

    harness.routeNativeElement!.querySelector<HTMLButtonElement>('.notice button')!.click();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges(false);

    expect(component.patientFilterId()).toBeNull();
    const currentUrl = TestBed.inject(Router).url;
    expect(currentUrl).toContain('view=week');
    expect(currentUrl).not.toContain('patientId=');
    expect(appointmentListCalls).toHaveLength(callCount + 1);
    expect(appointmentListCalls.at(-1)).toMatchObject({ dentistId: undefined });
    expect(appointmentListCalls.at(-1)!.from).toBe(appointmentListCalls[callCount - 1].from);
    expect(appointmentListCalls.at(-1)!.to).toBe(appointmentListCalls[callCount - 1].to);
    expect(currentUserId).toBe('dentist-1');
    expect(component.weekDays()[0].appointments.map(item => item.appointmentId)).toEqual(['for-patient-1', 'for-patient-2']);
  });

  it('does not let a slower obsolete appointment response overwrite the newest request', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/appointments', Agenda);
    const pending: Subject<any[]>[] = [];
    appointmentListImpl = () => {
      const response = new Subject<any[]>();
      pending.push(response);
      return response;
    };
    const component = harness.routeDebugElement!.componentInstance as unknown as {
      loadAppointments(): void;
      appointments: { (): any[] };
    };
    component.loadAppointments();
    component.loadAppointments();
    pending[1].next([{ appointmentId: 'latest' }]);
    pending[0].next([{ appointmentId: 'obsolete' }]);
    expect(component.appointments().map(item => item.appointmentId)).toEqual(['latest']);
  });

  it('shows patient and clinical navigation from an appointment only with their permissions', () => {
    const renderAppointment = (permissionCodes: string[], status = 'Scheduled') => {
      permissions.clear();
      permissionCodes.forEach((permission) => permissions.add(permission));
      const fixture = TestBed.createComponent(Agenda);
      fixture.detectChanges();
      const page = fixture.componentInstance as unknown as {
        appointments: { set(value: object[]): void };
        settings: { set(value: { timeZoneId: string; defaultAppointmentDurationMinutes: number; startIncrementMinutes: number }): void };
        weekStart: () => string;
      };
      page.settings.set({ timeZoneId: 'UTC', defaultAppointmentDurationMinutes: 30, startIncrementMinutes: 15 });
      const date = page.weekStart();
      page.appointments.set([{
        appointmentId: 'appointment-1', patientId: 'patient-1', patientFirstName: 'Ana', patientLastName: 'Paz',
        dentistId: 'dentist-1', dentistFirstName: 'Eva', dentistLastName: 'Sol',
        startDateTime: `${date}T15:00:00Z`, endDateTime: `${date}T15:30:00Z`, durationMinutes: 30,
        status, notes: null, rescheduledFromAppointmentId: null,
        createdAt: `${date}T12:00:00Z`, updatedAt: `${date}T12:00:00Z`,
      }]);
      fixture.detectChanges(false);
      return { fixture, element: fixture.nativeElement as HTMLElement };
    };

    const withoutPatientOrClinicalAccess = renderAppointment(['appointments.view']);
    expect(withoutPatientOrClinicalAccess.element.querySelector('a.patient-name')).toBeNull();
    expect(withoutPatientOrClinicalAccess.element.querySelector('.clinical-record-link')).toBeNull();
    expect(withoutPatientOrClinicalAccess.element.querySelector('.clinical-register-link')).toBeNull();
    withoutPatientOrClinicalAccess.fixture.destroy();

    const withPatientAndClinicalAccess = renderAppointment([
      'appointments.view', 'patients.view', 'clinical.records.view', 'clinical.entries.create', 'appointments.complete',
    ], 'Confirmed');
    expect(withPatientAndClinicalAccess.element.querySelector('a.patient-name')?.getAttribute('href')).toBe('/patients/patient-1');
    expect(withPatientAndClinicalAccess.element.querySelector('.clinical-record-link')?.getAttribute('href'))
      .toBe('/patients/patient-1/medical-record?appointmentId=appointment-1');
    expect(withPatientAndClinicalAccess.element.querySelector('.clinical-register-link')?.getAttribute('href'))
      .toBe('/patients/patient-1/medical-record?appointmentId=appointment-1&create=1');
    expect(Array.from(withPatientAndClinicalAccess.element.querySelectorAll('button'))
      .some(button => button.textContent?.trim() === 'Completar')).toBe(true);
    withPatientAndClinicalAccess.fixture.destroy();

    const scheduledWithPermissions = renderAppointment([
      'appointments.view', 'patients.view', 'clinical.records.view', 'clinical.entries.create',
      'appointments.confirm', 'appointments.complete',
    ], 'Scheduled');
    expect(scheduledWithPermissions.element.querySelector('.clinical-register-link')).toBeNull();
    expect(Array.from(scheduledWithPermissions.element.querySelectorAll('button')).some(button => button.textContent?.trim() === 'Confirmar')).toBe(true);
    expect(Array.from(scheduledWithPermissions.element.querySelectorAll('button'))
      .some(button => button.textContent?.trim() === 'Completar')).toBe(false);
    scheduledWithPermissions.fixture.destroy();

    const completedWithPermissions = renderAppointment([
      'appointments.view', 'patients.view', 'clinical.records.view', 'clinical.entries.create', 'appointments.complete',
    ], 'Completed');
    expect(completedWithPermissions.element.querySelector('.clinical-register-link')).toBeNull();
    expect(Array.from(completedWithPermissions.element.querySelectorAll('button'))
      .some(button => button.textContent?.trim() === 'Completar')).toBe(false);
    completedWithPermissions.fixture.destroy();

    const withoutCreateAccess = renderAppointment(['appointments.view', 'clinical.records.view']);
    expect(withoutCreateAccess.element.querySelector('.clinical-register-link')).toBeNull();
    withoutCreateAccess.fixture.destroy();

    const withoutReadAccess = renderAppointment(['appointments.view', 'clinical.entries.create']);
    expect(withoutReadAccess.element.querySelector('.clinical-register-link')).toBeNull();
    withoutReadAccess.fixture.destroy();

    currentUserId = 'another-dentist';
    const outsideDentistScope = renderAppointment([
      'appointments.view', 'clinical.records.view', 'clinical.entries.create',
    ]);
    expect(outsideDentistScope.element.querySelector('.clinical-register-link')).toBeNull();
    outsideDentistScope.fixture.destroy();
  });

  it('shows attention registration immediately after confirming a dentist appointment', async () => {
    permissions.add('appointments.view');
    permissions.add('appointments.confirm');
    permissions.add('clinical.records.view');
    permissions.add('clinical.entries.create');
    let currentStatus = 'Scheduled';
    const today = new Date().toISOString().slice(0, 10);
    appointmentListImpl = () => of([{
      appointmentId: 'confirm-me', patientId: 'patient-1', patientFirstName: 'Ana', patientLastName: 'Paz',
      dentistId: currentUserId, dentistFirstName: 'Eva', dentistLastName: 'Sol',
      startDateTime: `${today}T15:00:00Z`, endDateTime: `${today}T15:30:00Z`, durationMinutes: 30,
      status: currentStatus, notes: null, rescheduledFromAppointmentId: null,
      createdAt: `${today}T12:00:00Z`, updatedAt: `${today}T12:00:00Z`,
    }]);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/appointments', Agenda);
    const element = harness.routeNativeElement!;
    expect(element.querySelector('.clinical-register-link')).toBeNull();
    const confirmButton = Array.from(element.querySelectorAll('button')).find(button => button.textContent?.trim() === 'Confirmar');
    expect(confirmButton).toBeTruthy();

    currentStatus = 'Confirmed';
    confirmButton!.click();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect(confirmedAppointmentIds).toEqual(['confirm-me']);
    expect(element.querySelector('.clinical-register-link')?.getAttribute('href'))
      .toBe('/patients/patient-1/medical-record?appointmentId=confirm-me&create=1');
  });

  it('opens the existing creation dialog from the dashboard deep link with the selected date', async () => {
    permissions.add('appointments.view');
    permissions.add('appointments.create');
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/appointments?create=1&date=2026-11-20', Agenda);
    expect(harness.routeNativeElement?.textContent).toContain('Nuevo turno');
    expect(harness.routeNativeElement?.querySelector<HTMLInputElement>('input[name="appointmentDate"]')?.value)
      .toBe('2026-11-20');
  });

  it('searches patients on demand, retains the selected ID, and allows replacing the selection', async () => {
    permissions.add('appointments.view');
    permissions.add('appointments.create');
    permissions.add('patients.view');
    const firstPatient: PatientListItem = {
      id: 'patient-1', documentType: 'DNI', documentNumber: '12345', firstName: 'Ana', lastName: 'Paz',
      dateOfBirth: null, phone: null, email: null, isActive: true, createdAt: '2026-01-01T00:00:00Z', medicalRecordNumber: 1,
    };
    const secondPatient: PatientListItem = { ...firstPatient, id: 'patient-2', documentNumber: '67890', firstName: 'Sol', lastName: 'Luz' };
    patientDirectory = [firstPatient];
    const fixture = TestBed.createComponent(Agenda);
    fixture.detectChanges();
    expect(patientSearchCalls).toEqual([]);

    const component = fixture.componentInstance as unknown as {
      openCreate: () => void;
      searchPatients: (value: string) => void;
      selectedPatientId: () => string;
    };
    component.openCreate();
    fixture.detectChanges();
    component.searchPatients('  Ana   Paz ');
    await new Promise((resolve) => setTimeout(resolve, 275));
    fixture.detectChanges();
    expect(patientSearchCalls).toEqual(['Ana Paz']);
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Paz, Ana');

    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('[role="option"]')!.click();
    fixture.detectChanges();
    expect(component.selectedPatientId()).toBe('patient-1');
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('DNI 12345');

    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('.selected-patient button')!.click();
    patientDirectory = [secondPatient];
    fixture.detectChanges();
    component.searchPatients('678');
    await new Promise((resolve) => setTimeout(resolve, 275));
    fixture.detectChanges();
    expect(patientSearchCalls).toEqual(['Ana Paz', '678']);
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('[role="option"]')!.click();
    expect(component.selectedPatientId()).toBe('patient-2');
    expect(patientSearchCalls).not.toContain(undefined);
  });
});
