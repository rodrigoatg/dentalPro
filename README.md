# DentalPro

DentalPro es una aplicación web para apoyar la gestión diaria de clínicas odontológicas: pacientes, agenda, usuarios y registros clínicos. El proyecto se desarrolla como trabajo académico **Trabajo Práctico de PP4 — IFTS 18 — Grupo 5**.

## Estado actual

El repositorio contiene una aplicación ejecutable en desarrollo con frontend Angular, API ASP.NET Core y persistencia PostgreSQL. La instalación local requiere aplicar las migraciones y ejecutar el bootstrap de seguridad de forma explícita; Compose no los ejecuta automáticamente.

### Implementado

- Inicio de sesión con JWT, usuarios, roles y permisos configurables.
- Alta, consulta, búsqueda y actualización de pacientes.
- Agenda de turnos: consulta de disponibilidad, creación, reprogramación, cancelación, confirmación y finalización; configuración de horarios y excepciones de calendario.
- Consulta de historias clínicas, registro de atenciones y versiones clínicas; los tratamientos se registran asociados a una atención.
- Dashboard, pantallas de administración, pacientes, agenda e historia clínica.
- Registro de auditoría para operaciones de agenda y escritura clínica.

### Pendiente o parcial

- La API permite consultar condiciones actuales e historial del odontograma y registrar/resolver condiciones dentro de una atención clínica. La pantalla interactiva del odontograma sigue pendiente.
- No hay un caso de uso para editar entradas clínicas y crear versiones posteriores. La consulta presenta las versiones existentes, incluida la versión inicial de cada entrada.
- La auditoría de pacientes y eventos de autenticación sigue pendiente. No todas las áreas previstas en los documentos de requisitos están implementadas.

## Tecnologías

| Área | Tecnología y versión observada |
|---|---|
| Frontend | Angular 21.2; Angular CLI/build 21.2.26 |
| Backend | ASP.NET Core / .NET 10 (`net10.0`); SDK fijado en `global.json` a 10.0.401 |
| ORM | Entity Framework Core 10.0.12 |
| Base de datos | PostgreSQL 17 (`postgres:17-alpine` en Compose) |
| Proveedor EF | Npgsql.EntityFrameworkCore.PostgreSQL 10.0.3 |
| Entorno frontend | Node.js 22; npm 10.9.0 declarado en `package.json` |
| Pruebas | xUnit; Vitest para Angular |
| Entorno local | Docker Desktop y Docker Compose v2 |

## Requisitos previos

Para el flujo recomendado, instalá Git for Windows y Docker Desktop con soporte para contenedores Linux. Se requiere Docker Compose v2. No hace falta instalar localmente .NET, Node.js ni PostgreSQL para levantar los servicios con Compose.

Para desarrollar fuera de Docker, se necesitan el SDK .NET 10.0.401, Node.js 22/npm 10.9.0 y una instancia accesible de PostgreSQL 17.

## Instalación y ejecución

Desde PowerShell, cloná el repositorio y creá la configuración local:

```powershell
git clone <URL-del-repositorio> DentalPro
Set-Location .\DentalPro
Copy-Item .env.example .env
notepad .env
```

Completá en `.env` los marcadores de posición. Se requieren una contraseña local de PostgreSQL y una clave JWT Base64 aleatoria de al menos 32 bytes. Para crear el primer administrador, completá también las variables `SECURITY_BOOTSTRAP_ADMIN_*`; no guardes `.env` ni credenciales en Git.

Construí e iniciá los servicios:

```powershell
docker compose up --build -d
docker compose ps
```

Cuando PostgreSQL esté `healthy`, aplicá las migraciones y ejecutá el bootstrap inicial si configuraste las variables del administrador:

```powershell
docker compose run --rm api dotnet tool restore
docker compose run --rm api dotnet ef database update --project src/DentalPro.Infrastructure --startup-project src/DentalPro.Api
docker compose run --rm api dotnet run --project src/DentalPro.Api -- --bootstrap-security
docker compose up -d --force-recreate api
```

El bootstrap crea roles y permisos y agrega el administrador inicial si todavía no existe. Después, quitá las variables de bootstrap de `.env` antes de recrear la API. No vuelvas a ejecutar migraciones sobre una base existente sin revisar el estado y realizar un respaldo.

Abrí la aplicación en `http://localhost:4200`; la API se publica en `http://localhost:5010`. PostgreSQL se publica solo en loopback, en `localhost:5432`. Para detener los servicios conservando los datos, ejecutá `docker compose stop`; para volver a iniciarlos, `docker compose start`.

La configuración de variables está documentada en [.env.example](.env.example). La guía de [entorno de desarrollo](docs/developer-guide/02-environment-setup.md) incluye también el flujo local sin Docker y detalles de diagnóstico.

## Estructura del repositorio

- `frontend/`: aplicación Angular y pruebas de interfaz.
- `src/DentalPro.Api/`: endpoints HTTP, autenticación y autorización.
- `src/DentalPro.Application/`: casos de uso y contratos de aplicación.
- `src/DentalPro.Domain/`: entidades y reglas del dominio.
- `src/DentalPro.Infrastructure/`: persistencia, Identity y servicios técnicos.
- `tests/`: pruebas unitarias y de integración.
- `docs/`: requisitos, arquitectura, decisiones, dominio y guías de desarrollo.

## Pruebas

Desde la raíz, ejecutá las suites .NET:

```powershell
dotnet test tests/DentalPro.UnitTests/DentalPro.UnitTests.csproj
dotnet test tests/DentalPro.IntegrationTests/DentalPro.IntegrationTests.csproj
```

Desde `frontend/`, ejecutá las pruebas Angular:

```powershell
npm ci
npm test -- --watch=false
```

Algunas pruebas de integración requieren una instancia PostgreSQL aislada configurada mediante `DENTALPRO_TEST_POSTGRES_CONNECTION_STRING`. No apuntes esas pruebas a una base con datos que quieras conservar. La [guía de pruebas](docs/developer-guide/09-testing-and-debugging.md) detalla qué cubre cada suite.

## Documentación adicional

- [Arquitectura](docs/architecture/architecture.md)
- [Modelo de dominio](docs/domain/domain-model.md)
- [Requisitos del producto](docs/product/requirements.md)
- [Contexto del proyecto](docs/project-context.md)
- [Decisiones de arquitectura](docs/architecture/decisions/)
- [Guía de desarrollo](docs/developer-guide/README.md)
- [Diagrama relacional de persistencia](docs/developer-guide/06-database.md#diagrama-relacional-principal)

## Contexto académico y autoría

DentalPro se presenta como **Trabajo Práctico de PP4 — IFTS 18 — Grupo 5**. Este contexto identifica el proyecto académico; no determina por sí mismo la titularidad individual de los aportes. La autoría y los derechos de cada contribución deben acordarse entre las personas participantes. El repositorio no declara una licencia de reutilización.
