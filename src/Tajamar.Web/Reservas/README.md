# Coche compartido: trayectos y reservas

**Carpeta:** `src/Tajamar.Web/Reservas/` · **Responsable propuesto:** P4

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Publicar viajes, buscarlos y reservar plaza. La reserva ya está programada en `feat/001-reserva-plaza`.

## Requisitos

- Trayecto de ida, vuelta o ida y vuelta, con fecha, hora y plazas; destino Tajamar o un evento.
- Mapa limitado al contorno oficial de la Comunidad de Madrid; las coordenadas de rutas fuera de ese límite se rechazan. Las direcciones particulares permanecen ocultas.
- La API redondea las coordenadas y la geometría de ruta públicas a dos decimales (aprox. 1 km); el servidor conserva la precisión completa para validación y cálculo.
- **AC-10.** Antes de calcular una ruta, se rechaza cualquier punto fuera de los límites oficiales de la Comunidad de Madrid, sin llamar al proveedor de rutas.
- Estados: Pendiente, Aceptada, Rechazada, Retirada, Cancelada, Cerrada.
- Nunca más ocupantes que plazas; una solicitud activa por usuario y trayecto; el conductor no se solicita a sí mismo.
- Un trayecto lleno o pasado no aparece en búsquedas.
- Parada o desvío aceptado: recalcular ruta y hora, y avisar.
- Decisión ratificada por el equipo: se mantiene la cancelación voluntaria de una reserva aunque el viaje ya haya salido (opción A). Es distinta de cancelar el trayecto completo como conductor.
- Decisión ratificada por el equipo: al cancelar el conductor el trayecto, este pasa a cancelado sin requerir acción del viajero; pendientes y aceptadas pasan a Cancelada, se cierran los chats a escritura y se avisa a los viajeros afectados.
- Decisión ratificada por el equipo: `EventoId` será nullable en `Trayecto` desde el inicio, sin clave foránea inicial; la clave foránea y los avisos por cambios/cancelaciones de evento se añadirán cuando `Evento` (`T-05`) esté fusionado en `dev`.

## Qué va en cada archivo

### `Ya existen (no reescribir)`

- `Trayecto.cs`, `Conversacion.cs`, `ReservasDbContext.cs`, `SolicitudesEndpoints.cs`, `TrayectosEndpoints.cs`, `AvisosEndpoints.cs`, `ActualizacionesReservas.cs`, `Migrations/`.

### `Parada.cs`

- `TrayectoId`, `SolicitudId`, coordenadas del punto de recogida, orden y estado.

### `PublicacionEndpoints.cs`

- `POST /api/trayectos`: publicar tras confirmación.
- `POST /api/trayectos/{id}/cancelar`: cerrar pendientes y avisar.
- Ampliar `Trayecto` con origen aproximado, destino, sentido, `EventoId?` y si admite paradas.

### `RutasServicio.cs`

- Llamada a OpenRouteService con `HttpClient`.
- Tiempo límite y comportamiento si el servicio falla.
- Devuelve ruta aproximada y hora estimada.
- Valida los puntos contra los polígonos municipales y jurisdiccionales oficiales de la Comunidad de Madrid.

### `ParadasEndpoints.cs`

- `POST /api/trayectos/{trayectoId}/solicitudes/{solicitudId}/paradas`: el viajero titular propone una parada aproximada si su solicitud sigue activa y el trayecto admite paradas.
- `POST /api/trayectos/{trayectoId}/paradas/{paradaId}/aceptar` y `/rechazar`: solo el conductor puede resolver una propuesta activa.
- Al aceptar, OpenRouteService calcula origen, paradas aceptadas y destino antes de adquirir el bloqueo SQL. Bajo el bloqueo se revalidan el trayecto y la propuesta, se guarda la decisión y se aplica la ruta calculada; si el servicio falla, se conserva la última ruta y duración.
- `GET /api/trayectos/{trayectoId}` muestra las paradas aceptadas a quienes pueden consultar el trayecto. Las propuestas solo son visibles para el conductor y el viajero que las hizo. Las coordenadas de las paradas también se redondean a dos decimales en la respuesta.
- Tras confirmar una aceptación, `RutaActualizada` se envía al conductor y a los viajeros con reserva aceptada, siempre que sus cuentas sigan activas. El evento incluye el trayecto y el estado del cálculo; la ruta se consulta por HTTP.

### Fuente de los límites geográficos

El recurso comprimido `limites-comunidad-madrid.geojson.gz` contiene los polígonos descargados del conjunto [Divisiones Administrativas de la Comunidad de Madrid](https://idem.comunidad.madrid/catalogocartografia/srv/api/records/spacm_divisionesadmin), publicado por IDEM bajo licencia [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/deed.es). El servicio de descarga es el [WFS de Unidades Administrativas](https://idem.comunidad.madrid/geoidem/UnidadesAdministrativas/ows?service=WFS&version=2.0.0&request=GetCapabilities). La geometría oficial puede tener una incertidumbre aproximada de 40 metros en algunos tramos, según sus metadatos.

## Qué hace falta para que funcione

- Clave de OpenRouteService en secretos, solo en el servidor.
- Migración nueva (no editar la inicial).
- Pantalla `trayectos.html` y `js/mapa.js`.

## Hecho cuando

- [ ] AC-01 a AC-09 siguen pasando y AC-10 rechaza puntos exteriores, incluidos los que caen dentro de la antigua caja geográfica.
- [ ] Se puede publicar y cancelar un trayecto.
- [ ] La respuesta de la API no incluye direcciones particulares.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `feat/005-publicar-trayectos`
- `feat/005-mapa-rutas`
- `feat/005-paradas`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| Publicar | `Permite al conductor publicar un trayecto` |
| Cancelar viaje | `Cancela el trayecto y avisa a los ocupantes` |
| Rutas | `Calcula la ruta con OpenRouteService` |
| Paradas | `Gestiona las paradas acordadas` |
| Pruebas | `Prueba la publicación y cancelación de trayectos` |

## ⚠️ Ojo

- Toda operación que cambie plazas debe usar `BloquearTrayectoAsync` dentro de una transacción.
- Fusionad el PR #2 antes de tocar esta carpeta.
