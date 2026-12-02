import { vi } from 'vitest';
import { of } from 'rxjs';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { AuthService } from '../core/auth/auth.service';
import { AppointmentsApiService } from '../core/appointments/appointments-api.service';
import { ClinicalRecordsApiService } from '../core/clinical-records/clinical-records-api.service';
import { ClinicalRecord } from '../core/clinical-records/clinical-record.models';
import { ClinicalRecordPage, clinicDateTimeInputFromInstant, clinicDateTimeInputToUtc } from './clinical-record';

describe('ClinicalRecordPage date and time', () => {
  const clinicTimeZone = 'America/Argentina/Buenos_Aires';
  const record: ClinicalRecord = {
    id: 'record-1', patientId: 'patient-1', patientFirstName: 'Ana', patientLastName: 'Paz',
    medicalRecordNumber: 1, startedAt: '2026-11-26T00:00:00Z', lastClinicalActivityAt: null, entries: [],
  };
  const recordWithTreatments: ClinicalRecord = {
    ...record,
    entries: [{
      id: 'entry-1', type: 'Consultation', dentistId: 'dentist-1', dentistFirstName: 'Eva', dentistLastName: 'Sol',
      appointmentId: null, occurredAt: '2026-11-26T13:00:00Z', diagnosis: 'Control', notes: 'Control clínico',
      versions: [],
      treatments: [
        {
          id: 'treatment-partial', dentistId: 'dentist-1', dentistFirstName: 'Eva', dentistLastName: 'Sol',
          type: 'Restoration', occurredAt: '2026-11-26T13:00:00Z', description: 'Restauración de varias piezas',
          priority: 'Medium', status: 'PartiallyCompleted', cost: null,
          teeth: [
            { toothNumber: 11, status: 'Completed', completedAt: '2026-11-26T13:00:00Z', notes: 'Restaurada', resultingToothState: null },
            { toothNumber: 12, status: 'InProgress', completedAt: null, notes: null, resultingToothState: null },
            { toothNumber: 13, status: 'Planned', completedAt: null, notes: null, resultingToothState: null },
            { toothNumber: 14, status: 'Cancelled', completedAt: null, notes: null, resultingToothState: null },
          ],
        },
        {
          id: 'treatment-no-teeth', dentistId: 'dentist-1', dentistFirstName: 'Eva', dentistLastName: 'Sol',
          type: 'Cleaning', occurredAt: '2026-11-26T13:00:00Z', description: 'Limpieza general',
          priority: 'Medium', status: 'Planned', cost: null, teeth: [],
        },
      ],
    }],
  };
  const permissions = new Set(['clinical.records.view', 'clinical.entries.create']);
  let routeQueryParams: Record<string, string>;
  const authMock = { hasPermission: (permission: string) => permissions.has(permission) };
  const clinicalApiMock = {
    get: vi.fn(() => of(record)),
    createEntry: vi.fn(() => of({ id: 'entry-1' })),
  };
  const appointmentsApiMock = {
    complete: vi.fn(),
    scheduleSettings: vi.fn(() => of({
      timeZoneId: clinicTimeZone, defaultAppointmentDurationMinutes: 30, startIncrementMinutes: 15,
    })),
  };

  beforeEach(async () => {
    routeQueryParams = { appointmentId: 'appointment-1' };
    permissions.clear();
    permissions.add('clinical.records.view');
    permissions.add('clinical.entries.create');
    clinicalApiMock.get.mockReturnValue(of(record));
    clinicalApiMock.createEntry.mockReturnValue(of({ id: 'entry-1' }));
    appointmentsApiMock.scheduleSettings.mockReturnValue(of({
      timeZoneId: clinicTimeZone, defaultAppointmentDurationMinutes: 30, startIncrementMinutes: 15,
    }));
    appointmentsApiMock.complete.mockClear();

    await TestBed.configureTestingModule({
      imports: [ClinicalRecordPage],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { get snapshot() { return {
            paramMap: convertToParamMap({ patientId: 'patient-1' }),
            queryParamMap: convertToParamMap(routeQueryParams),
          }; } },
        },
        { provide: AuthService, useValue: authMock },
        { provide: AppointmentsApiService, useValue: appointmentsApiMock },
        { provide: ClinicalRecordsApiService, useValue: clinicalApiMock },
      ],
    }).compileComponents();
  });

  it('initializes datetime-local with the clinic wall-clock time', async () => {
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    await fixture.whenStable();
    const page = fixture.componentInstance as unknown as {
      occurredAt: () => string;
      clinicTimeZone: () => string;
    };
    expect(page.clinicTimeZone()).toBe(clinicTimeZone);
    expect(page.occurredAt()).toBe(clinicDateTimeInputFromInstant(new Date(), clinicTimeZone));
  });

  it('opens a fresh clinic-local attention form from the appointment deep link', async () => {
    routeQueryParams = { appointmentId: 'appointment-1', create: '1' };
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    await fixture.whenStable();
    const page = fixture.componentInstance as unknown as {
      patientId: () => string;
      appointmentId: () => string | null;
      formVisible: () => boolean;
      occurredAt: () => string;
    };

    expect(page.patientId()).toBe('patient-1');
    expect(page.appointmentId()).toBe('appointment-1');
    expect(page.formVisible()).toBe(true);
    expect(page.occurredAt()).toBe(clinicDateTimeInputFromInstant(new Date(), clinicTimeZone));
  });

  it('refreshes the clinic-local time when opening a new attention form', () => {
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    const page = fixture.componentInstance as unknown as {
      occurredAt: () => string;
      clinicTimeZone: () => string;
      formVisible: () => boolean;
      openEntryForm(): void;
    };

    page.openEntryForm();

    expect(page.formVisible()).toBe(true);
    expect(page.occurredAt()).toBe(clinicDateTimeInputFromInstant(new Date(), clinicTimeZone));
  });

  it('resets the date and draft fields after a successful creation', () => {
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    const page = fixture.componentInstance as unknown as {
      occurredAt: { (): string; set(value: string): void };
      clinicTimeZone: () => string;
      diagnosis: { (): string; set(value: string): void };
      notes: { (): string; set(value: string): void };
      treatments: { (): unknown[]; set(value: unknown[]): void };
      selectedTeeth: { (): number[]; set(value: number[]): void };
      completedTeeth: { (): number[]; set(value: number[]): void };
      formVisible: () => boolean;
      openEntryForm(): void;
      submit(): void;
    };
    page.openEntryForm();
    page.occurredAt.set('2026-11-26T10:00');
    page.diagnosis.set('Consulta anterior');
    page.notes.set('Atención anterior');
    page.treatments.set([{ type: 'Restoration' }]);
    page.selectedTeeth.set([11, 12]);
    page.completedTeeth.set([11]);

    page.submit();

    expect(page.formVisible()).toBe(false);
    expect(page.occurredAt()).toBe(clinicDateTimeInputFromInstant(new Date(), clinicTimeZone));
    expect(page.diagnosis()).toBe('');
    expect(page.notes()).toBe('');
    expect(page.treatments()).toEqual([]);
    expect(page.selectedTeeth()).toEqual([]);
    expect(page.completedTeeth()).toEqual([]);
  });

  it('uses a fresh clinic-local time when reopening after cancellation', () => {
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    const page = fixture.componentInstance as unknown as {
      occurredAt: { (): string; set(value: string): void };
      clinicTimeZone: () => string;
      notes: { (): string; set(value: string): void };
      formVisible: () => boolean;
      openEntryForm(): void;
      cancelEntryForm(): void;
    };
    page.openEntryForm();
    page.occurredAt.set('2026-11-26T10:00');
    page.notes.set('Borrador cancelado');
    page.cancelEntryForm();
    expect(page.formVisible()).toBe(false);

    page.openEntryForm();

    expect(page.formVisible()).toBe(true);
    expect(page.occurredAt()).toBe(clinicDateTimeInputFromInstant(new Date(), clinicTimeZone));
    expect(page.notes()).toBe('');
  });

  it('converts 10:00 in Argentina to 13:00 UTC', () => {
    expect(clinicDateTimeInputToUtc('2026-11-26T10:00', clinicTimeZone).toISOString())
      .toBe('2026-11-26T13:00:00.000Z');
  });

  it('submits the selected clinic time once in UTC without changing the other fields', () => {
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    const page = fixture.componentInstance as unknown as {
      occurredAt: { set(value: string): void };
      clinicTimeZone: { set(value: string): void };
      entryType: { set(value: string): void };
      diagnosis: { set(value: string): void };
      notes: { set(value: string): void };
      submit(): void;
    };
    page.clinicTimeZone.set(clinicTimeZone);
    page.occurredAt.set('2026-11-26T10:00');
    page.entryType.set('FollowUp');
    page.diagnosis.set('Control');
    page.notes.set('Observación clínica');
    page.submit();

    expect(clinicalApiMock.createEntry).toHaveBeenCalledWith('patient-1', {
      type: 'FollowUp', occurredAt: '2026-11-26T13:00:00.000Z', notes: 'Observación clínica',
      diagnosis: 'Control', appointmentId: 'appointment-1', treatments: [],
    });
    expect(appointmentsApiMock.complete).not.toHaveBeenCalled();
  });

  it('keeps the existing attention flow without an appointment association', () => {
    routeQueryParams = {};
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    const page = fixture.componentInstance as unknown as {
      appointmentId: () => string | null;
      occurredAt: { set(value: string): void };
      notes: { set(value: string): void };
      openEntryForm(): void;
      submit(): void;
    };
    page.openEntryForm();
    page.occurredAt.set('2026-11-26T10:00');
    page.notes.set('Consulta sin turno');

    page.submit();

    expect(page.appointmentId()).toBeNull();
    expect(clinicalApiMock.createEntry).toHaveBeenCalledWith('patient-1', expect.objectContaining({
      appointmentId: null,
    }));
    expect(appointmentsApiMock.complete).not.toHaveBeenCalled();
  });

  it('shows a stored UTC instant in the clinic time zone without another shift', () => {
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    const page = fixture.componentInstance as unknown as {
      formatDate(value: string): string;
      clinicTimeZone: { set(value: string): void };
    };
    page.clinicTimeZone.set(clinicTimeZone);

    expect(page.formatDate('2026-11-26T13:00:00Z')).toContain('10:00');
    expect(clinicDateTimeInputFromInstant(new Date('2026-11-26T13:00:00Z'), clinicTimeZone))
      .toBe('2026-11-26T10:00');
  });

  it('renders the newest clinical entry before older entries in the API order', async () => {
    const recent = {
      ...recordWithTreatments.entries[0], id: 'entry-recent', occurredAt: '2026-11-27T13:00:00Z', diagnosis: 'Atención reciente',
    };
    const older = {
      ...recordWithTreatments.entries[0], id: 'entry-older', occurredAt: '2026-11-20T13:00:00Z', diagnosis: 'Atención anterior',
    };
    clinicalApiMock.get.mockReturnValue(of({ ...record, entries: [recent, older] }));
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    const headings = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('.entry-card h2'))
      .map((heading) => heading.textContent?.trim());
    expect(headings).toEqual(['Atención reciente', 'Atención anterior']);
  });

  it('does not change the timestamp of an existing clinical entry when resetting the form', async () => {
    clinicalApiMock.get.mockReturnValue(of(recordWithTreatments));
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    await fixture.whenStable();
    const page = fixture.componentInstance as unknown as {
      record: () => ClinicalRecord | null;
      openEntryForm(): void;
      cancelEntryForm(): void;
    };
    const existingOccurredAt = page.record()!.entries[0].occurredAt;

    page.openEntryForm();
    page.cancelEntryForm();

    expect(page.record()!.entries[0].occurredAt).toBe(existingOccurredAt);
  });

  it('shows every tooth with its individual status, completion date and optional notes', async () => {
    clinicalApiMock.get.mockReturnValue(of(recordWithTreatments));
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    const element = fixture.nativeElement as HTMLElement;
    const treatment = element.querySelector('.treatments section')!;
    const toothRows = Array.from(treatment.querySelectorAll('.treatment-tooth'));
    expect(toothRows).toHaveLength(4);
    expect(toothRows.map(row => row.querySelector('.tooth-number')?.textContent?.trim()))
      .toEqual(['Pieza 11', 'Pieza 12', 'Pieza 13', 'Pieza 14']);
    expect(toothRows.map(row => row.querySelector('.tooth-status')?.textContent?.trim()))
      .toEqual(['Completado', 'En curso', 'Planificado', 'Cancelado']);
    expect(toothRows[0].querySelector('.tooth-completed-at')?.textContent).toContain('Finalizada:');
    expect(toothRows[0].querySelector('.tooth-notes')?.textContent).toBe('Restaurada');
    expect(toothRows[1].querySelector('.tooth-completed-at')).toBeNull();
    expect(toothRows[1].querySelector('.tooth-notes')).toBeNull();
  });

  it('keeps the aggregate treatment status separate and renders treatments without teeth', async () => {
    clinicalApiMock.get.mockReturnValue(of(recordWithTreatments));
    const fixture = TestBed.createComponent(ClinicalRecordPage);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    const treatments = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('.treatments section'));
    expect(treatments[0].querySelector('strong')?.textContent?.trim())
      .toBe('Restoration · Estado del tratamiento: Parcialmente realizado');
    expect(treatments[1].querySelector('strong')?.textContent?.trim())
      .toBe('Cleaning · Estado del tratamiento: Planificado');
    expect(treatments[1].querySelector('.treatment-tooth-list')).toBeNull();
    expect(treatments[1].textContent).toContain('Limpieza general');
  });
});
