# T011 · Bloqueo entre usuarios

Gabriel aprobó el alcance de AC-11 y confirmó el visto bueno de Adriana a las tres tablas. [D04](spec.md#decisiones-de-diseño) · [AC-11](spec.md#criterios-de-aceptación).

## Comportamiento aprobado

- Una cuenta activa bloquea a la otra persona desde un privado que tiene permiso para leer. Cada cuenta administra exclusivamente sus propios bloqueos. Repetir el alta o el desbloqueo es idempotente.
- Basta cualquiera de los dos bloqueos para impedir nuevos envíos por el privado y las operaciones que establecen una nueva reserva entre conductor y viajero. El historial conserva sus permisos. Al retirar ambos bloqueos se aplican las reglas de escritura vigentes, incluido el cierre previo de una conversación.
- El botón **Eliminar chat** oculta ese privado de la lista de quien pulsa. Ambos participantes conservan el historial que ya podían consultar. El alta del bloqueo y la ocultación son acciones distintas.
- Las reservas confirmadas, los grupos de viaje, los equipos y el plazo de 24 horas siguen sus reglas vigentes. El alta de un bloqueo es privada.
- En una solicitud pendiente siguen disponibles el rechazo del conductor y la retirada del viajero. Aceptar una plaza y proponer o aceptar una parada de una solicitud pendiente requieren comprobar el bloqueo directo entre viajero y conductor. Las paradas de una reserva confirmada mantienen sus reglas.

## Solicitud y aviso entre viajeros

El detalle del trayecto muestra antes de solicitar plaza cuántos ocupantes ha bloqueado quien solicita. Si hay coincidencias, debe aceptar el aviso. El servidor comprueba que la confirmación corresponde al viajero, al trayecto y a sus bloqueos propios actuales, y la guarda junto con la solicitud en estado Pendiente.

El conductor decide por el flujo habitual. Antes de pasar la solicitud a Aceptada, el servidor revalida el bloqueo directo, el aforo y los consentimientos de quien solicita para sus propios bloqueos. Si aparece una coincidencia propia durante la espera, el solicitante puede confirmar el aviso actualizado desde el detalle. Un bloqueo entrante permite solicitar plaza y, si el bloqueo es mutuo, basta con la confirmación del solicitante respecto a su propio bloqueo. Los chats privados siguen en solo lectura mientras exista cualquiera de los dos bloqueos.

Tras confirmar la plaza, cada ocupante activo que había bloqueado al solicitante recibe un aviso privado «Un viajero al que has bloqueado se ha unido al trayecto». El aviso queda en Mi agenda para el destinatario. SignalR entrega su identificador y el del trayecto a los clientes conectados. El conductor y los demás usuarios reciben el resultado normal de la operación.

## Persistencia aprobada

| Tabla | Columnas y unicidad |
|---|---|
| `BloqueosUsuarios` | `Id int IDENTITY`, `BloqueadorId int`, `BloqueadoId int`, `CreadoEn datetimeoffset` en UTC. Claves foráneas a `UsuariosPrueba.Id`, índice único en `(BloqueadorId, BloqueadoId)` y restricción de IDs distintos. |
| `ConversacionesOcultas` | `Id int IDENTITY`, `UsuarioId int`, `ConversacionId int` y `CreadaEn datetimeoffset` en UTC. Claves foráneas a usuario y conversación, índice único por usuario y conversación. |
| `ConsentimientosBloqueoTrayecto` | `Id int IDENTITY`, `BloqueoId int`, `TrayectoId int`, `ConcedidoEn datetimeoffset` en UTC. Claves foráneas a bloqueo y trayecto e índice único en `(BloqueoId, TrayectoId)`. Retirar un bloqueo retira en cascada sus consentimientos. Un bloqueo posterior exige consentir de nuevo. |

La migración `20261214153855_AnadirBloqueosUsuarios` añade las tres tablas al modelo vigente tras el PR #32. Las escrituras comparten contexto y transacción con las operaciones que comprueban los permisos, y acceden primero al trayecto cuando corresponde y luego a las cuentas por orden de identificador. Se probó la migración exclusivamente en LocalDB temporal. [Comprobaciones de T011](tasks.md#comprobaciones-de-t011).

## Ampliación aprobada por Gabriel

Gabriel confirmó el visto bueno verbal de Adriana a la tabla de avisos y la vinculación de las suscripciones. Las migraciones de esta ampliación son aditivas y se comprueban en LocalDB temporal.

### Primer commit · Aviso privado en Mi agenda

Al confirmar una plaza, guardar en la misma transacción un aviso por cada ocupante activo que había bloqueado al nuevo viajero. La clave lógica es la aceptación y su destinatario. Crear o rechazar una solicitud carece de ese efecto. Una aceptación concurrente o repetida produce una fila por destinatario. La bandeja sigue disponible aunque el navegador tenga desactivado Web Push.

La tabla `AvisosIncorporacionTrayecto` tiene `Id int IDENTITY`, `SolicitudId int`, `DestinatarioId int`, `CreadoEn datetimeoffset` y `LeidoEn datetimeoffset NULL`. Tiene claves foráneas a `Solicitudes` y `UsuariosPrueba` sin cascada, un índice único en `(SolicitudId, DestinatarioId)` y un índice para consultar por `(DestinatarioId, Id)`. El trayecto se obtiene de la solicitud. El texto se genera al consultar, de modo que basta guardar referencias y fechas. `AvisosCierre` conserva su función actual.

`GET /api/avisos/trayectos` devuelve `{ avisos, siguienteCursorId }` y admite `antesDeId`. Cada aviso proyecta `id`, `trayectoId`, `texto`, `creadoEn` y `leido`, sin identificadores de solicitante o persona bloqueada. `PUT /api/avisos/trayectos/{id}/leido` requiere la sesión activa del destinatario y CSRF en acceso real. Marcarlo varias veces conserva la primera fecha de lectura. El aviso SignalR queda como entrega inmediata y usa el ID del aviso persistido. La sección de la agenda consume este contrato.

### Segundo commit · Web Push opcional por dispositivo

Reutilizar la suscripción de navegador, el registro de service worker y el transporte VAPID ya presentes. Añadir a `SuscripcionesPush` dos campos anulables: `SesionAccesoId uniqueidentifier` y `MaterialNavegadorProtegido nvarchar(800)`. El primero referencia la sesión de la app con borrado en cascada y se indexa. El segundo guarda, protegido por el servidor, el material `p256dh` y `auth` necesario para cifrar el mensaje. Los equipos con antiguas suscripciones de agenda pueden optar expresamente por activar la nueva entrega. Las suscripciones anteriores carecen de vínculo para los avisos de T011.

La activación exige HTTPS, una sesión activa y CSRF. Cerrar sesión o sustituirla borra el vínculo de ese navegador. Desactivar Web Push elimina solo su suscripción. Se comprueba también la sesión antes de enviar y antes de mostrar la notificación, para que una entrega en tránsito no aparezca bajo otra cuenta. El service worker solicita `GET /api/push/trayectos/entrega` con un ticket opaco en `X-Tajamar-Push`. El servidor devuelve `204` únicamente para la sesión y la suscripción vigentes a las que se emitió el ticket. Las claves privadas del servidor y el material de cifrado no se versionan ni se registran en logs.

Tras el commit SQL se intenta un envío por suscripción habilitada vigente. El mensaje cifrado contiene solo el tipo y el ticket. La notificación muestra «Hay una novedad en tu trayecto» y abre `/agenda.html#avisos-trayecto` para consultar la bandeja autenticada. El fallo del proveedor deja el aviso persistido. Para evitar alertas duplicadas, esa aceptación tiene un solo intento por dispositivo y la bandeja sigue siendo la referencia en caso de timeout o entrega perdida. Se reutilizan la validación de destinos HTTPS y el bloqueo de redirecciones.

### Verificación y configuración

Las migraciones se aplicaron en LocalDB temporal desde el esquema anterior y desde una base nueva. La prueba integrada usó dos sesiones de prueba y un proveedor simulado. Comprobó un intento por dispositivo tras aceptar la plaza, el cifrado del ticket, la revocación selectiva y que la plaza y el aviso quedan guardados si falla un envío.

El proveedor real aceptó con HTTP `201` un mensaje generado con el cifrado y transporte de la app para un perfil de Chrome temporal. El service worker recibió y mostró el texto genérico sin pestañas de la app abiertas. La autorización del ticket en esa prueba de navegador fue simulada. [Cifrado Web Push, RFC 8291](https://www.rfc-editor.org/rfc/rfc8291.html).

Para habilitarlo en un entorno compartido, servir la app por HTTPS y configurar `Push__ClavePrivada` de forma estable como secreto del servidor. Mantener el almacén de ASP.NET Core Data Protection que protege las suscripciones y los tickets, compartido si hay varias instancias. Cada dispositivo activa el permiso desde Mi agenda. [Comprobaciones](tasks.md#ampliación-de-avisos-de-t011).
