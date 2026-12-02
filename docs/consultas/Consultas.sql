1. Consultas generales de la base de datos
Consulta 1 — Verificar conexión y entorno
-- 01. Verificar conexión
SELECT
    current_database() AS database_name,
    current_user AS database_user,
    version() AS postgres_version;


Consulta 2 — Listar todas las tablas
-- 02. Listar tablas de DentalPro
SELECT
    table_name
FROM information_schema.tables
WHERE table_schema = 'public'
  AND table_type = 'BASE TABLE'
ORDER BY table_name;


Consulta 3 — Ver estructura de una tabla

Podés cambiar Appointments por cualquier otra tabla.
-- 03. Estructura de una tabla
SELECT
    column_name,
    data_type,
    is_nullable,
    column_default
FROM information_schema.columns
WHERE table_schema = 'public'
  AND table_name = 'Appointments'
ORDER BY ordinal_position;


2. Consultas de pacientes y agenda
Consulta 4 — Listado de pacientes
-- 04. Pacientes registrados
SELECT
    "Id",
    "DocumentType",
    "DocumentNumber",
    "FirstName",
    "LastName",
    "Phone",
    "Email",
    "IsActive"
FROM "Patients"
ORDER BY "LastName", "FirstName";


Consulta 5 — Agenda con paciente y odontólogo

Esta es especialmente interesante para demostrar las relaciones entre tablas.
-- 05. Turnos con información de pacientes y odontólogos
SELECT
    a."Id" AS "AppointmentId",
    p."FirstName" || ' ' || p."LastName" AS "Patient",
    u."FirstName" || ' ' || u."LastName" AS "Dentist",
    a."StartDateTime",
    a."EndDateTime",
    a."DurationMinutes",
    a."Status"
FROM "Appointments" a
INNER JOIN "Patients" p
    ON p."Id" = a."PatientId"
INNER JOIN "AspNetUsers" u
    ON u."Id" = a."DentistId"
ORDER BY a."StartDateTime" DESC;


Consulta 6 — Cantidad de turnos por estado
-- 06. Resumen de turnos
SELECT
    "Status",
    COUNT(*) AS "Total"
FROM "Appointments"
GROUP BY "Status"
ORDER BY "Status";


3. Consultas de historia clínica y tratamientos
Consulta 7 — Atenciones clínicas con paciente y odontólogo
-- 07. Historia clínica
SELECT
    ce."Id" AS "ClinicalEntryId",
    p."FirstName" || ' ' || p."LastName" AS "Patient",
    u."FirstName" || ' ' || u."LastName" AS "Dentist",
    ce."Type",
    ce."OccurredAt",
    ce."Diagnosis",
    ce."Notes"
FROM "ClinicalEntries" ce
INNER JOIN "MedicalRecords" mr
    ON mr."Id" = ce."MedicalRecordId"
INNER JOIN "Patients" p
    ON p."Id" = mr."PatientId"
INNER JOIN "AspNetUsers" u
    ON u."Id" = ce."DentistId"
ORDER BY ce."OccurredAt" DESC;


Consulta 8 — Tratamientos asociados a cada atención

Esta es una de las mejores para explicar el uso de tablas intermedias y relaciones muchos a muchos.
-- 08. Tratamientos asociados a las atenciones
SELECT
    ce."Id" AS "ClinicalEntryId",
    t."Id" AS "TreatmentId",
    t."Description",
    t."Type",
    t."Status",
    t."Priority"
FROM "ClinicalEntries" ce
INNER JOIN "ClinicalEntryTreatments" cet
    ON cet."ClinicalEntryId" = ce."Id"
INNER JOIN "Treatments" t
    ON t."Id" = cet."TreatmentId"
ORDER BY ce."OccurredAt" DESC;


Consulta 9 — Progreso de tratamientos por pieza dental
-- 09. Seguimiento por pieza dental
SELECT
    tt."TreatmentId",
    tt."ToothNumber",
    tt."Status",
    tt."CompletedAt",
    tt."Notes",
    tt."ResultingToothState"
FROM "TreatmentTeeth" tt
ORDER BY
    tt."TreatmentId",
    tt."ToothNumber";


Consulta 10 — Versiones de las atenciones
-- 10. Historial de versiones clínicas
SELECT
    "ClinicalEntryId",
    "VersionNumber",
    "CreatedAt",
    "ChangeReason",
    "Diagnosis",
    "Notes"
FROM "ClinicalEntryVersions"
ORDER BY
    "ClinicalEntryId",
    "VersionNumber";


4. Consultas de seguridad y permisos
Consulta 11 — Usuarios y roles asignados
-- 11. Usuarios y roles
SELECT
    u."Email",
    u."FirstName",
    u."LastName",
    r."Name" AS "Role"
FROM "AspNetUsers" u
INNER JOIN "AspNetUserRoles" ur
    ON ur."UserId" = u."Id"
INNER JOIN "AspNetRoles" r
    ON r."Id" = ur."RoleId"
ORDER BY u."Email";


Consulta 12 — Permisos asignados a cada rol
-- 12. Matriz de permisos
SELECT
    r."Name" AS "Role",
    p."Code" AS "Permission"
FROM "AspNetRoles" r
INNER JOIN "RolePermissions" rp
    ON rp."RoleId" = r."Id"
INNER JOIN "Permissions" p
    ON p."Id" = rp."PermissionId"
ORDER BY
    r."Name",
    p."Code";