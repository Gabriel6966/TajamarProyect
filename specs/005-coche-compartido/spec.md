# Coche compartido: publicación, rutas, paradas y chat

Esta especificación amplía [Reserva de una plaza en coche compartido](../001-reserva-plaza/spec.md) para completar el módulo de movilidad (**P4**). Parte de las reglas ya verificadas de `AC-01` a `AC-09`, que deben seguir cumpliéndose sin regresiones.

Como conductor activo, quiero publicar y cancelar mis trayectos hacia Tajamar o hacia un evento, indicar si admito paradas y gestionar puntos de recogida recalculando la ruta. Como viajero activo, quiero buscar viajes en un mapa de la Comunidad de Madrid, proponer una parada cuando el trayecto lo permita y comunicarme por chat en tiempo real sin exponer direcciones particulares.

## Alcance

Abarca:

1. **Publicación y cancelación de trayectos:** alta de viajes de ida, vuelta o ida y vuelta hacia Tajamar o un evento (`EventoId`), edición/cancelación por el conductor con cierre de solicitudes pendientes y aviso a los afectados.
2. **Búsqueda y privacidad geográfica:** filtrado de trayectos publicados, futuros y con plazas dentro de la Comunidad de Madrid, ocultando siempre las direcciones particulares en API y mapa.
3. **Paradas acordadas y rutas:** propuesta de parada por parte del viajero cuando el trayecto admite paradas, aceptación o rechazo por el conductor, recálculo de ruta aproximada y hora estimada con OpenRouteService y aviso a los ocupantes.
4. **Mejoras del chat y tiempo real:** límite de longitud de mensaje, paginación del historial, soporte de autenticación SignalR en WebSockets (`access_token`) y aplicación de las reglas acordadas para el chat privado tras aceptar o retirar.
5. **Interfaz web del bloque P4:** pantallas `trayectos.html` y `chat.html` con `js/mapa.js` (Leaflet + OpenStreetMap) y `js/chat.js` (SignalR + HTTP), apoyadas en `js/api.js`.

Quedan fuera de esta especificación (pertenecen a otros bloques o especificaciones):

- Autenticación real con credenciales de Tajamar (`002-acceso-usuarios`). Mientras no esté integrada, se usa la identidad proporcionada por la capa de acceso vigente en desarrollo/servidor.
- Creación, edición y calendario de eventos (`003-eventos-calendario`), aunque `Trayecto` deja preparado el vínculo opcional `EventoId` y la reacción ante cambios/cancelaciones de evento según los acuerdos del equipo.
- Notificaciones push, bot de Telegram y vista consolidada de *Mi agenda* (`Notificaciones/` y `Eventos/`), con los que P4 coordinará los eventos emitidos.
- Valoraciones post-viaje, coste orientativo por km, ahorro de CO₂ y alertas de búsquedas guardadas (marcados como evolución posterior en el [README](../../README.md)).

## Criterios de aceptación

| ID | Situación | Resultado observable |
| --- | --- | --- |
| **AC-10** | Un usuario activo publica un trayecto de ida, vuelta o ida y vuelta (hacia Tajamar o hacia un evento existente) con plazas válidas, fecha futura y coordenadas dentro de la Comunidad de Madrid. Un usuario inactivo o con datos fuera de rango (plazas <= 0, fecha pasada o coordenadas fuera de la Comunidad de Madrid) intenta publicar. | El caso válido crea el trayecto publicado y aparece en búsquedas con sus plazas libres, sentido, origen aproximado y si admite paradas. Las coordenadas puntuales expuestas por la API se redondean a dos decimales (aprox. 1 km) y la geometría de ruta recorta los primeros y últimos 500 m conservando precisión de calle (5 decimales) en el recorrido intermedio (o redondea a dos decimales si el recorrido completo es <= 1 km); la precisión completa se conserva solo en el servidor. La respuesta de la API nunca incluye direcciones particulares exactas. Los intentos inválidos o de usuario inactivo se rechazan sin crear trayecto. |
| **AC-11** | Un conductor cancela un trayecto propio que tiene solicitudes **Pendientes** y **Aceptadas**. Un tercero intenta cancelar ese mismo trayecto. | El tercero recibe denegación sin cambios en el trayecto. Al cancelar el conductor, el trayecto pasa a **Cancelado** y deja de aparecer en búsquedas; todas las solicitudes **Pendientes** y **Aceptadas** pasan directamente a **Cancelada** sin requerir acción del viajero, y se cierra la escritura de sus privados y del grupo. Se conserva el historial para las personas autorizadas y se registra un aviso por cada viajero afectado; la notificación en tiempo real se emite tras confirmar. |
| **AC-12** | Un usuario activo busca trayectos filtrando por destino (Tajamar o `EventoId`), sentido, fecha o zona en la Comunidad de Madrid. | Solo se devuelven trayectos publicados, futuros y con plazas libres que cumplan los filtros, con ruta/origen aproximado y sin direcciones particulares. |
| **AC-13** | Un viajero solicita plaza (o propone una parada sobre su solicitud activa) en un trayecto que admite paradas, con punto de recogida dentro de la Comunidad de Madrid. Otro viajero intenta proponer una parada en un trayecto que no las admite. | En el trayecto que admite paradas queda registrada la parada propuesta vinculada a la solicitud y al trayecto. Cuando el trayecto no admite paradas, la petición se rechaza sin crear parada. |
| **AC-14** | El conductor acepta una parada propuesta en un trayecto con ocupantes. | La parada pasa a aceptada, se recalcula la ruta aproximada y la hora estimada mediante el servicio de rutas (o se conserva el trayecto con estado degradado controlado si el servicio externo falla) y los ocupantes reciben aviso de actualización de ruta. |
| **AC-15** | El conductor rechaza una parada propuesta o un tercero intenta aceptarla/rechazarla. | Solo el conductor puede decidir. El rechazo marca la parada como rechazada y no recalcula ni altera la ruta ni los avisos de los ocupantes. |
| **AC-16** | Un participante intenta enviar un mensaje vacío o que supera el límite máximo permitido, o consulta el historial paginado de una conversación con múltiples mensajes. | Los mensajes vacíos o demasiado largos son rechazados sin persistirse. La consulta paginada devuelve el bloque solicitado en orden determinista e indica si hay más mensajes anteriores, manteniendo el acceso restringido a los participantes (`404` para terceros). |
| **AC-17** | El conductor decide una solicitud pendiente concreta mediante **Aceptar** o **Rechazar**, o el viajero la retira. | Cada solicitud pendiente muestra sus propias acciones **Aceptar** y **Rechazar**. **Aceptar** afecta solo a esa solicitud: reserva la plaza, incorpora al viajero al grupo del trayecto y deja su chat privado en solo lectura. **Rechazar** afecta solo a esa solicitud, no reserva plaza y deja su chat privado en solo lectura. Al retirar, el privado también queda en solo lectura. Los participantes conservan el historial; tras aceptar, el grupo es el canal activo. Un mensaje genérico en el grupo no resuelve otras solicitudes. |
| **AC-18** | Un usuario autenticado se conecta al hub `/hubs/reservas` desde el navegador enviando el token por WebSocket (`access_token`) y recibe mensajes o avisos de ruta/cierre en `chat.html` / `trayectos.html`. | La conexión WebSocket autentica al usuario activo y entrega solo eventos autorizados; si la conexión se interrumpe y reconecta, la interfaz recarga por HTTP el estado vigente. |
| **AC-19** | Desde `trayectos.html` (`js/mapa.js`), un usuario consulta el mapa con Leaflet y OpenStreetMap, aplica filtros, ve rutas aproximadas y paradas acordadas y realiza el flujo de publicación o solicitud sin errores de consola. | El mapa muestra la atribución de OpenStreetMap, los marcadores y rutas aproximadas sin direcciones particulares, y los errores de la API (`401`, `403`, `404`, `409`, `400`) se muestran de forma legible al usuario. |
| **AC-20** | Se ejecutan las pruebas de `001-reserva-plaza` (`AC-01` a `AC-09`) junto con las nuevas pruebas de `005`. | Todos los criterios anteriores (`AC-01` a `AC-09`) siguen pasando íntegramente tras ampliar el modelo y los endpoints. |

## Decisiones ratificadas por el equipo

P4 seleccionó estas opciones y el equipo las ratificó el 8 de diciembre de 2026. La primera sección de la lista de revisión humana sigue pendiente. Tras el comentario del PR se aclara que **Rechazar** también deja en solo lectura el chat de esa solicitud.

1. **Chat privado tras resolver una solicitud — Opción B:** el privado pasa a solo lectura tras **Aceptar**, **Rechazar** o **Retirar**; tras aceptar, la conversación grupal es el canal activo.
2. **Cancelación de una reserva en un trayecto pasado — Opción A:** el viajero puede cancelar su propia reserva aunque `Salida <= ahora`, manteniendo el comportamiento actual de `001`. Esta decisión no concede al conductor la cancelación individual de una reserva; cancelar el trayecto completo se trata en la decisión 3.
3. **Cancelación del trayecto por el conductor:** al cancelar el conductor, el trayecto pasa a **Cancelado** de inmediato sin requerir confirmación de los viajeros; las solicitudes **Pendientes** y **Aceptadas** pasan a **Cancelada**, se cierra la escritura de los privados y del grupo y se registra y notifica un aviso por cada viajero afectado.

4. **Acoplamiento con `Evento` y cambio/cancelación de eventos (`003`) — Opción B:** incluir desde el inicio `EventoId` como `int?` en `Trayecto`, sin esperar a que exista la entidad `Evento`. Añadir la clave foránea y los avisos automáticos ante cambios o cancelaciones en una migración posterior, cuando `Evento` (`T-05`) esté fusionado en `dev`. El equipo ratificó esta opción el 8 de diciembre de 2026.
5. **Precisión geográfica pública:** redondear a dos decimales (aprox. 1 km) las coordenadas puntuales de marcadores y recortar los primeros y últimos 500 m de la geometría de ruta conservando precisión de calle (5 decimales) en el tramo central (con respaldo a dos decimales en rutas <= 1 km); conservar la precisión completa solo en el servidor para validar y calcular rutas.
6. **Cancelación del evento vinculado (`003` + `005`):** si `Evento.Cancelado = 1`, el trayecto vinculado desaparece de `GET /api/trayectos` (y responde `404` a no participantes en `GET /api/trayectos/{id}`), pero conserva las reservas existentes y su historial de chats para conductor y participantes, mostrando `EventoCancelado` (*«Evento cancelado»*). Quedan bloqueadas (`409`) nuevas solicitudes de plaza, aceptaciones y propuestas/aceptaciones de paradas nuevas; el viajero puede retirar o cancelar su reserva y el conductor decide rechazar pendientes o cancelar el trayecto completo.

## Plazo de respuesta por solicitud

El plazo de 24 horas está asociado a cada solicitud pendiente. **Aceptar** o **Rechazar** desde esa solicitud cuenta como respuesta y detiene únicamente su plazo; los mensajes del grupo y las decisiones sobre otras solicitudes no lo afectan.

Decisiones acordadas con Adriana el 15 de diciembre de 2026:

- El plazo empieza al enviar la solicitud (`Solicitud.CreadaEn`) y vence 24 horas después.
- Si vence sin respuesta, la solicitud pasa a `Cerrada`, su chat privado queda en solo lectura y el viajero recibe un aviso de cierre (mismo aviso que al cerrarse por una aceptación).
- Un proceso en segundo plano (`CaducidadSolicitudesTrabajo`) revisa las solicitudes cada minuto.
- Aceptar o rechazar una solicitud vencida devuelve 409, aunque el proceso aún no la haya cerrado.
- Las solicitudes pendientes anteriores a la migración empiezan a contar desde el momento de aplicarla.
