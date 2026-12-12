# Revisión humana de coche compartido (005)

El revisor del diseño marca la primera sección al contrastarla con [`spec.md`](../spec.md), [`plan.md`](../plan.md) y las decisiones ratificadas. Quien revise la implementación comprobará después la segunda sección con evidencia real ejecutada en el PR hacia `dev`.

## Primera PR · Acuerdo sobre el comportamiento y decisiones abiertas

- [ ] **Decisiones de negocio ratificadas.** Confirmar los acuerdos vigentes: (1) opción B, privado en solo lectura tras aceptar, rechazar o retirar; (2) opción A, el viajero puede cancelar su reserva incluso tras la salida; (3) al cancelar el conductor el trayecto, este pasa a cancelado sin requerir acción de los viajeros, las solicitudes pendientes y aceptadas pasan a **Cancelada**, se cierran los chats a escritura y se avisa a los viajeros afectados; (4) opción B, `EventoId` nullable sin clave foránea inicial, que se añade en una migración posterior tras fusionarse `Evento` (`T-05`) en `dev`. Revisor: confirmar este acuerdo.
- [ ] **AC-17, decisión individual.** Confirmar que cada solicitud pendiente tiene acciones **Aceptar** y **Rechazar**, que ambas afectan solo a esa solicitud y dejan su chat privado en solo lectura, y que un mensaje grupal no resuelve otras solicitudes.
- [ ] **Plazo de 24 horas.** Ratificar por separado cuándo comienza el plazo de cada solicitud y qué estado/aviso se aplica si vence sin respuesta. No confundirlo con mensajes del grupo ni con cambios/cancelaciones de eventos.
- [ ] **AC-10 a AC-12.** ¿Quedan claros los límites geográficos (Comunidad de Madrid), los filtros de búsqueda y el ocultamiento de direcciones particulares? Confirmar el redondeo público de coordenadas y geometría GeoJSON a dos decimales.
- [ ] **AC-13 a AC-15.** ¿Se distingue cuándo se puede proponer una parada, quién la acepta/rechaza y qué ocurre si OpenRouteService no está disponible o agota el tiempo límite?
- [ ] **AC-16 a AC-18.** ¿Están definidos el límite de longitud de mensajes, el formato de paginación del historial y la lectura segura de `access_token` en `/hubs/reservas`?
- [ ] **AC-19 y AC-20.** ¿Se refleja el uso de `js/api.js`, Leaflet/OpenStreetMap y la obligación de mantener en verde `AC-01` a `AC-09`?
- [ ] **Coordinación entre bloques.** ¿Están identificadas las dependencias con P1 (`Program.cs`/`Acceso/`), P2 (`Datos/` y migración nueva) y P3 (`js/api.js` y estilos)?

## Segunda PR · Comprobación del resultado

- Comprobar que `dotnet test --no-build` pasa íntegramente en SQL Server LocalDB (incluidas las 21 pruebas existentes de `001-reserva-plaza` y las nuevas de `005`).
- Verificar que la migración de `005` es aditiva (no modifica `InicialReservas`) y aplica tanto sobre base vacía como sobre una base con la migración inicial.
- Revisar en respuestas reales de `GET /api/trayectos`, `GET /api/trayectos/{id}` y `POST /api/trayectos` que no se exponen direcciones particulares, que coordenadas y geometría se redondean a dos decimales y que el servicio rechaza datos fuera de rango o usuarios inactivos.
- Comprobar pruebas de paradas y OpenRouteService (caso exitoso y degradación por error/timeout sin romper la transacción ni mantener bloqueos prolongados).
- Verificar en `Conversaciones` el rechazo de mensajes vacíos/excesivos, el orden de paginación, `404` para terceros y la conexión SignalR con `access_token`.
- Validar manualmente `trayectos.html` y `chat.html` en navegador: atribución OpenStreetMap visible, mensajes de error legibles ante `400`/`403`/`404`/`409`, reconexión SignalR y cero errores de consola o secretos en `wwwroot/`.
