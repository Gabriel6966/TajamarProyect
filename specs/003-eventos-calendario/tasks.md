# Tareas 003: eventos y calendario

- [x] T001 **Modelo `Evento` y migración.** Entidad, configuración EF, `DbSet`, migración `AnadirEventos` y pruebas en `EventosTests.cs`, según `docs/acuerdos/evento.md`.

  **Estado (2026-12-12).** Migración `AnadirEventos` generada. `dotnet test Tajamar.slnx` en LocalDB: 91/91, incluidas las 6 de `EventosTests`. Ajustada `MigracionAccesoRealTests` para admitir migraciones posteriores.

- [x] T002 **Publicar, listar y consultar eventos.** `GET /api/eventos?desde&hasta`, `GET /api/eventos/{id}` y `POST /api/eventos` con aviso de posible duplicado (misma web y mismo día en Europe/Madrid). Depende de T001.

  **Estado (2026-12-12).** `dotnet test Tajamar.slnx` en LocalDB: 95/95, incluidas las 10 de `EventosTests`. La comprobación CSRF del acceso real no tiene prueba automática.

- [x] T003 **Asistiré y contador.** Tabla `Asistencias`, `PUT` y `DELETE /api/eventos/{id}/asistencia`, y campos `asistentes` y `asisto` al listar y consultar. Depende de T002.

  **Estado (2026-12-12).** Migración `AnadirAsistencias` generada. `dotnet test Tajamar.slnx` en LocalDB: 98/98, incluidas las 13 de `EventosTests`.

- [x] T004 **Editar y cancelar eventos.** `PUT /api/eventos/{id}` y `POST /api/eventos/{id}/cancelar`, solo para quien creó el evento. Depende de T002. Los avisos a asistentes y conductores quedan para una tarea posterior.

  **Estado (2026-12-12).** `dotnet test Tajamar.slnx` en LocalDB: 100/100, incluidas las 15 de `EventosTests`.
