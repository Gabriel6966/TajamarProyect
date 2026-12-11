# Implementation Plan: Interfaz y flujos de la plataforma Tajamar

**Date**: 2026-12-10 | **Spec**: [spec.md](./spec.md)

## Summary

Integrar las once pantallas Stitch como una interfaz web navegable y conectarlas a operaciones persistidas y autorizadas en el servidor. Se reutilizarán ASP.NET Core, EF Core, SQL Server y las rutas de reservas/conversaciones existentes; se completarán los dominios de acceso, eventos, hackatones, movilidad y denuncias. Cada decisión de reserva y su plazo se tratarán de forma individual. No se programarán APIs nuevas hasta la aprobación humana de este plan y de los detalles de dominio que faltan.

## Technical Context

- **Language/Version**: C# / .NET 10; HTML, CSS y JavaScript del navegador.
- **Primary Dependencies**: ASP.NET Core Minimal APIs, EF Core SQL Server 10.0.15, SignalR y xUnit existentes. Leaflet/OpenStreetMap y OpenRouteService se usarán para movilidad según `specs/005`; no se añaden paquetes hasta que el plan sea aprobado.
- **Storage**: SQL Server mediante `TajamarDbContext`; tablas existentes del piloto y nuevas tablas para eventos/asistencias, hackatones/equipos y denuncias. Mantener migraciones aditivas y no reescribir la migración inicial de reservas.
- **Testing**: `tests/Tajamar.IntegrationTests/` con bases temporales SQL Server (`TAJAMAR_TEST_SQLSERVER` o LocalDB en Windows); pruebas de integración por recorrido y verificación de interfaz en navegador.
- **Target Platform**: Aplicación web ASP.NET Core con páginas estáticas en `src/Tajamar.Web/wwwroot/`, API y hub SignalR.
- **Performance Goals**: La especificación no fija latencias; las listas deben usar consultas acotadas y devolver estados confirmados, sin bloquear la interfaz mientras se procesa una operación.
- **Constraints**: Inicio de sesión de desarrollo únicamente en `Development`; permisos comprobados en servidor y nunca por controles de rol del navegador. No incluir secretos ni datos falsos como resultados de éxito. Mantener privacidad geográfica y de conversaciones, las garantías transaccionales de 001 y el plazo individual de 24 horas. Revisar y aprobar los contratos pendientes de 003/004 antes de crear sus migraciones. Administración limitada a denuncias.

## Constitution Check

| Principio | Resultado | Aplicación en el plan |
|---|---|---|
| Reglas de negocio revisables | Cumple | Las decisiones de 005 quedan registradas y las reglas de eventos/hackatones no aprobadas se excluyen. |
| Ramas y revisión humana | Cumple con gate pendiente | La rama parte de `dev`; no se implementa antes de aprobar el plan y el PR vuelve a `dev` con revisión de otra persona. |
| Relevo documentado | Cumple | `research.md`, `tasks.md`, los checkpoints y la lista de revisión registran decisiones, estado y trazabilidad. |
| Datos y permisos verificables | Cumple | El servidor deriva al actor de la sesión, verifica permisos por operación y SQL Server protege concurrencia e integridad. Las pruebas usan SQL Server. |

**Gate**: el plan y las listas de revisión deben aprobarse antes de iniciar T001. T001 completa únicamente los detalles de especificación aprobados; no autoriza a implementar APIs por adelantado.

## Applied Guidelines

- No se identificó una guía de migración de framework aplicable. La tarea amplía una aplicación ASP.NET Core existente y sigue la arquitectura y convenciones registradas en [docs/architecture.md](../../docs/architecture.md).

## Implementation Steps

### Phase 1: Foundation

#### Step 1.1: Alinear especificaciones de dominio
- **Requirements**: REQ-005, REQ-006, REQ-007, REQ-008, REQ-009, REQ-010, REQ-011, REQ-016
- **Design inputs**: [spec.md](./spec.md), [research.md](./research.md), `specs/003-eventos-calendario/`, `specs/004-hackatones-equipos/`, `specs/005-coche-compartido/`
- **Description**: Completar y someter a revisión los requisitos de dominio 003/004 que hoy son marcadores de posición; confirmar contratos de datos/API y mantener alineadas las decisiones de reservas de 005. No ampliar el ciclo de vida de eventos/hackatones ni comenzar APIs o migraciones antes de esa revisión.
- [ ] T001 [Plan:1.1] Revisar y completar los requisitos de dominio 003/004 y alinear las decisiones de 005 con 006 antes de migraciones o APIs; someter los cambios a revisión humana.

#### Step 1.2: Importar las once pantallas y habilitar contenido estático
- **Requirements**: REQ-001, REQ-013, REQ-014
- **Design inputs**: Mapa de pantallas de [spec.md](./spec.md) y exportaciones originales en `src/Tajamar.Web/Vista/stitch_plataforma_web_tajacar/`
- **Description**: Servir `wwwroot` desde ASP.NET Core, trasladar las once vistas a las rutas aprobadas, enlazar la navegación y adaptar estilos/recursos para funcionamiento local. Retirar credenciales, roles simulados, acciones ficticias y dependencias CDN de ejecución; usar recursos locales o fallbacks revisados.
- [ ] T002 [P] [Plan:1.2] Habilitar contenido estático en `src/Tajamar.Web/Program.cs` e importar las once exportaciones Stitch a `src/Tajamar.Web/wwwroot/`, corrigiendo enlaces y retirando credenciales, roles simulados y acciones ficticias.

### Phase 2: User Story 1 — Iniciar sesión y navegar (Priority: P1)

#### Step 2.1: Conectar identidad de desarrollo y cliente API
- **Requirements**: REQ-002, REQ-013
- **Design inputs**: Acceso de desarrollo actual en `src/Tajamar.Web/Acceso/` y la política del servidor
- **Description**: Implementar el inicio/cierre de sesión solo para `Development`, proteger operaciones con usuario activo y conectar `login.html`/`js/api.js` con la sesión. La autorización y el rol administrativo se derivan en el servidor; producción no expone el mecanismo de prueba.
- [ ] T003 [US1] [Plan:2.1] Implementar inicio/cierre de sesión Development y conectar `login.html`/`js/api.js`, con pruebas de usuario válido, inválido e inactivo en `tests/Tajamar.IntegrationTests/AccesoTests.cs`.

### Phase 3: User Story 2 — Descubrir y gestionar eventos (Priority: P1)

#### Step 3.1: Persistir eventos y asistencias
- **Requirements**: REQ-005, REQ-006, REQ-012, REQ-016
- **Design inputs**: Contratos aprobados de `specs/003-eventos-calendario/` y contexto EF Core compartido
- **Description**: Añadir entidades, configuraciones, migración, consultas y endpoints de eventos/asistencia. La advertencia de posible duplicado no debe afirmar que se guardó ni rechazarlo silenciosamente; persistir asistencia y aplicar permisos de usuario activo.
- [ ] T004 [US2] [Plan:3.1] Añadir modelo, configuración EF, migración aditiva, endpoints y pruebas SQL Server de eventos/asistencia en `src/Tajamar.Web/Eventos/`, `src/Tajamar.Web/Datos/` y `tests/Tajamar.IntegrationTests/EventosTests.cs`.

#### Step 3.2: Conectar calendario, ficha y publicación de eventos
- **Requirements**: REQ-003, REQ-004, REQ-005, REQ-006, REQ-012, REQ-013, REQ-014
- **Design inputs**: Contratos de 003 y pantallas Stitch `calendario.html`, `evento.html`
- **Description**: Implementar vistas mensual, semanal, diaria y de agenda; conectar listado, ficha, publicación y asistencia con la API. Añadir carga, vacío, error y confirmación desde la respuesta persistida.
- [ ] T005 [US2] [Plan:3.2] Conectar calendario, ficha, publicación y asistencia en `src/Tajamar.Web/wwwroot/calendario.html`, `evento.html`, `agenda.html` y `js/`, con estados de carga/vacío/error.

### Phase 4: User Story 3 — Encontrar hackatones y formar equipos (Priority: P2)

#### Step 4.1: Persistir hackatones, equipos y pertenencias
- **Requirements**: REQ-007, REQ-008, REQ-012, REQ-013, REQ-016
- **Design inputs**: Contratos aprobados de `specs/004-hackatones-equipos/` y relación con Evento
- **Description**: Añadir entidades, restricciones SQL, migración, endpoints y pantalla de hackatones/equipos. Garantizar un equipo por usuario y hackatón, además de la capacidad ante operaciones concurrentes; mostrar resultados, galería y enlaces disponibles sin inventar estados o registros.
- [ ] T006 [US3] [Plan:4.1] Implementar persistencia, restricciones, endpoints y pruebas de hackatones/equipos en `src/Tajamar.Web/Hackatones/`, `src/Tajamar.Web/Datos/` y `tests/Tajamar.IntegrationTests/HackatonesTests.cs`; conectar `wwwroot/hackaton.html`.

### Phase 5: User Story 4 — Publicar y utilizar un trayecto compartido (Priority: P1)

#### Step 5.1: Completar publicación, búsqueda, mapa y rutas
- **Requirements**: REQ-009, REQ-012, REQ-015
- **Design inputs**: Decisiones de [research.md](./research.md), `specs/001-reserva-plaza/`, `specs/005-coche-compartido/`
- **Description**: Ampliar el modelo y migración de movilidad; completar publicación, cancelación, filtros, privacidad geográfica, paradas y cálculo de rutas con degradación controlada del proveedor externo. Conectar `trayectos.html`, `publicar-trayecto.html`, `detalle-trayecto.html` y `js/mapa.js` sin exponer direcciones particulares. La FK `EventoId` se añade después de crear Evento.
- [ ] T007 [US4] [Plan:5.1] Completar publicación, búsqueda, mapa, paradas y rutas en `src/Tajamar.Web/Reservas/`, `src/Tajamar.Web/Datos/` y `wwwroot/js/mapa.js`; validar SQL Server, privacidad y degradación del servicio externo.

#### Step 5.2: Asegurar decisiones, vencimiento individual, chat y tiempo real
- **Requirements**: REQ-009, REQ-010, REQ-012, REQ-015
- **Design inputs**: AC-01 a AC-20 de 001/005 y decisiones confirmadas en [research.md](./research.md)
- **Description**: Conservar y completar reservas/transacciones, permisos de chats, paginación, límites de mensajes y SignalR. Persistir la hora de creación de cada solicitud y cerrar de forma idempotente solo las solicitudes que alcancen 24 horas pendientes; guardar el aviso y publicar eventos tras confirmar SQL Server. Un mensaje grupal no modifica ningún plazo.
- [ ] T008 [US4] [Plan:5.2] Completar permisos, vencimiento individual de 24 horas, chat y SignalR en `src/Tajamar.Web/Reservas/`, `src/Tajamar.Web/Conversaciones/` y `wwwroot/js/chat.js`; ampliar pruebas de solicitudes y conversaciones y mantener AC-01 a AC-09.

### Phase 6: User Story 5 — Revisar denuncias (Priority: P2)

#### Step 6.1: Implementar denuncias y administración limitada
- **Requirements**: REQ-011, REQ-012, REQ-013
- **Design inputs**: `src/Tajamar.Web/Moderacion/`, roles de Tajamar y alcance aprobado de 006
- **Description**: Implementar crear/consultar/resolver denuncias con persistencia y autorización administrativa en el servidor. Conectar `admin.html`; no añadir gestión de usuarios o eventos.
- [ ] T009 [US5] [Plan:6.1] Implementar denuncias y autorización administrativa en `src/Tajamar.Web/Moderacion/` y `tests/Tajamar.IntegrationTests/ModeracionTests.cs`; conectar `wwwroot/admin.html` sin añadir gestión de usuarios o eventos.

### Phase 7: Cross-cutting — Inicio, agenda y validación

#### Step 7.1: Agregar actividad para inicio y Mi agenda
- **Requirements**: REQ-003, REQ-004, REQ-012, REQ-013
- **Design inputs**: Contratos de eventos, hackatones/equipos y movilidad
- **Description**: Crear consultas agregadas para el usuario autenticado y conectar `index.html` y `agenda.html`; no devolver contenido de otros usuarios ni fabricar datos cuando una fuente esté vacía.
- [ ] T010 [Plan:7.1] Conectar consultas agregadas para el inicio y Mi agenda en `src/Tajamar.Web/Eventos/`, `Hackatones/`, `Reservas/` y `wwwroot/index.html`/`agenda.html`.

#### Step 8.1: Verificar recorridos, accesibilidad y regresiones
- **Requirements**: REQ-001 a REQ-016
- **Design inputs**: Criterios SC-001 a SC-006 y [checklists/revision-humana.md](./checklists/revision-humana.md)
- **Description**: Ejecutar pruebas de integración SQL Server, verificar enlaces/rutas y revisar los once recorridos en navegador a 360 px y 1280 px, teclado, errores, persistencia, permisos, privacidad y regresiones de AC-01 a AC-09. Registrar únicamente resultados realmente ejecutados.
- [ ] T011 [Plan:8.1] Ejecutar pruebas SQL Server y validar los once recorridos, accesibilidad, privacidad y regresiones; registrar evidencia real y preparar el PR hacia `dev`.

## Project Structure

```text
src/Tajamar.Web/
  Acceso/             # sesión Development y políticas de autorización
  Datos/              # TajamarDbContext, configuraciones y migraciones aditivas
  Eventos/            # eventos, asistencia, calendario y consultas de agenda
  Hackatones/         # hackatones, equipos y membresías
  Moderacion/         # denuncias y endpoints administrativos
  Reservas/           # movilidad, solicitudes, avisos y rutas
  Conversaciones/     # chats privados/grupales, permisos e historial
  wwwroot/            # once páginas, CSS y JS local
tests/Tajamar.IntegrationTests/
specs/006-interfaz-plataforma/
  research.md
  plan.md
  tasks.md
  requirements-checklist.md
  checklists/revision-humana.md
  checkpoints/
```

## Testing Strategy

- **appType**: Aplicación mixta: páginas HTML estáticas, API ASP.NET Core y SignalR.
- **Critical user journeys**:
  1. Usuario de desarrollo activo inicia sesión y navega; usuario inválido/inactivo no puede operar.
  2. Publicar evento, verlo en las cuatro vistas y ficha, asistir y verificar persistencia tras recargar.
  3. Consultar hackatón, crear equipo, unirse/salir y comprobar capacidad y unicidad en concurrencia.
  4. Publicar/buscar trayecto, solicitar plaza, aceptar o rechazar; validar chat, grupo, privacidad y vencimiento individual.
  5. Crear y resolver denuncia; usuario no administrador no puede leer ni modificar la cola.
- **primaryValidationStack**: xUnit + ASP.NET Core Integration Testing + SQL Server LocalDB o SQL Server configurado por `TAJAMAR_TEST_SQLSERVER`; navegador real para recorridos y responsive.
- **fallbackMatrix**:
  - `infra-tier`: SQL Server LocalDB en Windows o SQL Server indicado en `TAJAMAR_TEST_SQLSERVER`; no hay fallback SQLite para pruebas de bloqueo, índices o transacciones.
  - `browser-tier`: navegador con Playwright si el entorno ya está disponible; si no, navegador manual y comprobación automatizada de rutas/enlaces sin introducir dependencias antes de aprobarlas.
- **Environment requirements**: .NET 10 SDK, SQL Server LocalDB o instancia SQL Server de pruebas, navegador; Node.js solo si el equipo aprueba una herramienta local de compilación de estilos.
- **knownGaps**: Sin SQL Server no se consideran validadas las garantías de concurrencia. La revisión manual del navegador no reemplaza pruebas automatizadas de accesibilidad ni de múltiples conexiones SignalR.
- **Test data strategy**: Base temporal única por ejecución, usuarios ficticios activos/inactivos y administrador de prueba; no incluir credenciales reales ni datos personales. La hora límite se probará con reloj inyectable o marca temporal controlada, no esperando 24 horas reales.
- **Acceptance criteria**: SC-001 a SC-006; los cambios sobreviven recarga, no autorizados se deniegan, AC-01 a AC-09 no regresan y las nuevas expiraciones solo alteran su reserva.
- **Validation review expectations**: Segunda persona revisa autorización del servidor, migraciones aditivas, privacidad geográfica/chat, límites de administración, salidas de prueba reales y cumplimiento de la lista humana.

## Requirement Mapping

| REQ ID | Description | Plan Items | Implementation Evidence |
|---|---|---|---|
| REQ-001 | Once páginas y navegación válida | 1.2, 8.1 | `wwwroot/*.html`, pruebas de rutas/enlaces |
| REQ-002 | Identidad Development y autorización del servidor | 2.1, 8.1 | `Acceso/`, `Program.cs`, `AccesoTests.cs` |
| REQ-003 | Resumen de actividad próxima | 3.2, 7.1 | `index.html`, consultas agregadas |
| REQ-004 | Calendario y Mi agenda | 3.2, 7.1 | `calendario.html`, `agenda.html`, endpoints de agenda |
| REQ-005 | Publicar evento y advertir posibles duplicados | 3.1, 3.2 | `Eventos/`, `EventosTests.cs`, `evento.html` |
| REQ-006 | Persistir asistencia y contador | 3.1, 3.2 | `Asistencia*`, `EventosTests.cs` |
| REQ-007 | Hackatón vinculado a evento y ficha | 4.1 | `Hackatones/`, `hackaton.html`, `HackatonesTests.cs` |
| REQ-008 | Equipos, capacidad, unicidad y sugerencias | 4.1 | `Equipos*`, restricciones SQL y pruebas de integración |
| REQ-009 | Búsqueda, publicación, solicitudes, decisiones y chat | 5.1, 5.2 | `Reservas/`, `Conversaciones/`, mapa y chat web |
| REQ-010 | Plazo individual de 24 horas y cierre/aviso | 5.2 | timestamp de solicitud, servicio de expiración, pruebas SQL |
| REQ-011 | Crear y resolver denuncias solo por admin | 6.1 | `Moderacion/`, `admin.html`, `ModeracionTests.cs` |
| REQ-012 | Persistencia real o error explícito | 2.1, 3.1, 3.2, 4.1, 5.1, 5.2, 6.1, 7.1 | APIs, estados de interfaz y pruebas |
| REQ-013 | Carga, vacío, error y no simular permisos | 1.2, 2.1, 3.2, 4.1, 6.1, 7.1 | páginas y pruebas de autorización |
| REQ-014 | Responsive y accesibilidad por teclado | 1.2, 3.2, 4.1, 5.1, 6.1, 8.1 | estilos y revisión de navegador |
| REQ-015 | Privacidad de ubicaciones e historiales | 5.1, 5.2 | proyecciones API, permisos de conversación y pruebas |
| REQ-016 | No inventar transiciones no aprobadas | 1.1, 3.1, 4.1 | especificaciones aprobadas, endpoints y pruebas de estados |

## Complexity Tracking

No se identifican excepciones a la constitución.
