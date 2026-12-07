# Especificación 005: coche compartido, rutas y chat

**Carpeta:** `specs/005-coche-compartido/` · **Responsable propuesto:** P4

> Propuesta de diseño funcional y técnico para ampliar el piloto [`001-reserva-plaza`](../001-reserva-plaza/spec.md). Los puntos marcados con ❓ requieren decisión del equipo antes de implementar la parte afectada.

## Para qué sirve

Completar el bloque de coche compartido (**P4**): publicación y cancelación de trayectos, búsqueda en mapa limitado a la Comunidad de Madrid, gestión de paradas y rutas con OpenRouteService, mejoras en conversaciones (límite, paginación y SignalR en navegador) e interfaz web (`trayectos.html`, `chat.html`, `js/mapa.js` y `js/chat.js`).

## Documentos de la carpeta

- [`spec.md`](./spec.md): alcance, criterios de aceptación (`AC-10` a `AC-20`) y decisiones abiertas (`❓`).
- [`plan.md`](./plan.md): contratos HTTP/SignalR, ampliación del modelo en SQL Server, integración con OpenRouteService y estrategia de pruebas.
- [`tasks.md`](./tasks.md): desglose secuencial de tareas (`T001` a `T007`), dependencias y evidencia esperada.
- [`checklists/revision-humana.md`](./checklists/revision-humana.md): lista de verificación para revisar el diseño y la implementación.

## Base ya existente (no reescribir)

La lógica de reservas y concurrencia de `001-reserva-plaza` ya está implementada en `dev`:

- `src/Tajamar.Web/Reservas/` (`Trayecto.cs`, `TrayectosEndpoints.cs`, `SolicitudesEndpoints.cs`, `AvisosEndpoints.cs`, `ActualizacionesReservas.cs`).
- `src/Tajamar.Web/Conversaciones/ConversacionesEndpoints.cs`.
- `src/Tajamar.Web/Datos/TajamarDbContext.cs` y migración inicial `InicialReservas`.

## Ramas sugeridas

Todas parten de `dev` y vuelven mediante PR revisado por otro compañero (según [propuesta-reparto-trabajo.md](../../docs/analisis%20funcional/propuesta-reparto-trabajo.md)):

- Diseño: `docs/005-especificacion`
- Implementación: `feat/005-publicar-trayectos`, `feat/005-paradas`, `feat/005-mapa-rutas`, `feat/005-chat`, `feat/005-mapa`

## Commits sugeridos

| Entregable | Mensaje |
|---|---|
| Spec | `Define la especificación 005 de coche compartido` |
| Plan | `Documenta el plan técnico 005` |
| Tareas y revisión | `Desglosa las tareas y revisión de 005` |
