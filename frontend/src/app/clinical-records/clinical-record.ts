import { HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthService } from '../core/auth/auth.service';
import { AppointmentsApiService } from '../core/appointments/appointments-api.service';
import { ClinicalRecordsApiService } from '../core/clinical-records/clinical-records-api.service';
import { ClinicalRecord, CreateClinicalEntryRequest, DentalCondition, DentalConditionCode, DentalConditionHistoryEvent, DentalConditionStatus, DentalSurface } from '../core/clinical-records/clinical-record.models';
import { OdontogramView } from './odontogram-view';

interface DraftTreatment { type: string; description: string; status: string; priority: string; cost: string; toothNumbers: number[]; completedToothNumbers: number[]; }

@Component({
  selector: 'app-clinical-record',
  imports: [FormsModule, RouterLink, OdontogramView],
  templateUrl: './clinical-record.html',
  styleUrl: './clinical-record.css',
})
export class ClinicalRecordPage implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly api = inject(ClinicalRecordsApiService);
  private readonly appointmentsApi = inject(AppointmentsApiService);
  private readonly browserTimeZone = Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC';
  protected readonly auth = inject(AuthService);
  protected readonly record = signal<ClinicalRecord | null>(null);
  protected readonly odontogramHistory = signal<DentalConditionHistoryEvent[] | null>(null);
  protected readonly historyVisible = signal(false);
  protected readonly historyLoading = signal(false);
  protected readonly historyLoaded = signal(false);
  protected readonly historyError = signal('');
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly error = signal('');
  protected readonly message = signal('');
  protected readonly patientId = signal('');
  protected readonly appointmentId = signal<string | null>(null);
  protected readonly formVisible = signal(false);
  protected readonly timeZoneLoading = signal(true);
  protected readonly clinicTimeZone = signal(this.browserTimeZone);
  protected readonly entryType = signal('Consultation');
  protected readonly occurredAt = signal('');
  protected readonly diagnosis = signal('');
  protected readonly notes = signal('');
  protected readonly treatmentType = signal('Other');
  protected readonly treatments = signal<DraftTreatment[]>([]);
  protected readonly selectedTeeth = signal<number[]>([]);
  protected readonly completedTeeth = signal<number[]>([]);
  protected readonly conditionTooth = signal<number | null>(null);
  protected readonly conditionSurfaces = signal<DentalSurface[]>([]);
  protected readonly conditionCode = signal<DentalConditionCode>('Caries');
  protected readonly conditionNotes = signal('');
  protected readonly pendingConditions = signal<{ toothNumber: number; code: DentalConditionCode; surface: DentalSurface | null; notes: string | null }[]>([]);
  protected readonly pendingResolutions = signal<string[]>([]);
  protected readonly conditionError = signal('');
  protected readonly conditionCodes: { code: DentalConditionCode; label: string }[] = [
    { code: 'Healthy', label: 'Sana' }, { code: 'Caries', label: 'Caries' },
    { code: 'Restoration', label: 'Restauración' }, { code: 'Crown', label: 'Corona' },
    { code: 'Fracture', label: 'Fractura' }, { code: 'Missing', label: 'Ausente' },
    { code: 'Implant', label: 'Implante' }, { code: 'Endodontics', label: 'Endodoncia' },
    { code: 'Sealant', label: 'Sellador' },
  ];
  protected readonly treatmentError = signal('');
  protected readonly toothRows = [18,17,16,15,14,13,12,11,21,22,23,24,25,26,27,28,38,37,36,35,34,33,32,31,41,42,43,44,45,46,47,48];
  protected readonly canCreateEntry = () => this.auth.hasPermission('clinical.entries.create');
  protected readonly canCreateTreatment = () => this.auth.hasPermission('clinical.treatments.create');

  protected openEntryForm(): void {
    this.resetEntryForm();
    this.error.set('');
    this.formVisible.set(true);
  }
  protected cancelEntryForm(): void {
    this.resetEntryForm();
    this.formVisible.set(false);
  }
  private resetEntryForm(): void {
    this.entryType.set('Consultation');
    this.occurredAt.set(clinicDateTimeInputFromInstant(new Date(), this.clinicTimeZone()));
    this.diagnosis.set('');
    this.notes.set('');
    this.treatmentType.set('Other');
    this.treatments.set([]);
    this.selectedTeeth.set([]);
    this.completedTeeth.set([]);
    this.conditionTooth.set(null);
    this.conditionSurfaces.set([]);
    this.conditionCode.set('Caries');
    this.conditionNotes.set('');
    this.pendingConditions.set([]);
    this.pendingResolutions.set([]);
    this.conditionError.set('');
    this.treatmentDescription = '';
    this.treatmentStatus = 'Planned';
    this.treatmentError.set('');
  }

  ngOnInit(): void {
    this.patientId.set(this.route.snapshot.paramMap.get('patientId') ?? '');
    this.appointmentId.set(this.route.snapshot.queryParamMap.get('appointmentId'));
    this.loadClinicTimeZone();
    this.load();
  }
  private loadClinicTimeZone(): void {
    this.appointmentsApi.scheduleSettings().subscribe({
      next: settings => this.setClinicTimeZone(settings.timeZoneId),
      error: () => this.setClinicTimeZone(this.browserTimeZone),
    });
  }
  private setClinicTimeZone(timeZone: string): void {
    try {
      this.occurredAt.set(clinicDateTimeInputFromInstant(new Date(), timeZone));
      this.clinicTimeZone.set(timeZone);
    } catch {
      this.clinicTimeZone.set(this.browserTimeZone);
      this.occurredAt.set(clinicDateTimeInputFromInstant(new Date(), this.browserTimeZone));
    }
    this.timeZoneLoading.set(false);
    if (this.appointmentId() && this.route.snapshot.queryParamMap.get('create') === '1' && this.canCreateEntry()) {
      this.openEntryForm();
    }
  }
  protected load(): void {
    this.loading.set(true); this.error.set('');
    this.odontogramHistory.set(null);
    this.historyVisible.set(false);
    this.historyLoading.set(false);
    this.historyLoaded.set(false);
    this.historyError.set('');
    this.api.get(this.patientId()).subscribe({
      next: (value) => { this.record.set(value); this.loading.set(false); },
      error: (err: HttpErrorResponse) => { this.error.set(this.errorMessage(err)); this.loading.set(false); },
    });
  }
  protected toggleOdontogramHistory(): void {
    if (this.historyVisible()) { this.historyVisible.set(false); return; }
    this.historyVisible.set(true);
    if (!this.historyLoaded()) this.loadOdontogramHistory();
  }
  protected loadOdontogramHistory(): void {
    if (this.historyLoading()) return;
    this.historyLoading.set(true);
    this.historyError.set('');
    this.api.getOdontogramHistory(this.patientId()).subscribe({
      next: events => {
        this.odontogramHistory.set(events);
        this.historyLoaded.set(true);
        this.historyLoading.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.historyError.set(this.historyErrorMessage(error));
        this.historyLoading.set(false);
      },
    });
  }
  protected toggleTooth(tooth: number): void {
    this.selectedTeeth.update(items => items.includes(tooth) ? items.filter(x => x !== tooth) : [...items, tooth]);
    if (!this.selectedTeeth().includes(tooth)) this.completedTeeth.update(items => items.filter(x => x !== tooth));
  }
  protected toggleCompletedTooth(tooth: number): void {
    this.completedTeeth.update(items => items.includes(tooth) ? items.filter(x => x !== tooth) : [...items, tooth]);
  }
  protected selectConditionTooth(tooth: number): void {
    this.conditionTooth.set(tooth);
    this.conditionSurfaces.set([]);
    this.conditionError.set('');
  }
  protected clearConditionSelection(): void {
    this.conditionTooth.set(null);
    this.conditionSurfaces.set([]);
    this.conditionError.set('');
  }
  protected toggleConditionSurface(surface: DentalSurface): void {
    this.conditionSurfaces.update(items => items.includes(surface) ? items.filter(item => item !== surface) : [...items, surface]);
  }
  protected selectedSurfaceSummary(): string {
    return this.conditionSurfaces().length ? this.conditionSurfaces().map(surface => this.dentalSurfaceLabel(surface)).join(', ') : 'pieza completa';
  }
  protected activeConditionsForSelectedTooth(): DentalCondition[] {
    const tooth = this.conditionTooth();
    return (this.record()?.odontogram?.conditions ?? []).filter(condition => condition.toothNumber === tooth && condition.status === 'Active');
  }
  protected isResolutionPending(id: string): boolean { return this.pendingResolutions().includes(id); }
  protected toggleConditionResolution(id: string): void {
    this.pendingResolutions.update(items => items.includes(id) ? items.filter(item => item !== id) : [...items, id]);
  }
  protected addDentalCondition(): void {
    const toothNumber = this.conditionTooth();
    if (!toothNumber) { this.conditionError.set('Seleccioná una pieza dental.'); return; }
    const surfaces = this.conditionSurfaces();
    const additions = surfaces.length
      ? surfaces.map(surface => ({ toothNumber, code: this.conditionCode(), surface, notes: this.conditionNotes().trim() || null }))
      : [{ toothNumber, code: this.conditionCode(), surface: null, notes: this.conditionNotes().trim() || null }];
    this.pendingConditions.update(items => [...items, ...additions]);
    this.conditionNotes.set('');
    this.conditionError.set('');
  }
  protected removePendingCondition(index: number): void { this.pendingConditions.update(items => items.filter((_, itemIndex) => itemIndex !== index)); }
  protected setTreatmentStatus(value: string): void { this.treatmentStatus = value; this.completedTeeth.set([]); this.treatmentError.set(''); }
  protected addTreatment(): void {
    if (!this.canCreateTreatment()) return;
    const description = this.treatmentDescription.trim();
    if (!description) return;
    if (this.treatmentStatus === 'PartiallyCompleted' &&
        (this.completedTeeth().length === 0 || this.completedTeeth().length >= this.selectedTeeth().length)) {
      this.treatmentError.set('Para un tratamiento parcial, marcá al menos una pieza realizada y otra pendiente.'); return;
    }
    this.treatments.update(items => [...items, { type: this.treatmentType(), description, status: this.treatmentStatus,
      priority: 'Medium', cost: '', toothNumbers: [...this.selectedTeeth()], completedToothNumbers: [...this.completedTeeth()] }]);
    this.treatmentDescription = ''; this.selectedTeeth.set([]); this.completedTeeth.set([]); this.treatmentError.set('');
  }
  protected removeTreatment(index: number): void { this.treatments.update(items => items.filter((_, i) => i !== index)); }
  protected submit(): void {
    if (!this.canCreateEntry() || this.saving() || !this.notes().trim()) return;
    let occurredAt: string;
    try {
      occurredAt = clinicDateTimeInputToUtc(this.occurredAt(), this.clinicTimeZone()).toISOString();
    } catch {
      this.error.set('La fecha y hora no existen en la zona horaria de la clínica. Revisá el horario seleccionado.');
      return;
    }
    this.saving.set(true); this.error.set(''); this.message.set('');
    const request: CreateClinicalEntryRequest = {
      type: this.entryType(), occurredAt, notes: this.notes().trim(),
      diagnosis: this.diagnosis().trim() || null, appointmentId: this.appointmentId(),
      treatments: this.treatments().map(item => ({ ...item, cost: item.cost ? Number(item.cost) : null })),
      newDentalConditions: this.pendingConditions().map(item => ({ ...item })),
      resolveDentalConditionIds: [...this.pendingResolutions()],
    };
    this.api.createEntry(this.patientId(), request).subscribe({
      next: () => { this.saving.set(false); this.resetEntryForm(); this.formVisible.set(false); this.message.set('Atención clínica registrada.'); this.load(); },
      error: (err: HttpErrorResponse) => { this.saving.set(false); this.error.set(this.errorMessage(err)); },
    });
  }
  protected formatDate(value: string): string { return new Intl.DateTimeFormat('es-AR', { dateStyle: 'medium', timeStyle: 'short', timeZone: this.clinicTimeZone() }).format(new Date(value)); }
  protected label(value: string): string { return ({ Consultation: 'Consulta', Treatment: 'Tratamiento', Observation: 'Observación', FollowUp: 'Seguimiento', ExternalRecord: 'Antecedente externo', Other: 'Otro', Planned: 'Planificado', InProgress: 'En curso', PartiallyCompleted: 'Parcialmente realizado', Completed: 'Completado', Cancelled: 'Cancelado' } as Record<string,string>)[value] ?? value; }
  protected toothNumbers(teeth: { toothNumber: number }[]): string { return teeth.map(tooth => tooth.toothNumber).join(', '); }
  protected dentalConditionLabel(code: string): string {
    return ({ Healthy: 'Sana', Caries: 'Caries', Restoration: 'Restauración', Crown: 'Corona',
      Fracture: 'Fractura', Missing: 'Ausente', Implant: 'Implante', Endodontics: 'Endodoncia',
      Sealant: 'Sellador' } as Record<string, string>)[code] ?? 'Condición';
  }
  protected dentalSurfaceLabel(surface: DentalSurface | null): string {
    if (surface === null) return 'Pieza completa';
    return ({ Mesial: 'Mesial', Distal: 'Distal', Vestibular: 'Vestibular', Palatina: 'Palatina',
      Lingual: 'Lingual', Incisal: 'Incisal', Oclusal: 'Oclusal' } as Record<DentalSurface, string>)[surface];
  }
  protected dentalStatusLabel(status: DentalConditionStatus | null): string {
    if (status === null) return 'Sin estado anterior';
    return status === 'Active' ? 'Activa' : 'Resuelta';
  }
  protected professionalName(event: DentalConditionHistoryEvent): string {
    return [event.changedByFirstName, event.changedByLastName].filter(name => !!name?.trim()).join(' ');
  }
  protected treatmentDescription = '';
  protected treatmentStatus = 'Planned';
  private errorMessage(error: HttpErrorResponse): string {
    const apiMessage = this.apiErrorMessage(error);
    if (apiMessage) return apiMessage;
    if (error.status === 0) return 'No se pudo conectar con la API.';
    if (error.status === 401) return 'La sesión venció. Iniciá sesión nuevamente.';
    if (error.status === 403) return 'No tenés permiso para acceder a esta historia clínica.';
    if (error.status === 404) return 'No se encontró la historia clínica.';
    if (error.status === 409) return 'El turno asociado no corresponde a este paciente.';
    if (error.status === 400) return 'Revisá los datos de la atención y los tratamientos.';
    return 'Ocurrió un error al comunicarse con DentalPro.';
  }
  private apiErrorMessage(error: HttpErrorResponse): string {
    const body = error.error as { detail?: unknown; title?: unknown; message?: unknown; errors?: Record<string, unknown> } | null;
    if (typeof body?.detail === 'string' && body.detail.trim()) return body.detail;
    if (typeof body?.message === 'string' && body.message.trim()) return body.message;
    if (body?.errors && typeof body.errors === 'object') {
      const messages = Object.values(body.errors).flatMap(value => Array.isArray(value) ? value : [value])
        .filter((value): value is string => typeof value === 'string' && !!value.trim());
      if (messages.length) return messages.join(' ');
    }
    if (typeof body?.title === 'string' && body.title.trim()) return body.title;
    return '';
  }
  private historyErrorMessage(error: HttpErrorResponse): string {
    if (error.status === 0) return 'No se pudo cargar el historial del odontograma.';
    if (error.status === 401) return 'La sesión venció. Iniciá sesión nuevamente.';
    if (error.status === 403) return 'No tenés permiso para consultar este historial.';
    if (error.status === 404) return 'No se encontró la historia clínica del paciente.';
    return 'Ocurrió un error al cargar el historial del odontograma.';
  }
}

export function clinicDateTimeInputFromInstant(instant: Date, timeZone: string): string {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone, year: 'numeric', month: '2-digit', day: '2-digit',
    hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
  }).formatToParts(instant);
  const part = (type: string) => parts.find(item => item.type === type)?.value ?? '';
  return `${part('year')}-${part('month')}-${part('day')}T${part('hour')}:${part('minute')}`;
}

export function clinicDateTimeInputToUtc(value: string, timeZone: string): Date {
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})$/.exec(value);
  if (!match) throw new RangeError('Invalid local date and time.');

  const [, year, month, day, hour, minute] = match;
  const localAsUtc = Date.UTC(Number(year), Number(month) - 1, Number(day), Number(hour), Number(minute));
  const wallClock = new Date(localAsUtc);
  if (wallClock.getUTCFullYear() !== Number(year) || wallClock.getUTCMonth() !== Number(month) - 1 ||
      wallClock.getUTCDate() !== Number(day) || wallClock.getUTCHours() !== Number(hour) ||
      wallClock.getUTCMinutes() !== Number(minute)) {
    throw new RangeError('Invalid local date and time.');
  }

  const offsets = new Set<number>();
  for (let hours = -36; hours <= 36; hours += 6) {
    const probe = new Date(localAsUtc + hours * 60 * 60 * 1000);
    const displayed = clinicDateTimeInputFromInstant(probe, timeZone);
    const displayedMatch = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})$/.exec(displayed);
    if (!displayedMatch) continue;
    const [, displayYear, displayMonth, displayDay, displayHour, displayMinute] = displayedMatch;
    const displayedAsUtc = Date.UTC(Number(displayYear), Number(displayMonth) - 1, Number(displayDay),
      Number(displayHour), Number(displayMinute));
    offsets.add((displayedAsUtc - probe.getTime()) / 60_000);
  }

  const candidates = [...offsets]
    .map(offset => new Date(localAsUtc - offset * 60_000))
    .filter(candidate => clinicDateTimeInputFromInstant(candidate, timeZone) === value)
    .sort((left, right) => left.getTime() - right.getTime());
  if (candidates.length === 0) {
    throw new RangeError('Local date and time does not exist in the clinic time zone.');
  }

  // If a DST transition repeats a wall-clock time, choose its earlier occurrence.
  return candidates[0];
}
