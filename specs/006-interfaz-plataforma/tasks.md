# Tareas: Interfaz y flujos de la plataforma Tajamar

> Regido por: [la constitución del equipo](../../.specify/memory/constitution.md)
> **Prerrequisitos**: aprobación humana de [spec.md](./spec.md), [plan.md](./plan.md) y esta lista.

El estado de cada tarea se marca únicamente con evidencia real. La trazabilidad completa está en `plan.md` y en `checkpoints/`.

## Fase 1: Base

- [ ] T001 [Plan:1.1] Revisar y completar los requisitos de dominio 003/004 y alinear las decisiones de 005 con 006 antes de migraciones o APIs; someter los cambios a revisión humana. No ampliar los ciclos de vida excluidos en `specs/003-eventos-calendario/` y `specs/004-hackatones-equipos/`.
- [x] T002 [P] [Plan:1.2] Habilitar contenido estático en `src/Tajamar.Web/Program.cs`, importar las once exportaciones desde `src/Tajamar.Web/Vista/stitch_plataforma_web_tajacar/` a `src/Tajamar.Web/wwwroot/`, corregir enlaces y dejar estilos/recursos locales sin credenciales, roles simulados ni acciones ficticias.

  **Evidencia ejecutada (2026-12-11).** `UseDefaultFiles()` y `UseStaticFiles()` habilitados en `Program.cs`. Creada la hoja local `wwwroot/css/stitch.css` (sin `cdn.tailwindcss.com` ni fuentes externas), importadas las 9 vistas Stitch restantes (`login.html`, `index.html`, `calendario.html`, `agenda.html`, `evento.html`, `hackaton.html`, `publicar-trayecto.html`, `detalle-trayecto.html`, `admin.html`) retirando barras demo, credenciales precargadas y scripts ficticios, y enlazadas con `trayectos.html` y `chat.html` de `005` (11 HTMLs totales, **0 enlaces internos rotos**). `dotnet build Tajamar.slnx --no-restore --disable-build-servers -m:1` pasó con **0 errores y 0 advertencias**.

## Fase 2: Historia 1 — Acceso y navegación (P1)

- [x] T003 [US1] [Plan:2.1] Implementar inicio/cierre de sesión de Development, políticas de usuario activo y cliente API en `src/Tajamar.Web/Acceso/`, `src/Tajamar.Web/Program.cs`, `src/Tajamar.Web/wwwroot/login.html` y `src/Tajamar.Web/wwwroot/js/api.js`; cubrir sesiones válidas, inválidas e inactivas en `tests/Tajamar.IntegrationTests/AccesoTests.cs`.

  **Evidencia ejecutada (2026-12-11).** Añadida validación de `UsuarioId > 0` y consulta autenticada `GET /api/acceso/sesion` en `AccesoDesarrollo.cs` y `Program.cs` (solo en `Development`); conectados `login.html`, `js/login.js` y `js/api.js` (`consultarSesionActual`) sin contraseñas demo. `dotnet build Tajamar.slnx --no-restore --disable-build-servers -m:1` pasó con **0 errores y 0 advertencias**, y `dotnet test Tajamar.slnx --no-build --disable-build-servers --logger "console;verbosity=minimal"` pasó **58/58** (`7` pruebas nuevas en `AccesoTests.cs` + `51` previas) contra SQL Server Developer (`.\DEVELOPER` mediante `TAJAMAR_TEST_SQLSERVER`).

## Fase 3: Historia 2 — Eventos (P1)

- [ ] T004 [US2] [Plan:3.1] Añadir modelo, configuración EF, migración aditiva, endpoints de publicación/consulta/asistencia y pruebas SQL Server en `src/Tajamar.Web/Eventos/`, `src/Tajamar.Web/Datos/`, `src/Tajamar.Web/Program.cs` y `tests/Tajamar.IntegrationTests/EventosTests.cs`.
- [ ] T005 [US2] [Plan:3.2] Conectar calendario, ficha, publicación, asistencia y vistas mensual/semanal/diaria/agenda en `src/Tajamar.Web/wwwroot/calendario.html`, `evento.html`, `agenda.html` y `js/`; comprobar persistencia y estados de carga/vacío/error.

## Fase 4: Historia 3 — Hackatones y equipos (P2)

- [ ] T006 [US3] [Plan:4.1] Añadir modelos, restricciones SQL, endpoints y pruebas de hackatones/equipos en `src/Tajamar.Web/Hackatones/`, `src/Tajamar.Web/Datos/`, `src/Tajamar.Web/Program.cs` y `tests/Tajamar.IntegrationTests/HackatonesTests.cs`; conectar `src/Tajamar.Web/wwwroot/hackaton.html` y garantizar la unicidad de pertenencia y capacidad concurrente.

## Fase 5: Historia 4 — Coche compartido (P1)

- [ ] T007 [US4] [Plan:5.1] Completar publicación, cancelación, filtros, privacidad geográfica, paradas y cálculo de rutas en `src/Tajamar.Web/Reservas/`, `src/Tajamar.Web/Datos/`, `src/Tajamar.Web/Program.cs`; añadir la FK opcional a Evento después de la migración de 003; conectar `trayectos.html`, `publicar-trayecto.html`, `detalle-trayecto.html` y `js/mapa.js`; validar con `TrayectosSqlServerTests.cs` y `RutasServicioTests.cs`.
- [ ] T008 [US4] [Plan:5.2] Completar permisos de privados/grupos, paginación, SignalR y vencimiento idempotente de 24 horas por solicitud; actualizar `src/Tajamar.Web/Reservas/`, `src/Tajamar.Web/Conversaciones/`, `src/Tajamar.Web/Program.cs` y `src/Tajamar.Web/wwwroot/chat.html`/`js/chat.js`; ampliar pruebas de solicitudes y `ConversacionesTests.cs`. Mantener verde AC-01 a AC-09.

## Fase 6: Historia 5 — Denuncias (P2)

- [ ] T009 [US5] [Plan:6.1] Implementar creación y revisión de denuncias con permiso administrativo de servidor en `src/Tajamar.Web/Moderacion/`, `src/Tajamar.Web/Datos/`, `src/Tajamar.Web/Program.cs` y `tests/Tajamar.IntegrationTests/ModeracionTests.cs`; conectar `src/Tajamar.Web/wwwroot/admin.html` sin añadir gestión de usuarios o eventos.

## Fase 7: Integración y entrega

- [ ] T010 [Plan:7.1] Conectar consultas agregadas de inicio y Mi agenda en `src/Tajamar.Web/Eventos/`, `src/Tajamar.Web/Hackatones/`, `src/Tajamar.Web/Reservas/` y `src/Tajamar.Web/wwwroot/index.html`/`agenda.html`, devolviendo solo datos autorizados y persistidos.
- [ ] T011 [Plan:8.1] Ejecutar pruebas de integración contra SQL Server, compilar y validar los once recorridos, accesibilidad, privacidad, responsive y enlaces; completar la segunda sección de [checklists/revision-humana.md](./checklists/revision-humana.md) con resultados ejecutados y preparar el PR hacia `dev`.

## Dependencias

| Tarea | Depende de | Motivo |
|---|---|---|
| T001 | Aprobación de spec/plan/tareas | Los documentos 003/004 son marcadores de posición y sus detalles deben acordarse antes de crear APIs/migraciones. |
| T002 | Aprobación de spec/plan/tareas | Importa la UI, pero no implementa lógica de dominio. Puede avanzar en paralelo con T001. |
| T003 | T002 | Conecta la pantalla de acceso y el cliente API importados. |
| T004 | T001 | Requiere los contratos aprobados de Eventos. |
| T005 | T002, T004 | Necesita páginas importadas y endpoints persistidos. |
| T006 | T001, T002, T004 | Hackatones dependen del evento relacionado y de las pantallas importadas. |
| T007 | T001, T002, T004 | Movilidad enlaza a eventos y consume sus identificadores. |
| T008 | T007 | Completa el ciclo de reservas/chats sobre el modelo de movilidad. |
| T009 | T001, T002, T003 | Requiere autorización y el alcance aprobado de Moderación. |
| T010 | T005, T006, T008 | Agrega actividad disponible de los dominios completados. |
| T011 | T003-T010 | La validación integral depende de los recorridos implementados. |

## Estado del relevo

- Estado inicial: ninguna tarea de implementación comenzada.
- Especificación base: aprobada para planificar; revisión humana del plan/tareas pendiente.
- Decisiones de movilidad: documentadas en `research.md` y `specs/005-coche-compartido/spec.md`; revisión humana del diseño pendiente.
- Pruebas ejecutadas en esta etapa: ninguna; no se ha modificado la aplicación ni se han implementado APIs.
