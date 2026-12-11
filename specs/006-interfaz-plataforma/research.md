# Investigación y decisiones: Interfaz y flujos de la plataforma

## Decisiones de producto confirmadas

| Tema | Decisión | Alternativa considerada | Motivo |
|---|---|---|---|
| Chat privado al aceptar | La reserva se decide individualmente. Al aceptar, el viajero entra en el grupo y su privado queda en solo lectura. | Mantener escritura en el privado después de aceptar. | El grupo es el canal activo compartido y el privado conserva el historial sin afectar a otros viajeros. |
| Chat privado al rechazar | El privado queda en solo lectura y no se ocupa una plaza. | Mantener el chat abierto. | La decisión cierra esa solicitud concreta. |
| Chat privado mientras se espera | Con la solicitud **Pendiente**, conductor y viajero pueden escribir. Al retirar, el privado queda en solo lectura. | Cerrar el chat antes de decidir. | Permite coordinar la solicitud sin convertir mensajes del grupo en decisiones. |
| Plazo de respuesta | Cada solicitud tiene 24 horas desde que pasa a **Pendiente**. Aceptar, rechazar o retirar detiene solo ese plazo. Al vencer, esa solicitud pasa a **Cerrada**, su privado queda en solo lectura y se avisa al viajero. | Un plazo compartido por trayecto o una respuesta inferida de mensajes. | Aísla las decisiones y el vencimiento por reserva. |
| Cancelación del viajero tras la salida | Se permite, manteniendo el comportamiento vigente de `001-reserva-plaza`. | Bloquearla con `409 Conflict`. | Decisión del usuario; conservar el comportamiento existente evita cambiar la regla del piloto. |
| Cancelación del trayecto por el conductor | Las solicitudes pendientes pasan a **Cerrada** y las aceptadas a **Cancelada**. Privados y grupo quedan en solo lectura; se conserva el historial autorizado y se avisa a los afectados. | Cerrar también las aceptadas como **Cerrada**. | Se conserva **Cancelada** para la reserva confirmada que termina por cancelación del viaje. |
| Relación entre trayectos y eventos | Crear primero `Evento` y añadir luego la clave foránea opcional `Trayecto.EventoId`. Los cambios y cancelaciones de eventos no generan automatismos en esta entrega. | Mantener solo un identificador sin clave foránea o posponer indefinidamente el vínculo. | Los dominios se implementan en esta rama y la integridad referencial debe quedar en SQL Server. |

Las decisiones de movilidad se incorporan a `specs/005-coche-compartido/spec.md` tras la confirmación del usuario. La lista de revisión humana de 005 sigue pendiente; registrar una decisión en la especificación no equivale a aprobar el PR.

## Hallazgos técnicos que condicionan el plan

- La solución usa ASP.NET Core sobre .NET 10, EF Core y SQL Server. `TajamarDbContext` es el contexto registrado en `Program.cs` y ya contiene las entidades de reservas.
- La capa de acceso, los módulos de Eventos, Hackatones y Moderación y el cliente `wwwroot/js/api.js` son actualmente marcadores de posición. Las rutas de reservas y conversaciones de 001 sí están registradas; se ampliarán donde haga falta sin duplicar el flujo existente.
- El proyecto de pruebas usa xUnit y bases SQL Server temporales mediante `TAJAMAR_TEST_SQLSERVER` o LocalDB en Windows. Las pruebas de capacidad, índices y bloqueos deben seguir usando SQL Server; SQLite no es un sustituto equivalente.
- `specs/003-eventos-calendario/spec.md` y `specs/004-hackatones-equipos/spec.md` son actualmente marcadores de posición. La especificación 006 aporta requisitos funcionales de alto nivel, pero el modelo, contratos y reglas que falten deben revisarse y aprobarse antes de escribir migraciones o APIs.
- Las exportaciones Stitch son la referencia visual, no una fuente de autorización ni de datos. No se trasladarán contraseñas de ejemplo, roles de cliente ni resultados simulados.

## Límites

Este plan no incorpora autenticación real de Tajamar, administración de usuarios o eventos, PWA/push, bot de Telegram, asistente de Claude ni cambios/cancelaciones automáticos de eventos. Las transiciones de eventos e hackatones no descritas en una especificación aprobada permanecen fuera del alcance.
