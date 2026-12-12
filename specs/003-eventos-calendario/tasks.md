# Tareas 003: eventos y calendario

- [x] T001 **Modelo `Evento` y migración.** Entidad, configuración EF, `DbSet`, migración `AnadirEventos` y pruebas en `EventosTests.cs`, según `docs/acuerdos/evento.md`.

  **Estado (2026-12-12).** Migración `AnadirEventos` generada. `dotnet test Tajamar.slnx` en LocalDB: 91/91, incluidas las 6 de `EventosTests`. Ajustada `MigracionAccesoRealTests` para admitir migraciones posteriores.

- [ ] T002 **Publicar, listar y consultar eventos.** `GET /api/eventos?desde&hasta`, `GET /api/eventos/{id}` y `POST /api/eventos` con aviso de posible duplicado (misma web y mismo día en Europe/Madrid). Depende de T001.

  **Estado (2026-12-12).** Código y pruebas escritos, pendientes de ejecutar. La comprobación CSRF del acceso real no tiene prueba automática.
