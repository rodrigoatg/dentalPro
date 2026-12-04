# Frontend de DentalPro

Cliente web de DentalPro desarrollado con Angular 21. La aplicación incluye inicio de sesión, dashboard, administración de usuarios y permisos, pacientes, agenda e historia clínica. La historia muestra el odontograma actual de forma gráfica y permite consultar su historial en modo de solo lectura. El alcance visible depende de los permisos del usuario autenticado.

Para una instalación completa con API y PostgreSQL, seguí la [guía principal](../README.md). Este proyecto Angular también puede ejecutarse por separado para desarrollo.

## Requisitos

- Node.js 22.
- npm 10.9.0, declarado en `package.json`.
- Una API DentalPro disponible. En desarrollo local, el proxy `proxy.conf.json` envía `/api` a `http://localhost:5010`.

## Desarrollo local

Desde esta carpeta:

```powershell
npm ci
npm start
```

Abrí `http://localhost:4200`. Para ejecutar frontend y API mediante Docker Compose, la configuración usa `proxy.docker.conf.json`; ese proxy apunta al servicio `api` dentro de la red Compose.

## Verificación

```powershell
npm test -- --watch=false
npm run build
```

Los specs de Angular están junto a las páginas y servicios que verifican. La raíz del repositorio contiene el resto de suites y sus instrucciones en la [guía de pruebas](../docs/developer-guide/09-testing-and-debugging.md).
