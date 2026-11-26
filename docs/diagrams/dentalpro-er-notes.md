# DER de persistencia de DentalPro

## Alcance y fuente

El diagrama en [dentalpro-er-diagram.mmd](dentalpro-er-diagram.mmd) representa las tablas del modelo final descrito por `DentalProDbContextModelSnapshot` y las migraciones aplicadas en secuencia, cotejadas con las configuraciones Fluent API y los modelos de persistencia. Incluye las tablas del MVP para pacientes, agenda, clínica, tratamientos, Identity/RBAC y auditoría. Se muestran columnas que identifican registros, relaciones y reglas principales; no es un volcado de todas las columnas técnicas de Identity.

No se ejecutaron migraciones ni se consultó/modificó una base de datos. No se detectaron diferencias de esquema entre el snapshot actual y las configuraciones EF relevantes para estas tablas. Las migraciones más recientes agregan configuración horaria y duración de turnos, y luego las tablas clínicas y sus triggers de inmutabilidad. La migración de agenda instala además restricciones PostgreSQL que no aparecen como claves foráneas.

El modelo de dominio distingue ahora `AuditEvents`, que sí existe en el esquema, de `ToothState`/`ToothStateHistory`, que siguen siendo conceptos sin tablas implementadas. Para el DER prevalecen las migraciones finales y el snapshot; el odontograma persistido actualmente solo tiene su fila raíz vacía.

## Grupos y relaciones

- **Pacientes e historia clínica:** `Patients` tiene como máximo un `MedicalRecords`, impuesto por FK única en `MedicalRecords.PatientId`. El registro puede tener cero o un `Odontograms`; la fila `Odontograms` solo persiste identificador, FK y fechas. `ClinicalEntries` pertenece a un registro clínico y puede referenciar un turno. `ClinicalEntryVersions` conserva instantáneas numeradas; tanto la versión como sus asociaciones de tratamientos se representan en tablas propias.
- **Tratamientos:** `Treatments` referencia físicamente `MedicalRecords` y al odontólogo (`AspNetUsers`). Además puede asociarse a atenciones con `ClinicalEntryTreatments`, y las asociaciones históricas se copian a `ClinicalEntryVersionTreatments`. Ambas tablas puente tienen PK compuesta. `TreatmentTeeth` registra el estado de cada pieza dentro de un tratamiento, con PK `(TreatmentId, ToothNumber)`.
- **Agenda:** cada `Appointment` referencia paciente y odontólogo, y opcionalmente un turno origen mediante `RescheduledFromAppointmentId`. El índice único filtrado permite que un turno origine como máximo un reemplazo. El esquema horario tiene una fila lógica de configuración (`SingletonKey = 1`), intervalos semanales y excepciones por fecha con intervalos propios. Las relaciones de horario no son FKs desde `Appointments`.
- **Seguridad:** Identity usa `AspNetUserRoles` para la relación muchos a muchos usuario/rol y sus PK compuestas reales. `RolePermissions` conecta roles y permisos, también con clave compuesta. Se incluyen las tablas Identity existentes de claims, logins y tokens. La presencia de la columna estándar `TwoFactorEnabled` no significa que la funcionalidad de 2FA esté implementada.
- **Auditoría:** `AuditEvents.ActorId` tiene FK a `AspNetUsers`. `EntityType` y `EntityId` son una referencia polimórfica sin FK a cada tabla; `RelatedEntityId` tampoco tiene FK física.

## Restricciones no visibles en las relaciones

- `UX_Patients_DocumentType_DocumentNumber` hace única la combinación tipo/número de documento. `UX_MedicalRecords_PatientId` asegura un registro clínico por paciente; también es único `MedicalRecordNumber`. La secuencia PostgreSQL `medical_record_number_seq` asigna números.
- Las exclusiones GiST `EX_Appointments_Dentist_NoOverlap` y `EX_Appointments_Patient_NoOverlap` prohíben intervalos solapados semiabiertos `[StartDateTime, EndDateTime)` para el mismo odontólogo o paciente. Solo consideran estados `Scheduled`, `Confirmed` y `Completed`; `Cancelled` y `Rescheduled` quedan fuera. Son restricciones de concurrencia de PostgreSQL, no entidades ni relaciones. La extensión `btree_gist` las soporta.
- Los turnos requieren inicio anterior al fin, duración positiva y coherencia entre duración y extremos. El estado se restringe a los valores persistidos. La FK autorreferencial es restrictiva; un chequeo rechaza el autoenlace y el identificador vacío.
- Los intervalos semanales y de excepción requieren inicio anterior al fin. Dos restricciones GiST adicionales prohíben superposiciones dentro del mismo día semanal/configuración y dentro de la misma excepción. `ClinicScheduleExceptions` es única por `(ClinicScheduleId, Date)`; `ClinicSchedules` admite la clave singleton 1.
- Las versiones clínicas rechazan `UPDATE` y `DELETE` por trigger. Los enlaces versionados también rechazan cambios; un `INSERT` del enlace solo se acepta durante la transacción que creó su versión. `(ClinicalEntryId, VersionNumber)` es único y los números son positivos. Estas reglas protegen filas de versión, sin convertir toda `ClinicalEntries` en una tabla inmutable.
- `TreatmentTeeth` limita `ToothNumber` a la numeración FDI de piezas permanentes (decenas 1–4 y unidades 1–8), restringe estados y exige que `CompletedAt` exista exactamente cuando el estado es `Completed`. La PK impide repetir la pieza en un mismo tratamiento. `Treatments` restringe tipo, prioridad, estado y costo no negativo cuando se informa.
- FK clínicas y de auditoría usan eliminación restrictiva. Identity aplica cascada en sus tablas accesorias de usuario/rol según las migraciones.

## Odontograma y límites de implementación

`Odontograms` existe en el esquema, pero hoy es solo una cabecera 1:1 opcional por historia clínica. No hay tablas persistidas `OdontogramTooth`, `ToothState` ni `ToothStateHistory` en las migraciones finales. Por ello, el DER no representa un odontograma completo e interactivo ni un historial de estado de piezas. `TreatmentTeeth` documenta el avance por pieza dentro del tratamiento; no reemplaza por sí solo un estado actual del odontograma.

## Diferencias con el DER anterior del TFI

La solicitud identifica que el DER de la página 14 contenía `ODONTOGRAM_ENTRY` como propuesta. Esa tabla no existe en las migraciones ni en el modelo final y se excluye. El progreso por pieza se muestra con el nombre físico `TreatmentTeeth` y su clave compuesta. También se incorporan las tablas reales de turnos, configuración horaria, versiones clínicas, Identity/RBAC y auditoría.

El documento Word con la página 14 no está disponible entre los archivos inspeccionados; por eso no puedo afirmar diferencias adicionales con esa lámina específica. Esta comparación se limita a la diferencia señalada expresamente en la solicitud y al modelo físico actual.

## Fuera del MVP o no persistido

No se muestran `ODONTOGRAM_ENTRY`, imágenes clínicas, finanzas, notificaciones, consentimientos, documentos clínicos, integraciones externas ni tablas conceptuales no presentes en las migraciones. Tampoco se muestran `ToothState`/`ToothStateHistory` del modelo conceptual, porque no tienen tablas en el esquema implementado. Las tablas estándar de Identity sí incluyen campos como `TwoFactorEnabled`, pero eso no implementa el módulo de autenticación de dos factores.

## Sugerencia para una diapositiva académica

Conservá `Patients`, `MedicalRecords`, `ClinicalEntries`, `ClinicalEntryVersions`, `Treatments`, `TreatmentTeeth`, `Appointments`, `AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, `Permissions`, `RolePermissions` y `AuditEvents`. Mantené las relaciones paciente–historia–atención, atención–versiones, atención–tratamiento, tratamiento–piezas, turno–paciente/odontólogo, usuario–rol–permiso y actor–auditoría.

Para reducir cruces, podés omitir visualmente las tablas accesorias de Identity (`AspNetUserClaims`, `AspNetRoleClaims`, `AspNetUserLogins`, `AspNetUserTokens`) y `ClinicWeeklyIntervals`/`ClinicScheduleExceptions`/`ClinicScheduleExceptionIntervals`; dejá `ClinicSchedules` si la configuración de agenda es central para la exposición. También se pueden omitir columnas técnicas, auditoría de versiones y fechas de creación. Explicá en texto las exclusiones de solapamiento PostgreSQL, triggers de inmutabilidad y la condición limitada del odontograma, en vez de llenar el gráfico con notas de índices y restricciones.
