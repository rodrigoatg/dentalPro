# 8. Flujos de negocio de extremo a extremo

Los endpoints y clases citados se verificaron en el código. Los filtros de cada módulo convierten errores conocidos de Application a HTTP.

## Pacientes

### Crear paciente

1. En `patients/patient-list`, usuario llena formulario.
2. `PatientsApiService.create()` envía `POST /api/patients`.
3. `PatientEndpoints.CreateAsync` valida campos y endpoint exige `patients.create`.
4. `CreatePatient.ExecuteAsync` llama `Patient.Create`.
5. Domain verifica requeridos y nacimiento no futuro; genera PatientId, MedicalRecord y Odontogram vacío.
6. `PatientRepository.AddAsync` persiste el conjunto y asigna número secuencial de historia.
7. API responde `PatientResponse`; lista actualiza.

Índice único de tipo+número documento evita duplicado; API responde conflicto. `PUT /api/patients/{id}` actualiza información personal, no contenido clínico ni turnos.

Validación repartida por capa: Domain requiere tipo/documento/nombre/apellido no vacíos y fecha de nacimiento no futura; el endpoint también comprueba formato email cuando viene informado; el repositorio/PostgreSQL garantiza unicidad del documento compuesto. Las columnas son `text`, así que la configuración mostrada no define límites de longitud SQL. Teléfono y domicilio son opcionales y no tienen formato de dominio definido. No inventes reglas de teléfono, documento o longitudes al ampliar formulario.

### Buscar y consultar detalle

`GET /api/patients?search=...` llama `ListPatients` → `IPatientRepository.SearchAsync`. Infrastructure divide la consulta por espacios; cada término debe coincidir, sin distinguir mayúsculas, parcialmente con nombre, apellido, número o tipo de documento (`ILIKE`). `%`, `_` y `\` se escapan para que se interpreten como texto. Por eso una búsqueda con varios términos requiere que cada token encuentre coincidencia en alguno de esos campos. Detalle usa `GET /api/patients/{id:guid}` → `GetPatient`. La ruta transmite `Patient.Id`; no confundir con `MedicalRecord.Id` ni `ClinicalEntry.Id`.

## Agenda

```mermaid
sequenceDiagram
  actor R as Recepción
  participant UI as Agenda Angular
  participant API as AppointmentEndpoints
  participant UC as CreateAppointment
  participant U as AppointmentUnitOfWork
  participant DB as PostgreSQL
  R->>UI: selecciona paciente, dentist, hora
  UI->>API: POST /api/appointments
  API->>API: JWT + permiso + ActorId
  API->>UC: command
  UC->>U: ExecuteAsync
  U->>DB: BEGIN
  UC->>DB: valida participantes, horario y conflictos
  UC->>DB: Appointment + evento audit
  U->>DB: SaveChanges + COMMIT
  API-->>UI: AppointmentResponse
  UI-->>R: actualiza agenda
```

### Endpoints de agenda

| Ruta | Permiso | Uso |
|---|---|---|
| `GET /api/appointments?from=&to=&dentistId=` | `appointments.view` | Lista por intervalo y dentist opcional; Application limita scope |
| `GET /api/appointments/availability?from=&to=&dentistId=&patientId=` | `appointments.view` | Consulta informativa |
| `GET /api/appointments/dentists` | `appointments.create` | Lista de dentists activos para selección |
| `POST /api/appointments` | `appointments.create` | Crear |
| `POST /api/appointments/{id}/reschedule` | `appointments.update` | Reprogramar, original queda Rescheduled |
| `POST /api/appointments/{id}/cancel` | `appointments.cancel` | Cancelar sin borrar |
| `POST /api/appointments/{id}/confirm` | `appointments.confirm` | Confirmar |
| `POST /api/appointments/{id}/complete` | `appointments.complete` | Completar |

Disponibilidad informativa no reserva. Crear/reprogramar revisan otra vez dentro de transacción. Paciente debe existir/estar activo; dentist debe existir, estar activo y tener condición Dentist. El bloque debe caber en horario abierto. No existe horario predeterminado: sin schedule, operaciones relacionadas devuelven error de configuración.

La zona IANA de la clínica interpreta hora local; timestamps se guardan UTC. Hora local ambigua/inexistente se rechaza; el offset de API debe corresponder a zona. Intervalos `[inicio, fin)` permiten adyacencia. Default duration aplica si create no recibe duración; reprogramación conserva duración previa si no recibe una nueva.

Estados admitidos: `Scheduled → Confirmed`, `Completed`, `Cancelled`, `Rescheduled`; `Confirmed → Completed`, `Cancelled`, `Rescheduled`. Completed/Cancelled/Rescheduled son terminales. Scheduled, Confirmed y Completed bloquean; Cancelled/Rescheduled quedan trazables sin bloquear.

### Configuración de horarios

Rutas en `/api/appointments/schedule`: `GET` configuración completa, `GET /settings` lectura informativa, `POST` crear, `PUT` reemplazar configuración, `PUT /exceptions/{date}` registrar excepción y `DELETE /exceptions/{date}` eliminar excepción. Cambios exigen `appointments.schedule.manage`; settings para lectura `appointments.view`. Debe configurarse zona horaria, duraciones/incrementos y franjas. No se fija horario laboral en código. Hay métodos de servicio Angular para estas rutas; no se encontró una página administrativa de horarios registrada en `app.routes.ts`.

## Historia clínica y tratamientos

`GET /api/patients/{patientId}/medical-record` llama `GetClinicalRecord`; comprueba permiso y scope clínico. Incluye el odontograma como `null` si no existe y, cuando existe, devuelve condiciones activas y resueltas con su origen y resolución. Dentist consulta su alcance salvo permiso `clinical.records.view.all`.

`GET /api/patients/{patientId}/medical-record/odontogram/history` usa el mismo caso de consulta y scope, requiere `clinical.records.view`, y devuelve únicamente eventos de `DentalConditionStatusHistory`, en orden descendente por fecha e ID. Incluye el profesional responsable cuando está disponible.

`POST /api/patients/{patientId}/medical-record/entries` crea entrada. `CreateClinicalEntry` exige permiso `clinical.entries.create`; si incluye tratamientos, también `clinical.treatments.create`. Comprueba paciente activo, dentist actor activo, alcance y que el appointment opcional esté confirmado y corresponda al paciente y actor. Los campos opcionales `newDentalConditions` (`toothNumber`, `code`, `surface`, `notes`) y `resolveDentalConditionIds` registran cambios explícitos del odontograma. Domain valida anatomía y reglas; la unidad de trabajo persiste entrada, condiciones e historial atómicamente.

Las consultas responden `401` sin autenticación, `403` sin permiso o fuera del scope y `404` cuando no existe la historia clínica/paciente. En el POST, datos inválidos responden `400`; condiciones inexistentes, `404`; y condiciones ya resueltas, conflictos del odontograma o conflictos concurrentes, `409`. Errores inesperados responden `500` sin detalles internos.

Ejemplo de alta general y localizada junto con la atención:

```json
{
  "type": "Consultation",
  "occurredAt": "2044-03-10T12:00:00Z",
  "notes": "Control clínico",
  "newDentalConditions": [
    { "toothNumber": 16, "code": "Caries", "notes": "Lesión oclusal" },
    { "toothNumber": 17, "code": "Fracture", "surface": "Mesial" }
  ],
  "resolveDentalConditionIds": ["c1214ad5-f6d5-423f-9b35-52db9e755a90"]
}
```

El DTO no admite IDs ni estados de condiciones nuevas, identificadores de odontograma/historia, actor o fechas de transición. El actor se obtiene del JWT. La respuesta de `GET` incluye `odontogram: null` si falta esa fila; de lo contrario devuelve `id` y `conditions`. Cada condición expone `id`, `toothNumber`, `code`, `surface`, `notes`, `status`, `createdAt`, `originClinicalEntryId`, `resolvedAt` y `resolvedClinicalEntryId`. El historial devuelve una lista con `id`, `dentalConditionId`, datos de la condición, estados anterior/nuevo, `changedAt`, `clinicalEntryId` y datos disponibles del profesional.

Ejemplo de condición incluida en `GET /medical-record`:

```json
{
  "id": "b643c491-627c-42ea-a4c0-783fb340f3c7",
  "toothNumber": 16,
  "code": "Caries",
  "surface": "Oclusal",
  "notes": "Lesión inicial",
  "status": "Active",
  "createdAt": "2044-03-10T12:00:00Z",
  "originClinicalEntryId": "c1214ad5-f6d5-423f-9b35-52db9e755a90",
  "resolvedAt": null,
  "resolvedClinicalEntryId": null
}
```

`GET /odontogram/history` devuelve eventos como:

```json
{
  "id": "2fd29b5e-94cc-407f-af39-6e8fc0b8eec8",
  "dentalConditionId": "b643c491-627c-42ea-a4c0-783fb340f3c7",
  "toothNumber": 16,
  "code": "Caries",
  "surface": "Oclusal",
  "previousStatus": "Active",
  "newStatus": "Resolved",
  "changedAt": "2044-03-12T12:00:00Z",
  "clinicalEntryId": "a937aa3f-e4f0-4eaa-9d96-18aa40f8b3c0",
  "changedByUserId": "33180cad-a80a-4c16-8990-d1525dfe9fbc",
  "changedByFirstName": "Ana",
  "changedByLastName": "Dentist"
}
```

Treatment puede involucrar varias piezas FDI permanentes. En estado parcialmente completado se requieren dientes completados válidos y dientes pendientes; cada `TreatmentTooth` conserva estado, fecha/notas/resultado por separado.

## Límites observados

La API expone lectura de condiciones actuales e historial, y acepta cambios explícitos al crear una ClinicalEntry. No expone edición del odontograma fuera de una atención clínica ni edición de ClinicalEntry/versiones existentes.
