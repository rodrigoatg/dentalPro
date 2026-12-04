export interface ClinicalTreatmentTooth {
  toothNumber: number; status: string; completedAt: string | null; notes: string | null; resultingToothState: string | null;
}
export interface ClinicalTreatment {
  id: string; dentistId: string; dentistFirstName: string; dentistLastName: string; type: string;
  occurredAt: string; description: string; priority: string; status: string; cost: number | null;
  teeth: ClinicalTreatmentTooth[];
}
export interface ClinicalEntryVersion {
  versionNumber: number; dentistId: string; appointmentId: string | null; type: string;
  occurredAt: string; diagnosis: string | null; notes: string; treatmentIds: string[];
  createdAt: string; createdBy: string; createdByFirstName: string; createdByLastName: string;
  changeReason: string | null;
}
export interface ClinicalEntry {
  id: string; type: string; dentistId: string; dentistFirstName: string; dentistLastName: string;
  appointmentId: string | null; occurredAt: string; diagnosis: string | null; notes: string;
  versions: ClinicalEntryVersion[]; treatments: ClinicalTreatment[];
}
export type DentalConditionCode = 'Healthy' | 'Caries' | 'Restoration' | 'Crown' | 'Fracture' | 'Missing' | 'Implant' | 'Endodontics' | 'Sealant';
export type DentalConditionStatus = 'Active' | 'Resolved';
export type DentalSurface = 'Mesial' | 'Distal' | 'Vestibular' | 'Palatina' | 'Lingual' | 'Incisal' | 'Oclusal';
export interface DentalCondition {
  id: string; toothNumber: number; code: DentalConditionCode; surface: DentalSurface | null;
  notes: string | null; status: DentalConditionStatus; createdAt: string;
  originClinicalEntryId: string; resolvedAt: string | null; resolvedClinicalEntryId: string | null;
}
export interface Odontogram { id: string; conditions: DentalCondition[]; }
export interface DentalConditionHistoryEvent {
  id: string; dentalConditionId: string; toothNumber: number; code: DentalConditionCode;
  surface: DentalSurface | null; previousStatus: DentalConditionStatus | null;
  newStatus: DentalConditionStatus; changedAt: string; clinicalEntryId: string;
  changedByUserId: string; changedByFirstName: string | null; changedByLastName: string | null;
}
export interface ClinicalRecord {
  id: string; patientId: string; patientFirstName: string; patientLastName: string;
  medicalRecordNumber: number; startedAt: string; odontogram: Odontogram | null;
  lastClinicalActivityAt: string | null; entries: ClinicalEntry[];
}
export interface CreateClinicalEntryRequest {
  type: string; occurredAt: string; notes: string; diagnosis: string | null; appointmentId: string | null;
  treatments: { type: string; description: string; status: string; toothNumbers: number[]; completedToothNumbers: number[]; priority: string; cost: number | null }[];
  newDentalConditions: { toothNumber: number; code: DentalConditionCode; surface: DentalSurface | null; notes: string | null }[];
  resolveDentalConditionIds: string[];
}
