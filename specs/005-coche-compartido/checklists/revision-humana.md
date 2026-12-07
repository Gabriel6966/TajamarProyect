# Revisión humana de coche compartido (005)

El revisor del diseño marca la primera sección al contrastarla con [`spec.md`](../spec.md), [`plan.md`](../plan.md) y las decisiones abiertas (`❓`). Quien revise la implementación comprobará después la segunda sección con evidencia real ejecutada en el PR hacia `dev`.

## Primera PR · Acuerdo sobre el comportamiento y decisiones abiertas

- [ ] **Decisiones `❓` resueltas.** ¿El equipo ha aprobado por escrito una opción para: (1) chat privado al aceptar o retirar, (2) cancelación de reserva en trayecto pasado, (3) estado de solicitudes aceptadas al cancelar el conductor el trayecto y (4) acoplamiento con `EventoId`?
- [ ] **AC-10 a AC-12.** ¿Quedan claros los límites geográficos (Comunidad de Madrid), los filtros de búsqueda y el ocultamiento total de direcciones particulares en API y mapa?
- [ ] **AC-13 a AC-15.** ¿Se distingue cuándo se puede proponer una parada, quién la acepta/rechaza y qué ocurre si OpenRouteService no está disponible o agota el tiempo límite?
- [ ] **AC-16 a AC-18.** ¿Están definidos el límite de longitud de mensajes, el formato de paginación del historial y la lectura segura de `access_token` en `/hubs/reservas`?
- [ ] **AC-19 y AC-20.** ¿Se refleja el uso de `js/api.js`, Leaflet/OpenStreetMap y la obligación de mantener en verde `AC-01` a `AC-09`?
- [ ] **Coordinación entre bloques.** ¿Están identificadas las dependencias con P1 (`Program.cs`/`Acceso/`), P2 (`Datos/` y migración nueva) y P3 (`js/api.js` y estilos)?

## Segunda PR · Comprobación del resultado

- Comprobar que `dotnet test --no-build` pasa íntegramente en SQL Server LocalDB (incluidas las 21 pruebas existentes de `001-reserva-plaza` y las nuevas de `005`).
- Verificar que la migración de `005` es aditiva (no modifica `InicialReservas`) y aplica tanto sobre base vacía como sobre una base con la migración inicial.
- Revisar en respuestas reales de `GET /api/trayectos`, `GET /api/trayectos/{id}` y `POST /api/trayectos` que no se exponen direcciones particulares y que el servicio rechaza datos fuera de rango o usuarios inactivos.
- Comprobar pruebas de paradas y OpenRouteService (caso exitoso y degradación por error/timeout sin romper la transacción ni mantener bloqueos prolongados).
- Verificar en `Conversaciones` el rechazo de mensajes vacíos/excesivos, el orden de paginación, `404` para terceros y la conexión SignalR con `access_token`.
- Validar manualmente `trayectos.html` y `chat.html` en navegador: atribución OpenStreetMap visible, mensajes de error legibles ante `400`/`403`/`404`/`409`, reconexión SignalR y cero errores de consola o secretos en `wwwroot/`.
