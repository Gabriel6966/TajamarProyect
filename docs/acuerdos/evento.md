# Acuerdo: Evento

## Lo que ya dice el README
- Datos: nombre, dirección, fecha, hora y estado de finalización.
- La web es obligatoria en eventos y opcional en hackatones.
- Misma web y fecha: se muestra un aviso (no se bloquea).
- Cada hackatón se vincula a un único evento.
- Un cambio de hora o cancelación avisa a asistentes y conductores.

## Modelo propuesto

| Campo | Tipo | Obligatorio | Nota |
|---|---|---|---|
| `Id` | int IDENTITY | Sí | |
| `CreadorId` | int | Sí | Usuario que publica |
| `Nombre` | texto (200) | Sí | |
| `Direccion` | texto (300) | Sí | |
| `FechaHora` | DateTimeOffset | Sí | |
| `Web` | texto (500) | Según tipo | Opcional si es hackatón |
| `EsHackaton` | bool | Sí | Decide si la web es obligatoria |
| `Latitud`, `Longitud` | decimal | No | Mapa de trayectos |
| `Finalizado` | bool | Sí | |
| `Cancelado` | bool | Sí | |

## Relaciones
- `Asistencia`: única por `(EventoId, UsuarioId)`.
- `Hackaton.EventoId`: único.
- `Trayecto.EventoId`: opcional; vacío significa destino Tajamar.

## Decisiones de Gabriel para revisión del equipo

| Tema | Decisión |
|---|---|
| Edición y cancelación | Solo puede editar o cancelar una cuenta activa cuyo `UsuarioId` coincide con `CreadorId`. La misma regla se aplica al administrador. |
| Misma fecha | Comparar el día de calendario de cada fecha en `Europe/Madrid`, aplicando el desfase horario vigente en cada instante, también en los cambios de hora. Si coinciden el día y la web indicada, se muestra un aviso y se puede continuar. |
| Conservación del evento | Al cancelar, marcar `Cancelado` y conservar el registro. |
| Respuesta del conductor | El conductor tiene 24 horas para responder ante un cambio de hora o la cancelación de un evento vinculado a su trayecto. |

Adriana (P2) y Álvaro deben concretar el instante en que empieza el plazo, las reglas de aplicación al vencer y las posibles excepciones. El diseño del producto ya prevé avisar a los ocupantes y dejar el trayecto en **Pendiente de revisión** si vence el plazo sin respuesta. [Reglas del producto](../../README.md) · [Matriz de T002](../../specs/002-acceso-usuarios/identidad-y-permisos.md#matriz-de-permisos).

**Dueño:** P2. Los demás usan `EventoId` y no modifican la entidad.
