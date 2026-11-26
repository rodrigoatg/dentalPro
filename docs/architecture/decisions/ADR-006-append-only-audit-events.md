# ADR-006 — Eventos de auditoría de solo anexado

## Estado

Aceptada. La persistencia y escritura están implementadas parcialmente para operaciones de agenda y registro clínico.

## Contexto

DentalPro requiere trazabilidad de operaciones relevantes. La auditoría operativa y las versiones clínicas responden preguntas distintas; la auditoría no reemplaza el historial clínico. El esquema actual incluye la tabla `AuditEvents` y un escritor de Infrastructure, pero no un agregado de Domain ni una API para consultar estos eventos.

## Decisión

- Persistir eventos en `AuditEvents`, sin adoptar Event Sourcing, un bus de eventos, proyecciones ni registro de cada lectura.
- Cada fila guarda identificador, actor, instante UTC, acción, tipo e identificador del recurso afectado y un identificador relacionado opcional. El esquema actual no almacena metadatos estructurados adicionales.
- Escribir el evento en la misma unidad de trabajo que la operación auditada, para que el registro acompañe el resultado persistido.
- Registrar solo los identificadores y datos necesarios para la trazabilidad; no duplicar datos clínicos ni notas de turnos.
- Mantener la escritura en Application e Infrastructure. El código actual agrega filas y no implementa operaciones de actualización o eliminación de eventos. La lectura requiere autorización propia si se incorpora un endpoint.
- No acoplar los agregados de Domain al mecanismo de persistencia de auditoría.

## Consecuencias

- Las operaciones de agenda y clínicas implementadas transmiten el actor autenticado al escritor de auditoría.
- La cobertura actual incluye operaciones de agenda y creación de entradas clínicas. La auditoría de pacientes y autenticación sigue pendiente.
- Retención, exportación, autorización de lectura y plazos regulatorios requieren decisiones operativas y no quedan definidos por este ADR.

## Alternativas consideradas

### Actualizar únicamente la fila del turno

Se descarta porque sobrescribir el estado o el horario no conserva por sí solo el actor y el historial de acciones.

### Guardar instantáneas completas del turno en cada evento

Se descarta porque duplica innecesariamente contexto personal o clínico. El evento conserva identificadores de trazabilidad; el estado actual permanece en su agregado.

### Event Sourcing completo

No se selecciona. El alcance requiere evidencia de auditoría de solo anexado, no reconstruir todo el estado de la aplicación desde un flujo completo.