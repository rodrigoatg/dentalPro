# DentalPro — Architecture

## 1. Architecture Overview

DentalPro is a web application based on a client-server architecture.

The system is organized into three primary layers:

1. Presentation
2. Application / Business Logic
3. Data

The implementation will use a modular monolith approach,
with internal module boundaries that allow future evolution.

## 2. Technology Stack

### Frontend

Angular

Responsibilities:

- User interface.
- Navigation.
- Forms.
- Client-side validation.
- Role-aware presentation.
- Communication with the backend API.

### Backend

ASP.NET Core Web API

Responsibilities:

- Business logic.
- API endpoints.
- Authentication.
- Authorization.
- Validation.
- Persistence coordination.

### Database

The application will use a relational database accessed through
Entity Framework Core.

PostgreSQL will be the primary database engine for the initial
deployment.

The persistence architecture should minimize vendor-specific
database dependencies so that SQL Server or MySQL can be adopted
with limited implementation changes when required by a client.

Database-specific functionality must be isolated from the domain
and application layers.

### Database Provider Strategy

The application will support a configurable database provider.

Initial provider:

- PostgreSQL

Potential supported providers:

- Microsoft SQL Server
- MySQL

The application should avoid database-specific SQL and provider-specific
features unless there is a documented technical justification.

Provider-specific configuration and implementation details must remain
within the Infrastructure layer.

### File Storage

Future scope: when medical images and clinical file storage are introduced,
large files should use object/cloud storage rather than the relational
database. File storage for clinical images is not part of the MVP.

## 3. Architectural Style

The backend will follow a Modular Monolith architecture.

The application will initially be deployed as a single
backend application, while maintaining clear boundaries
between business modules.

Initial modules:

- Identity
- Patients
- Scheduling
- Clinical

Future modules:

- Finance
- Reporting
- Notifications
- MedicalImages
- Export

## 4. Internal Architecture

Each business module should follow separation between:

- Domain
- Application
- Infrastructure
- API

Example:

Patients
├── Domain
├── Application
├── Infrastructure
└── API

## 5. Dependency Rules

Domain must not depend on Infrastructure.

Application may depend on Domain.

Infrastructure implements interfaces defined by
the Domain or Application layers.

API communicates with the Application layer.

Controllers must not contain business logic.

## 6. Communication

Frontend and backend communicate through HTTPS
using REST and JSON.

Example:

Angular
    |
    | HTTPS / REST
    v
ASP.NET Core API
    |
    v
Application
    |
    v
Domain
    |
    v
Infrastructure
    |
    v
PostgreSQL

## 7. Authentication and Authorization

Authentication will use individual user credentials managed by ASP.NET Core
Identity and JWT Bearer access tokens.

Authorization will use configurable role-permission assignments. The initial
roles are Administrator, Dentist and Receptionist. A user may have multiple
roles; effective permissions are the union of permissions assigned to all
current roles. Permissions are assigned only to roles, never directly to
users.

The permission catalog has one canonical definition in backend code. Stable
permission codes identify capabilities; names and descriptions are mutable
metadata. Only permissions corresponding to implemented API endpoints belong
in the catalog. The initial catalog and role matrix are documented in
`docs/domain/domain-model.md`.

The backend will be responsible for enforcing authorization.

The frontend may hide functionality based on the user's
permissions, but this must never be considered the primary
security mechanism.

The API requires authentication by default and permits anonymous access only
for explicitly public endpoints such as login. It evaluates current
role-permission assignments on each authorization decision; permission
claims in a JWT are not authoritative. Permission changes apply to the next
request, without a new sign-in. The MVP does not cache effective permissions.

Deactivation or role changes invalidate earlier JWTs through per-request
validation of the user's current active state and security stamp (or an
equivalent security version). Validation errors fail closed. A change to
role-permission assignments affects authorization immediately and does not
depend on a token refresh.

Protected administrative permissions are defined in backend code and cannot
be removed from Administrator through normal API operations. The last active
Administrator cannot be demoted or deactivated, including through concurrent
administrative operations. The first Administrator is created through a
secure, idempotent operational bootstrap, not a public endpoint.

The MVP includes individual credentials, password hashing, backend
authorization, RBAC, HTTPS and session/token expiration. Angular keeps the
access token in memory only; it does not use localStorage, sessionStorage or
refresh tokens. Two-factor authentication (2FA) is future scope and is not
required for the MVP.

### RBAC responsibilities by layer

- Domain owns the technology-independent Permission and RolePermission
  concepts and their local invariants. It does not reference ASP.NET Core
  Identity or Entity Framework Core. RoleId is an opaque Guid compatible
  with the future Identity role key.
- Application owns the code-defined permission catalog contract, effective
  permission query contract, and role-permission assignment repository
  contract. Application use cases enforce protected-permission and
  last-Administrator rules when those account-management operations are
  implemented.
- Infrastructure will implement catalog seeding and persistence, resolve
  Identity user/role membership, and query current effective permissions.
- API will declare permission requirements on endpoints and delegate checks
  to Application services. It will not contain permission assignment or
  business-rule logic.

## 8. Security

The architecture must support:

- HTTPS.
- Password hashing.
- JWT-based authentication.
- RBAC with configurable permissions per role.
- Immediate permission change effect and token revocation on user state or
  role changes.
- Audit logging.
- Session/token expiration.
- Future 2FA capability for unrecognized devices.

## 9. Persistence

Entity Framework Core will provide access to PostgreSQL.

Database access will be isolated inside Infrastructure.

Business rules must not depend directly on Entity Framework
or PostgreSQL-specific implementation details.

## 10. Scalability

The modular structure allows new capabilities to be added
without restructuring the entire application.

Future modules may be implemented independently within
the monolith.

If a module eventually requires independent scaling or
deployment, its internal boundaries should make extraction
into a separate service possible.

Microservices are not part of the initial implementation.

## 11. Testing

The project should include:

- Unit tests.
- Integration tests.
- API tests where appropriate.

Business rules should be covered by automated tests.

## 12. Deployment

The development environment should be reproducible
using containerization.

Docker and Docker Compose may be used to provide:

- Application services.
- PostgreSQL.
- Supporting development services.

## 13. Observability

The backend should provide:

- Structured logging.
- Health checks.
- Error logging.
- Basic application diagnostics.

## 14. Architectural Principles

The implementation should prioritize:

- Separation of concerns.
- High cohesion.
- Low coupling.
- Explicit business rules.
- Testability.
- Security.
- Maintainability.
- Incremental scalability.

## 15. Clinical Information Architecture

Clinical information is treated as a protected and auditable domain.

The architecture separates clinical domain rules from infrastructure,
authentication, persistence and external integrations.

The system must support:

- Controlled access to clinical information.
- Clinical data integrity.
- Non-destructive updates.
- Auditability.
- Long-term data retention.
- Backup and recovery.
- Future interoperability.

For the MVP, clinical integrity includes preserved ClinicalEntry versions,
traceable treatment and Odontogram changes, and AuditEvent records for
relevant operations. This does not prescribe a persistence mechanism or
require auditing every read operation.

The Domain layer must not depend directly on:

- PostgreSQL.
- SQL Server.
- MySQL.
- FHIR.
- SNOMED CT.
- Cloud storage providers.
- Authentication providers.

Infrastructure and integration concerns must remain outside the Domain layer.

## 16. Future Interoperability

DentalPro should be designed so that future healthcare interoperability
capabilities can be introduced without modifying the core clinical domain.

Potential future capabilities include:

- FHIR-based APIs.
- Standardized clinical terminology.
- External health information exchange.
- Patient portals.
- Clinical document exchange.

These capabilities are outside the initial MVP.

## 17. Límite y estado del módulo de agenda

El tipo de dominio `Appointment`, los casos de uso de Application, la persistencia EF Core y las migraciones de turnos y horarios están implementados. La API expone endpoints de agenda y configuración horaria, y Angular incluye la pantalla de agenda con las acciones disponibles. Las rutas se encuentran en `AppointmentEndpoints` y `ClinicScheduleEndpoints`; la pantalla está en `frontend/src/app/appointments/agenda.ts`.

La implementación conserva las reglas de dependencias del módulo:

- Domain mantiene las invariantes y transiciones de `Appointment` sin depender de Identity, EF Core o PostgreSQL.
- Application coordina elegibilidad, disponibilidad, alcance de autorización y operaciones atómicas mediante contratos propios.
- Infrastructure mapea las filas de persistencia, valida el estado del paciente y del odontólogo respaldado por Identity, almacena horarios y aplica restricciones PostgreSQL para evitar solapamientos.
- El horario de la clínica usa una zona IANA, duración predeterminada, incremento de inicio, intervalos semanales locales y excepciones por fecha. Los límites locales usan `time without time zone`; los instantes de turnos se almacenan en UTC.
- La duración efectiva del turno se persiste y debe coincidir con la diferencia entre inicio y fin UTC. La migración rellena los turnos existentes sin desplazarlos y falla si un intervalo histórico no equivale a un número entero de minutos.
- Las reservas mantienen un bloqueo compartido de la fila de horario hasta confirmar la unidad de trabajo. Los cambios de horario toman un bloqueo exclusivo en esa misma unidad para que una configuración concurrente no altere las horas usadas por una reserva en curso.
- La API usa contratos explícitos, exige el permiso correspondiente y deriva el actor autenticado para Application. Angular puede ocultar controles según permisos, pero no constituye un límite de autorización.
- Los eventos de auditoría de agenda se agregan en la misma unidad de trabajo que la operación. El registro es de solo anexado y no implementa Event Sourcing.

La existencia del módulo no implica que toda funcionalidad conceptual del producto esté disponible. El estado del odontograma y las capacidades fuera del alcance implementado se describen en el [modelo de dominio](../domain/domain-model.md) y en el [README](../../README.md). Las decisiones de alcance, fechas UTC y locales, concurrencia PostgreSQL y auditoría se detallan en [ADR-004](decisions/ADR-004-appointment-authorization-scope.md), [ADR-005](decisions/ADR-005-appointment-time-and-concurrency.md) y [ADR-006](decisions/ADR-006-append-only-audit-events.md). Las migraciones siguen siendo una operación explícita de despliegue revisado; la API no debe aplicarlas automáticamente.