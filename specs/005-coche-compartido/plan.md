# Plan técnico de coche compartido, rutas y chat

Este plan traduce los criterios `AC-10` a `AC-20` de la [especificación](./spec.md) sobre la base ya fusionada de `001-reserva-plaza` en `dev`. Mantiene intactas todas las garantías de `AC-01` a `AC-09` y sigue el reparto del bloque **P4** definido en [propuesta-reparto-trabajo.md](../../docs/analisis%20funcional/propuesta-reparto-trabajo.md) y [estructura.md](../../docs/estructura.md).

## Alcance y estructura

El módulo sigue viviendo en el monolito modular ASP.NET Core (.NET 10) con `TajamarDbContext` sobre SQL Server y SignalR (`/hubs/reservas`):

- `src/Tajamar.Web/Reservas/`
  - Ampliar `Trayecto.cs` (origen/destino aproximado, sentido, `EventoId?`, `AdmiteParadas`, ruta aproximada/duración estimada y marca de cancelación).
  - `PublicacionEndpoints.cs`: `POST /api/trayectos` y `POST /api/trayectos/{trayectoId:int}/cancelar`.
  - Ampliar `TrayectosEndpoints.cs`: filtros de búsqueda (evento/Tajamar, sentido y fecha) y validación territorial contra los polígonos oficiales de la Comunidad de Madrid; devolver solo datos aproximados y paradas aceptadas.
  - `Parada.cs` y endpoints de paradas: propuesta del viajero y aceptación/rechazo por el conductor con recálculo de ruta.
  - `RutasServicio.cs` ya valida con los polígonos oficiales de la Comunidad de Madrid y llama a OpenRouteService con tiempo límite y degradación controlada.
  - Ampliar `ActualizacionesReservas.cs` para emitir eventos de cancelación de trayecto y actualización de ruta tras confirmar en SQL Server.
- `src/Tajamar.Web/Conversaciones/`
  - Ampliar `ConversacionesEndpoints.cs` con límite máximo de caracteres en mensajes y paginación determinista del historial.
  - Aplicar en `SolicitudesEndpoints.cs` y `ConversacionesEndpoints.cs` la regla por solicitud: **Aceptar**, **Rechazar** o **Retirar** cierra la escritura de ese chat privado, sin afectar a otras solicitudes (`AC-17`). En T006, mostrar **Aceptar** y **Rechazar** junto a cada solicitud pendiente.
- `src/Tajamar.Web/Acceso/` y `Program.cs` (coordinado con **P1**):
  - Lectura de `access_token` por query string en las peticiones al hub `/hubs/reservas` para conexiones WebSocket del navegador.
  - Servir estáticos (`UseDefaultFiles` / `UseStaticFiles`) para `wwwroot/`.
- `src/Tajamar.Web/wwwroot/`:
  - `trayectos.html` + `js/mapa.js` (Leaflet + OpenStreetMap, filtros, rutas y gestión de viajes/solicitudes/paradas).
  - `chat.html` + `js/chat.js` (cliente SignalR con reconexión y recarga por HTTP).
  - Todas las llamadas HTTP pasan por `js/api.js` (responsabilidad de **P3**).
- `tests/Tajamar.IntegrationTests/`:
  - Nuevas suites para publicación/cancelación, filtros/privacidad, paradas/rutas (con doble/stub HTTP para OpenRouteService) y chat (límite, paginación y `access_token` en SignalR), ejecutadas junto a las 21 pruebas existentes de `001`.

## Contratos HTTP y tiempo real

### Trayectos y publicación

| Operación | Método y ruta | Actor autorizado | Comportamiento y respuesta |
|---|---|---|---|
| Publicar trayecto | `POST /api/trayectos` | Usuario activo | Valida plazas (`>= 1`), fecha futura, sentido (`Ida`, `Vuelta`, `IdaYVuelta`), `EventoId?` y coordenadas dentro de la Comunidad de Madrid. Calcula ruta inicial aproximada si hay servicio disponible y devuelve `201 Created` sin direcciones particulares. |
| Cancelar trayecto | `POST /api/trayectos/{trayectoId:int}/cancelar` | Conductor del trayecto | Toma `BloquearTrayectoAsync` en transacción. Marca el trayecto como no publicado/cancelado, pasa las solicitudes pendientes y aceptadas a **Cancelada** sin requerir acción del viajero, cierra la escritura de los privados y del grupo, persiste un aviso por cada viajero afectado y emite por SignalR tras `Commit`, según el acuerdo vigente. |
| Cancelar reserva | `POST /api/trayectos/{trayectoId:int}/solicitudes/{solicitudId:int}/cancelar` | Viajero titular de la reserva | Pasa la solicitud aceptada a **Cancelada**, libera la plaza y retira al viajero del grupo. Se permite aunque `Salida <= ahora`, según la opción A seleccionada por P4; cancelar una reserva no es lo mismo que cancelar el trayecto completo. |
| Buscar trayectos | `GET /api/trayectos` | Usuario activo | Acepta filtros opcionales (`eventoId`, `soloTajamar`, `sentido`, `fecha`, `minLat`, `maxLat`, `minLon`, `maxLon`). Devuelve solo publicados, no cancelados, futuros y con `PlazasLibres > 0`, con origen/ruta aproximada. |
| Consultar trayecto | `GET /api/trayectos/{trayectoId:int}` | Usuario activo (si público) o participante | Devuelve detalle del trayecto, ruta aproximada y paradas visibles según relación del usuario (paradas aceptadas para todos los autorizados; propuestas solo para conductor y su solicitante). |

### Paradas acordadas

| Operación | Método y ruta | Actor autorizado | Comportamiento y respuesta |
|---|---|---|---|
| Proponer parada | `POST /api/trayectos/{trayectoId:int}/solicitudes/{solicitudId:int}/paradas` | Solicitante con solicitud **Pendiente** o **Aceptada** | Verifica que `trayecto.AdmiteParadas == true` y coordenadas en la Comunidad de Madrid. Registra `Parada` en estado `Propuesta`. Devuelve `409` si el trayecto no admite paradas o la solicitud no está activa. |
| Aceptar parada | `POST /api/trayectos/{trayectoId:int}/paradas/{paradaId:int}/aceptar` | Conductor del trayecto | Toma `BloquearTrayectoAsync` en transacción, marca `Parada` como `Aceptada` (valida estado `Propuesta`), recalcula ruta aproximada y hora estimada con `RutasServicio`, guarda y notifica `RutaActualizada` por SignalR tras confirmar. |
| Rechazar parada | `POST /api/trayectos/{trayectoId:int}/paradas/{paradaId:int}/rechazar` | Conductor del trayecto | Toma `BloquearTrayectoAsync` en transacción, marca `Parada` como `Rechazada` sin recalcular ruta ni avisar a ocupantes. |

### Conversaciones y SignalR

| Operación | Método / Evento | Regla clave |
|---|---|---|
| Historial paginado | `GET /api/conversaciones/{conversacionId:int}?antesDeId={id}&limite={n}` | Mantiene `404` para no participantes. Si no se indican parámetros, aplica un límite por defecto de 50 y devuelve `Mensajes` ordenados ascendentemente, más `HayMasAnteriores` / `SiguienteCursorId`. |
| Enviar mensaje | `POST /api/conversaciones/{conversacionId:int}/mensajes` | Rechaza texto vacío o superior al máximo configurado (ej. 1000 caracteres tras `Trim()`) con `400 Bad Request`. Mantiene el bloqueo `BloquearTrayectoAsync` y comprobación de `EscrituraCerrada`. |
| Privado tras aceptar o retirar | `GET` / `POST /api/conversaciones/{conversacionId:int}/mensajes` | Opción B ratificada por el equipo: los dos participantes conservan lectura del historial, pero no pueden escribir tras aceptar o retirar; después de aceptar, el grupo es el canal activo. |
| WebSocket SignalR | `/hubs/reservas?access_token=...` | El esquema de autenticación lee `access_token` de la query cuando la ruta empieza por `/hubs/reservas`, validando usuario activo antes de aceptar la conexión. |
| Nuevos eventos Hub | `RutaActualizada`, `TrayectoCancelado` | Se emiten solo tras `Commit` únicamente a los usuarios autorizados y activos (conductor, ocupantes y solicitantes afectados según el evento). |

## Modelo de datos en SQL Server (nueva migración)

**Regla de equipo:** No modificar la migración inicial `20261201162828_InicialReservas`. Toda ampliación se añade mediante configuraciones en `src/Tajamar.Web/Datos/Configuraciones/` y una migración EF Core nueva (coordinada con **P2**, dueño de `Datos/`).

- **Ampliación de `Trayecto`:**
  - `Sentido` (`byte` enum: `Ida`, `Vuelta`, `IdaYVuelta`).
  - `EventoId` (`int?` opcional; `null` indica destino Tajamar). Se incorpora como columna nullable sin clave foránea en la migración inicial de 005; añadir la clave foránea y los avisos por cambios/cancelaciones de evento en una migración posterior, una vez que `Evento` (`T-05`) esté fusionado en `dev`.
  - El comportamiento de respuesta del conductor ante cambios o cancelaciones del evento queda fuera de esta entrega y requiere definición propia; no debe confundirse con el plazo individual de una solicitud de reserva.
  - `AdmiteParadas` (`bool`).
  - `Cancelado` (`bool`, por defecto `false`).
  - `OrigenZona` (`nvarchar(120)?`): etiqueta pública aproximada (ej. municipio/barrio), nunca dirección exacta; nullable para no inventar datos en trayectos heredados.
  - `OrigenLatitud`, `OrigenLongitud`, `DestinoLatitud`, `DestinoLongitud` (`decimal(9,6)?`): coordenadas aproximadas acotadas a la Comunidad de Madrid; nullable para conservar trayectos existentes sin coordenadas.
  - `RutaGeoJson` (`nvarchar(max)?`) y `DuracionEstimadaMinutos` (`int?`) para mostrar la ruta aproximada sin consultar OpenRouteService en cada lectura.
  - La base de datos conserva la precisión recibida para validación y cálculo; las respuestas públicas redondean las coordenadas de marcadores a dos decimales (aprox. 1 km) y recortan los primeros y últimos 500 m del GeoJSON manteniendo precisión de calle (5 decimales) en el tramo central.
  - Los trayectos existentes reciben `Sentido = Ida`, `AdmiteParadas = false` y `Cancelado = false`; los datos geográficos ausentes permanecen `null`.
- **Nueva entidad `Parada` (`src/Tajamar.Web/Reservas/Parada.cs`):**
  - `Id` (`int IDENTITY`), `TrayectoId` (`int`), `SolicitudId` (`int`), `Latitud` (`decimal(9,6)`), `Longitud` (`decimal(9,6)`), `ZonaAproximada` (`nvarchar(120)`), `Orden` (`int?`), `Estado` (`byte` enum: `Propuesta`, `Aceptada`, `Rechazada`), `CreadaEn` (`DateTimeOffset`).
  - Índice por `(TrayectoId, Estado)` y restricción para evitar múltiples paradas propuestas simultáneas por la misma solicitud si así se acuerda, evitando cascadas múltiples en SQL Server.

## Integración con OpenRouteService (`RutasServicio.cs`)

1. **Secretos y configuración:** La API key se lee únicamente en servidor desde configuración/User Secrets (`OpenRouteService:ApiKey`), nunca en `wwwroot/` ni en el repositorio.
2. **Validación geográfica:** Antes de llamar a OpenRouteService, el servidor comprueba que origen, destino y paradas están dentro de los polígonos administrativos oficiales de la Comunidad de Madrid. `RutasServicio.cs` y el recurso geográfico ya están en `dev` tras el PR #6.
3. **Resiliencia y timeouts:** `HttpClient` configurado con timeout breve (ej. 5 segundos). Si OpenRouteService no está configurado en local o devuelve error/timeout, el recálculo degrada de forma controlada: la aceptación del trayecto o de la parada **no falla** por indisponibilidad del proveedor externo; se conserva la última ruta conocida o se marca `DuracionEstimadaMinutos = null` dejando traza en log.
4. **Orden de cálculo:** El cálculo HTTP externo no debe mantener abierta una transacción ni el bloqueo `UPDLOCK` de SQL Server más tiempo del necesario; si se calcula al aceptar una parada, se valida primero la transición o se aplica actualización optimista/corta sin bloquear reservas concurrentes prolongadamente.

## Estrategia de pruebas y verificación

- **Regresión `001`:** Mantener en verde las 21 pruebas existentes (`AC-01` a `AC-09`) en SQL Server LocalDB tras cada migración.
- **Pruebas de integración `005` en `tests/Tajamar.IntegrationTests/`:**
  - Publicación válida e inválida (plazas, fecha, fuera de Madrid, usuario inactivo) y comprobación de que ninguna respuesta filtra direcciones particulares.
  - Cancelación de trayecto por conductor vs. tercero, cierre de pendientes/aceptadas, avisos persistidos y eventos SignalR.
  - Propuesta, aceptación y rechazo de paradas, verificando permisos, bloqueo cuando `AdmiteParadas = false`, y recálculo con un `HttpMessageHandler` simulado (éxito y timeout de OpenRouteService).
  - Límites de mensaje y paginación en `ConversacionesEndpoints` y conexión SignalR con `access_token` en query string.
- **Progreso en `dev`:** el PR #5 implementó el límite de mensaje y la paginación. El PR #6 incorporó `RutasServicio` y la validación con los polígonos oficiales. Ambos siguen necesitando la evidencia de integración indicada en T003/T004 cuando se conecten a los flujos completos.
- **Verificación de interfaz:** Recorrido manual documentado en `trayectos.html` y `chat.html` comprobando cero errores de consola, atribución de OpenStreetMap, reconexión SignalR y mensajes de error legibles.
