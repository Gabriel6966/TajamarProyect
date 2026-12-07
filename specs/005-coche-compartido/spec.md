# Coche compartido: publicación, rutas, paradas y chat

Esta especificación amplía [Reserva de una plaza en coche compartido](../001-reserva-plaza/spec.md) para completar el módulo de movilidad (**P4**). Parte de las reglas ya verificadas de `AC-01` a `AC-09`, que deben seguir cumpliéndose sin regresiones.

Como conductor activo, quiero publicar y cancelar mis trayectos hacia Tajamar o hacia un evento, indicar si admito paradas y gestionar puntos de recogida recalculando la ruta. Como viajero activo, quiero buscar viajes en un mapa de la Comunidad de Madrid, proponer una parada cuando el trayecto lo permita y comunicarme por chat en tiempo real sin exponer direcciones particulares.

## Alcance

Abarca:

1. **Publicación y cancelación de trayectos:** alta de viajes de ida, vuelta o ida y vuelta hacia Tajamar o un evento (`EventoId`), edición/cancelación por el conductor con cierre de solicitudes pendientes y aviso a los afectados.
2. **Búsqueda y privacidad geográfica:** filtrado de trayectos publicados, futuros y con plazas dentro de la Comunidad de Madrid, ocultando siempre las direcciones particulares en API y mapa.
3. **Paradas acordadas y rutas:** propuesta de parada por parte del viajero cuando el trayecto admite paradas, aceptación o rechazo por el conductor, recálculo de ruta aproximada y hora estimada con OpenRouteService y aviso a los ocupantes.
4. **Mejoras del chat y tiempo real:** límite de longitud de mensaje, paginación del historial, soporte de autenticación SignalR en WebSockets (`access_token`) y reglas pendientes sobre el chat privado tras aceptar o retirar.
5. **Interfaz web del bloque P4:** pantallas `trayectos.html` y `chat.html` con `js/mapa.js` (Leaflet + OpenStreetMap) y `js/chat.js` (SignalR + HTTP), apoyadas en `js/api.js`.

Quedan fuera de esta especificación (pertenecen a otros bloques o especificaciones):

- Autenticación real con credenciales de Tajamar (`002-acceso-usuarios`). Mientras no esté integrada, se usa la identidad proporcionada por la capa de acceso vigente en desarrollo/servidor.
- Creación, edición y calendario de eventos (`003-eventos-calendario`), aunque `Trayecto` deja preparado el vínculo opcional `EventoId` y la reacción ante cambios/cancelaciones de evento según los acuerdos del equipo.
- Notificaciones push, bot de Telegram y vista consolidada de *Mi agenda* (`Notificaciones/` y `Eventos/`), con los que P4 coordinará los eventos emitidos.
- Valoraciones post-viaje, coste orientativo por km, ahorro de CO₂ y alertas de búsquedas guardadas (marcados como evolución posterior en el [README](../../README.md)).

## Criterios de aceptación

| ID | Situación | Resultado observable |
| --- | --- | --- |
| **AC-10** | Un usuario activo publica un trayecto de ida, vuelta o ida y vuelta (hacia Tajamar o hacia un evento existente) con plazas válidas, fecha futura y coordenadas dentro de la Comunidad de Madrid. Un usuario inactivo o con datos fuera de rango (plazas <= 0, fecha pasada o coordenadas fuera de la Comunidad de Madrid) intenta publicar. | El caso válido crea el trayecto publicado y aparece en búsquedas con sus plazas libres, sentido, origen aproximado y si admite paradas. La respuesta de la API nunca incluye direcciones particulares exactas. Los intentos inválidos o de usuario inactivo se rechazan sin crear trayecto. |
| **AC-11** | Un conductor cancela un trayecto propio que tiene solicitudes **Pendientes** y **Aceptadas**. Un tercero intenta cancelar ese mismo trayecto. | El tercero recibe denegación sin cambios en el trayecto. Al cancelar el conductor, el trayecto deja de aparecer en búsquedas, las solicitudes pendientes pasan a **Cerrada** (con sus privados en solo lectura), se gestiona la baja/cierre de las aceptadas según el acuerdo vigente y se registra aviso para los viajeros afectados y notificación en tiempo real tras confirmar. |
| **AC-12** | Un usuario activo busca trayectos filtrando por destino (Tajamar o `EventoId`), sentido, fecha o zona en la Comunidad de Madrid. | Solo se devuelven trayectos publicados, futuros y con plazas libres que cumplan los filtros, con ruta/origen aproximado y sin direcciones particulares. |
| **AC-13** | Un viajero solicita plaza (o propone una parada sobre su solicitud activa) en un trayecto que admite paradas, con punto de recogida dentro de la Comunidad de Madrid. Otro viajero intenta proponer una parada en un trayecto que no las admite. | En el trayecto que admite paradas queda registrada la parada propuesta vinculada a la solicitud y al trayecto. Cuando el trayecto no admite paradas, la petición se rechaza sin crear parada. |
| **AC-14** | El conductor acepta una parada propuesta en un trayecto con ocupantes. | La parada pasa a aceptada, se recalcula la ruta aproximada y la hora estimada mediante el servicio de rutas (o se conserva el trayecto con estado degradado controlado si el servicio externo falla) y los ocupantes reciben aviso de actualización de ruta. |
| **AC-15** | El conductor rechaza una parada propuesta o un tercero intenta aceptarla/rechazarla. | Solo el conductor puede decidir. El rechazo marca la parada como rechazada y no recalcula ni altera la ruta ni los avisos de los ocupantes. |
| **AC-16** | Un participante intenta enviar un mensaje vacío o que supera el límite máximo permitido, o consulta el historial paginado de una conversación con múltiples mensajes. | Los mensajes vacíos o demasiado largos son rechazados sin persistirse. La consulta paginada devuelve el bloque solicitado en orden determinista e indica si hay más mensajes anteriores, manteniendo el acceso restringido a los participantes (`404` para terceros). |
| **AC-17** | Se resuelven los permisos pendientes del chat privado tras **Aceptar** o **Retirar** una solicitud (`001` los dejó abiertos). | El comportamiento implementado coincide exactamente con la decisión aprobada en «Decisiones abiertas»: lectura permitida solo a sus dos participantes y escritura permitida o bloqueada según el estado acordado. |
| **AC-18** | Un usuario autenticado se conecta al hub `/hubs/reservas` desde el navegador enviando el token por WebSocket (`access_token`) y recibe mensajes o avisos de ruta/cierre en `chat.html` / `trayectos.html`. | La conexión WebSocket autentica al usuario activo y entrega solo eventos autorizados; si la conexión se interrumpe y reconecta, la interfaz recarga por HTTP el estado vigente. |
| **AC-19** | Desde `trayectos.html` (`js/mapa.js`), un usuario consulta el mapa con Leaflet y OpenStreetMap, aplica filtros, ve rutas aproximadas y paradas acordadas y realiza el flujo de publicación o solicitud sin errores de consola. | El mapa muestra la atribución de OpenStreetMap, los marcadores y rutas aproximadas sin direcciones particulares, y los errores de la API (`401`, `403`, `404`, `409`, `400`) se muestran de forma legible al usuario. |
| **AC-20** | Se ejecutan las pruebas de `001-reserva-plaza` (`AC-01` a `AC-09`) junto con las nuevas pruebas de `005`. | Todos los criterios anteriores (`AC-01` a `AC-09`) siguen pasando íntegramente tras ampliar el modelo y los endpoints. |

## Decisiones abiertas ❓

Según [la constitución del equipo](../../.specify/memory/constitution.md), estas cuestiones deben aprobarse antes de implementar la tarea afectada:

1. **❓ Estado del chat privado al Aceptar o Retirar una solicitud** (pendiente desde `001` y [Conversaciones/README.md](../../src/Tajamar.Web/Conversaciones/README.md)):
   - *Opción A:* Pasar a solo lectura al **Retirar**; mantenerlo abierto tras **Aceptar** para coordinar detalles personales sin exponerlos al grupo.
   - *Opción B (recomendada):* Pasar el privado a **solo lectura** tanto al **Retirar** como al **Aceptar**, dejando la conversación grupal del trayecto como único canal activo tras confirmar la plaza (simplifica la moderación y evita chats duplicados una vez aceptado).
2. **❓ Cancelación de una reserva en un trayecto ya pasado** ([Reservas/README.md](../../src/Tajamar.Web/Reservas/README.md) y [guia-funcional-tecnica.md](../../docs/analisis%20funcional/guia-funcional-tecnica.md)):
   - *Opción A:* Mantener el comportamiento actual de `001`, que permite cancelar aunque `Salida <= ahora`.
   - *Opción B (recomendada):* Bloquear la cancelación cuando el trayecto ya ha salido (`Salida <= ahora`) devolviendo `409 Conflict`, preservando el historial de ocupación real del viaje.
3. **❓ Estado de las solicitudes Aceptadas cuando el conductor cancela el trayecto** ([README](../../README.md) y [Reservas/README.md](../../src/Tajamar.Web/Reservas/README.md)):
   - *Opción A:* Pasar las **Pendientes** a **Cerrada** y las **Aceptadas** a **Cancelada**, retirando a los ocupantes del grupo (o cerrando el grupo a escritura) y persistiendo aviso para todos.
   - *Opción B (recomendada):* Pasar tanto **Pendientes** como **Aceptadas** afectadas por la cancelación del conductor a **Cerrada** (reservando **Cancelada** para la baja voluntaria del viajero), cerrar la escritura de los privados y del grupo, y registrar un aviso por cada solicitante u ocupante afectado.
4. **❓ Acoplamiento con `Evento` y cambio/cancelación de eventos (`003`)**:
   - *Opción A:* Esperar a que P2 añada `Evento` al `TajamarDbContext` antes de implementar `PublicacionEndpoints`.
   - *Opción B (recomendada):* Modelar `EventoId` (`int?`) en `Trayecto` desde el inicio sin bloquearse; añadir la clave foránea y el aviso automático por cambios de evento en una migración posterior en cuanto `Evento` (`T-05`) esté fusionado en `dev`.
