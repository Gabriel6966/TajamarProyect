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
| **AC-10** | Un usuario activo publica un trayecto de ida, vuelta o ida y vuelta (hacia Tajamar o hacia un evento existente) con plazas válidas, fecha futura y coordenadas dentro de la Comunidad de Madrid. Un usuario inactivo o con datos fuera de rango (plazas <= 0, fecha pasada o coordenadas fuera de la Comunidad de Madrid) intenta publicar. | El caso válido crea el trayecto publicado y aparece en búsquedas con sus plazas libres, sentido, origen aproximado y si admite paradas. Las coordenadas y los puntos de la geometría expuestos por la API se redondean a dos decimales (aprox. 1 km); la precisión completa se conserva solo en el servidor. La respuesta de la API nunca incluye direcciones particulares exactas. Los intentos inválidos o de usuario inactivo se rechazan sin crear trayecto. |
| **AC-11** | Un conductor cancela un trayecto propio que tiene solicitudes **Pendientes** y **Aceptadas**. Un tercero intenta cancelar ese mismo trayecto. | El tercero recibe denegación sin cambios en el trayecto. Al cancelar el conductor, el trayecto deja de aparecer en búsquedas, todas las solicitudes **Pendientes** y **Aceptadas** pasan a **Cerrada**, y se cierra la escritura de sus privados y del grupo. Se conserva el historial para las personas autorizadas y se registra un aviso por cada viajero afectado; la notificación en tiempo real se emite tras confirmar. **Cancelada** queda reservada a la baja voluntaria del viajero. |
| **AC-12** | Un usuario activo busca trayectos filtrando por destino (Tajamar o `EventoId`), sentido, fecha o zona en la Comunidad de Madrid. | Solo se devuelven trayectos publicados, futuros y con plazas libres que cumplan los filtros, con ruta/origen aproximado y sin direcciones particulares. |
| **AC-13** | Un viajero solicita plaza (o propone una parada sobre su solicitud activa) en un trayecto que admite paradas, con punto de recogida dentro de la Comunidad de Madrid. Otro viajero intenta proponer una parada en un trayecto que no las admite. | En el trayecto que admite paradas queda registrada la parada propuesta vinculada a la solicitud y al trayecto. Cuando el trayecto no admite paradas, la petición se rechaza sin crear parada. |
| **AC-14** | El conductor acepta una parada propuesta en un trayecto con ocupantes. | La parada pasa a aceptada, se recalcula la ruta aproximada y la hora estimada mediante el servicio de rutas (o se conserva el trayecto con estado degradado controlado si el servicio externo falla) y los ocupantes reciben aviso de actualización de ruta. |
| **AC-15** | El conductor rechaza una parada propuesta o un tercero intenta aceptarla/rechazarla. | Solo el conductor puede decidir. El rechazo marca la parada como rechazada y no recalcula ni altera la ruta ni los avisos de los ocupantes. |
| **AC-16** | Un participante intenta enviar un mensaje vacío o que supera el límite máximo permitido, o consulta el historial paginado de una conversación con múltiples mensajes. | Los mensajes vacíos o demasiado largos son rechazados sin persistirse. La consulta paginada devuelve el bloque solicitado en orden determinista e indica si hay más mensajes anteriores, manteniendo el acceso restringido a los participantes (`404` para terceros). |
| **AC-17** | El conductor acepta una solicitud o el viajero retira una solicitud. | El chat privado pasa a solo lectura en ambos casos. Sus dos participantes pueden consultar el historial, pero no enviar mensajes nuevos. Tras la aceptación, la conversación de grupo del trayecto es el canal activo. |
| **AC-18** | Un usuario autenticado se conecta al hub `/hubs/reservas` desde el navegador enviando el token por WebSocket (`access_token`) y recibe mensajes o avisos de ruta/cierre en `chat.html` / `trayectos.html`. | La conexión WebSocket autentica al usuario activo y entrega solo eventos autorizados; si la conexión se interrumpe y reconecta, la interfaz recarga por HTTP el estado vigente. |
| **AC-19** | Desde `trayectos.html` (`js/mapa.js`), un usuario consulta el mapa con Leaflet y OpenStreetMap, aplica filtros, ve rutas aproximadas y paradas acordadas y realiza el flujo de publicación o solicitud sin errores de consola. | El mapa muestra la atribución de OpenStreetMap, los marcadores y rutas aproximadas sin direcciones particulares, y los errores de la API (`401`, `403`, `404`, `409`, `400`) se muestran de forma legible al usuario. |
| **AC-20** | Se ejecutan las pruebas de `001-reserva-plaza` (`AC-01` a `AC-09`) junto con las nuevas pruebas de `005`. | Todos los criterios anteriores (`AC-01` a `AC-09`) siguen pasando íntegramente tras ampliar el modelo y los endpoints. |

## Decisiones ratificadas por el equipo

P4 seleccionó estas opciones y el equipo las ratificó el 8 de diciembre de 2026. La primera sección de la lista de revisión humana sigue pendiente.

1. **Chat privado tras Aceptar o Retirar — Opción B:** el privado pasa a solo lectura en ambos estados; tras aceptar, la conversación grupal es el canal activo.
2. **Cancelación de una reserva en un trayecto pasado — Opción A:** el viajero puede cancelar su propia reserva aunque `Salida <= ahora`, manteniendo el comportamiento actual de `001`. Esta decisión no concede al conductor la cancelación individual de una reserva; cancelar el trayecto completo se trata en la decisión 3.
3. **Cancelación del trayecto por el conductor — Opción B:** las solicitudes pendientes y aceptadas pasan a **Cerrada**; se cierra la escritura de los privados y del grupo y se registra un aviso por cada viajero afectado. **Cancelada** queda reservada a la baja voluntaria del viajero.

4. **Acoplamiento con `Evento` y cambio/cancelación de eventos (`003`) — Opción B:** incluir desde el inicio `EventoId` como `int?` en `Trayecto`, sin esperar a que exista la entidad `Evento`. Añadir la clave foránea y los avisos automáticos ante cambios o cancelaciones en una migración posterior, cuando `Evento` (`T-05`) esté fusionado en `dev`. El equipo ratificó esta opción el 8 de diciembre de 2026.
5. **Precisión geográfica pública:** redondear a dos decimales (aprox. 1 km) las coordenadas y todos los puntos de la geometría de ruta en las respuestas públicas; conservar la precisión completa solo en el servidor para validar y calcular rutas.

## Propuesta pendiente de ratificación: respuesta ante cambios de evento

Cuando un evento vinculado cambie o se cancele, el conductor recibirá un aviso en la aplicación y deberá elegir explícitamente **Confirmar actualización** o **Cancelar trayecto**. Esa acción registrada cuenta como respuesta; los mensajes de chat no cuentan. Si no elige ninguna opción en las 24 horas siguientes al aviso, se cerrarán las solicitudes **Pendientes** y **Aceptadas** del trayecto, se avisará a los viajeros y se conservará el historial autorizado. Estas solicitudes pasan a **Cerrada**, no a **Cancelada**, que queda reservada a la baja voluntaria del viajero. Esta propuesta requiere ratificación del equipo y su implementación queda para la integración posterior con `Evento` (`T-05`), fuera del alcance técnico de esta entrega.
