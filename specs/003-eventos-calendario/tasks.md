# Tareas 003: eventos y calendario

- [x] T001 **Modelo `Evento` y migración.** Entidad, configuración EF, `DbSet`, migración `AnadirEventos` y pruebas en `EventosTests.cs`, según `docs/acuerdos/evento.md`.

  **Estado (2026-12-12).** Migración `AnadirEventos` generada. `dotnet test Tajamar.slnx` en LocalDB: 91/91, incluidas las 6 de `EventosTests`. Ajustada `MigracionAccesoRealTests` para admitir migraciones posteriores.

- [x] T002 **Publicar, listar y consultar eventos.** `GET /api/eventos?desde&hasta`, `GET /api/eventos/{id}` y `POST /api/eventos` con aviso de posible duplicado (misma web y mismo día en Europe/Madrid). Depende de T001.

  **Estado (2026-12-12).** `dotnet test Tajamar.slnx` en LocalDB: 95/95, incluidas las 10 de `EventosTests`. La comprobación CSRF del acceso real no tiene prueba automática.

- [x] T003 **Asistiré y contador.** Tabla `Asistencias`, `PUT` y `DELETE /api/eventos/{id}/asistencia`, y campos `asistentes` y `asisto` al listar y consultar. Depende de T002.

  **Estado (2026-12-12).** Migración `AnadirAsistencias` generada. `dotnet test Tajamar.slnx` en LocalDB: 98/98, incluidas las 13 de `EventosTests`.

- [x] T004 **Editar y cancelar eventos.** `PUT /api/eventos/{id}` y `POST /api/eventos/{id}/cancelar`, solo para quien creó el evento. Depende de T002. Los avisos a asistentes y conductores quedan para una tarea posterior.

  **Estado (2026-12-12).** `dotnet test Tajamar.slnx` en LocalDB: 100/100, incluidas las 15 de `EventosTests`.

- [x] T005 **Calendario, ficha y «Mi agenda».** `calendario.html`, `evento.html` y `agenda.html` con datos reales. `AC-11`, `AC-13`. Depende de T003 y T004.

  **Estado (2026-12-12).** Comprobado a mano.

- [x] T006 **Añadir al calendario.** `.ics`, Google Calendar y Outlook.com. `AC-14`. Depende de T005.

  **Estado (2026-12-12).** Comprobado a mano.

- [x] T007 **Acceso de Tajamar en las pantallas.** `js/sesion.js`, campo `esMio`, redirección al login y «Salir». `AC-05`, `AC-09`, `AC-15`. Depende de `002`.

  **Estado (2026-12-12).** Con el login real se comprobó a mano ver el calendario, «Asistiré» y publicar.

- [x] T008 **Portada y estilo.** `index.html` con los próximos eventos y estilo parecido a TechTalks Tajamar. `AC-12`.

  **Estado (2026-12-12).** Portada comprobada a mano con el login real. PR #20.

- [x] T009 **Avisos a asistentes por cambio de hora o cancelación.** `AC-16`. Depende de T004. Prueba en `EventosTests.cs`.
- [x] T014 **Avisos a conductores.** `AC-20`. Depende de T009. Prueba en `EventosTests.cs`. Falta que P4 permita publicar trayectos hacia un evento para verlo en pantalla.
- [x] T010 **Recordatorios 24 horas antes.** `AC-17`. En «Mi agenda» y, si la persona lo conectó, por Telegram. Depende de T015. Prueba en `RecordatoriosTests.cs`.
- [x] T011 **Aplicación instalable.** `AC-18`.
- [x] T016 **Notificaciones push.** `AC-22`. Depende de T009 y T011. Pruebas en `PushTests.cs`.
- [x] T012 **Datos de ejemplo para la demostración.** `scripts/datos-demo.sql`, eventos inventados con fechas a partir de hoy.
- [x] T013 **Finalizar eventos al acabar el día.** `AC-19`. Depende de T003. Prueba en `EventosTests.cs`.
- [x] T015 **Avisos por Telegram.** `AC-21`. Depende de T009. Pruebas en `TelegramTests.cs`.
