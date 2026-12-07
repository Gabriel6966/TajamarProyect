# Tareas de implementación de coche compartido (005)

Estas tareas continúan el bloque **P4** sobre `dev`, partiendo del diseño de [`spec.md`](./spec.md) y [`plan.md`](./plan.md). Cada bloque puede entregarse en su rama desde `dev` (`feat/005-*`) mediante PR revisado por otro compañero, manteniendo en verde `AC-01` a `AC-09` en todo momento. Marca cada tarea solo cuando puedas aportar la evidencia real ejecutada.

| Tarea | Criterios | Rama sugerida | Depende de |
|---|---|---|---|
| T001. Ampliar modelo y migración EF Core | Base de AC-10 a AC-20 | `feat/005-publicar-trayectos` | Diseño 005 aprobado + coordinación `Datos/` (P2) |
| T002. Publicar, filtrar y cancelar trayectos | AC-10, AC-11, AC-12, AC-20 | `feat/005-publicar-trayectos` | T001 |
| T003. Paradas y cálculo de rutas (ORS) | AC-13, AC-14, AC-15, AC-20 | `feat/005-paradas` / `feat/005-mapa-rutas` | T002 |
| T004. Mejoras de conversaciones y acuerdos de privados | AC-16, AC-17, AC-20 | `feat/005-chat` | Decisiones `❓` aprobadas + T001 |
| T005. Token SignalR para navegador y eventos nuevos | AC-18, AC-20 | `feat/005-chat` | T003, T004 + coordinación `Program.cs` (P1) |
| T006. Pantallas `trayectos.html` y `chat.html` (`mapa.js`, `chat.js`) | AC-18, AC-19 | `feat/005-mapa` / `feat/005-chat` | T002, T003, T005 + `api.js` (P3) |
| T007. Verificación integral y entrega final | AC-01 a AC-20 | PR hacia `dev` | T006 |

- [ ] T001 **Ampliar el modelo y generar la nueva migración.** Añadir a `Trayecto` los campos de sentido, `EventoId?`, `AdmiteParadas`, `Cancelado`, zona aproximada, coordenadas y ruta/duración estimada. Crear la entidad `Parada` y su configuración EF en `src/Tajamar.Web/Datos/Configuraciones/`. Generar una nueva migración sin modificar `InicialReservas` (avisando antes a P2). Verificar que la migración aplica sobre una base vacía y sobre una base con `InicialReservas`, y que `dotnet test` (21 de 21 de `001`) sigue pasando.

- [ ] T002 **Implementar publicación, cancelación y búsqueda con filtros.** Crear `PublicacionEndpoints.cs` (`POST /api/trayectos` y `POST /api/trayectos/{id}/cancelar`) y ampliar `TrayectosEndpoints.cs`. Validar usuario activo, fechas futuras, plazas válidas y límites geográficos de la Comunidad de Madrid. Garantizar que las respuestas nunca incluyan direcciones particulares. Usar `BloquearTrayectoAsync` al cancelar, cerrar pendientes (y resolver aceptadas según el acuerdo `❓`), persistir avisos y emitir notificación SignalR tras confirmar. Cubrir AC-10, AC-11 y AC-12 con pruebas de integración en SQL Server.

- [ ] T003 **Implementar paradas acordadas y `RutasServicio`.** Añadir endpoints para proponer parada sobre una solicitud activa (si `AdmiteParadas = true`) y para que el conductor la acepte o rechace. Implementar `RutasServicio.cs` con `HttpClient`, clave de OpenRouteService leída solo en servidor, timeout breve y degradación controlada si falla. Al aceptar una parada, recalcular ruta/hora estimada y notificar a los ocupantes (`RutaActualizada`) tras confirmar. Probar AC-13, AC-14 y AC-15 en SQL Server usando un handler HTTP simulado para OpenRouteService.

- [ ] T004 **Aplicar límites, paginación y reglas de privados en `Conversaciones/`.** Añadir validación de longitud máxima de mensaje y paginación determinista por cursor (`antesDeId`, `limite`) en `ConversacionesEndpoints.cs`, conservando `404` para terceros. Implementar también la decisión aprobada (`❓`) para el estado del chat privado tras **Aceptar** o **Retirar**, y la restricción o permiso acordado sobre cancelar reservas en trayectos pasados. Cubrir AC-16 y AC-17 con pruebas de integración.

- [ ] T005 **Configurar `access_token` en `/hubs/reservas` y emitir eventos nuevos.** Permitir la lectura del token en query string para las conexiones WebSocket hacia `/hubs/reservas` (coordinado con P1 en `Acceso/` y `Program.cs`) validando siempre usuario activo. Verificar con una conexión SignalR real que un cliente autenticado por query recibe `MensajePublicado`, `RutaActualizada` y `TrayectoCancelado` únicamente cuando está autorizado, y que un usuario inactivo o no participante no recibe eventos.

- [ ] T006 **Implementar la interfaz web de mapa y chat.** Construir `trayectos.html` + `js/mapa.js` (Leaflet + OpenStreetMap con atribución, filtros, publicación/cancelación, solicitud de plaza y gestión de paradas) y `chat.html` + `js/chat.js` (historial paginado, envío con límite visible, cliente SignalR con reconexión y recarga por HTTP), pasando todas las peticiones por `js/api.js` (P3) y usando `textContent` para datos de usuario. Documentar comprobación visual sin errores de consola y manejo legible de errores HTTP.

- [ ] T007 **Verificar el conjunto completo y entregar.** Ejecutar la suite completa en SQL Server LocalDB comprobando que pasan tanto `AC-01` a `AC-09` como todas las pruebas nuevas (`AC-10` a `AC-20`), validar la configuración de secretos fuera del repositorio y completar la segunda sección de [`checklists/revision-humana.md`](./checklists/revision-humana.md) en el PR correspondiente hacia `dev`.

```powershell
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```
