# Tareas de implementación de hackatones y equipos

Estas tareas corresponden al PR de `feat/004-hackatones-equipos` hacia `dev`, una vez aprobado el diseño de `docs/004-especificacion`. Quien inicie la implementación toma T001 y continúa secuencialmente en la misma rama aportando la evidencia verificable de cada tarea.

| Tarea | Criterios | Depende de |
| --- | --- | --- |
| T001. Modelo de datos, migración y semilla de pruebas | Base de AC-01 a AC-09 | Diseño 004 aprobado |
| T002. Ficha vinculada, creación de equipos y habilidades | AC-01, AC-02, AC-08 | T001 |
| T003. Solicitudes de unión, aceptación, rechazo y retirada | AC-03, AC-04, AC-05 | T002 |
| T004. Concurrencia en última plaza y cierres automáticos | AC-06 | T003 |
| T005. Baja de miembros, reapertura y publicación de resultados | AC-07, AC-09 | T004 |
| T006. Verificación reproducible y entrega de PR | AC-01 a AC-09 | T005 |

- [x] T001 **Preparar el modelo de datos y migraciones en SQL Server.** Crear las entidades EF Core (`Hackaton`, `Equipo`, `MiembroEquipo`, `SolicitudEquipo`, `EquipoHabilidad`, `ResultadoHackaton`, `AvisoEquipo`), índices únicos filtrados para membresía activa por hackatón y solicitud pendiente por equipo, y generar la migración correspondiente sobre la base de pruebas. Preparar datos semilla con fichas vinculadas y usuarios ficticios (organizador, capitanes, participantes e inactivos).

  **Evidencia esperada.** La solución compila con cero errores y cero advertencias (`dotnet build --no-restore`). Las migraciones se aplican limpiamente sobre una base SQL Server vacía, EF verifica que el modelo coincide con la migración y una prueba base crea y recupera un hackatón vinculado a una ficha de evento.

  **Resultado real (ejecutado el 2026-12-14).** Migración generada `20261213163954_AnadirHackatonesEquipos` (crea `Hackatones`, `Equipos`, `MiembrosEquipo`, `SolicitudesEquipo`, `EquipoHabilidades`, `ResultadosHackaton`, `AvisosEquipo` con checks, FKs e índices únicos filtrados `[Estado] = 0`). `dotnet build Tajamar.slnx --no-restore`: compilación correcta, 0 advertencias y 0 errores. `dotnet ef migrations has-pending-model-changes --project src/Tajamar.Web --context TajamarDbContext` responde «No changes have been made to the model since the last migration». Las migraciones se aplican sobre una base temporal vacía en LocalDB y `dotnet test --filter FullyQualifiedName~HackatonesTests` pasa 3 de 3 (0 con error), incluida la creación y recuperación de un hackatón vinculado a una ficha de evento. Bloqueo de entorno: LocalDB `MSSQLLocalDB` requiere `sqllocaldb stop` + `sqllocaldb start` antes de las pruebas si queda en estado `Stopped`. Siguiente paso: T002.

- [ ] T002 **Implementar consulta de ficha vinculada, creación de equipos y filtro por habilidades.** Exponer los endpoints para consultar el detalle del hackatón junto a su ficha vinculada, crear un equipo asociando habilidades requeridas y filtrar equipos abiertos por habilidades. Validar en servidor que el usuario esté activo y no pertenezca ya a otro equipo del mismo hackatón.

  **Evidencia esperada.** Pruebas de integración pasando para AC-01, AC-02 y AC-08: creación correcta con capitán asignado y 1 plaza ocupada (`201`), rechazo (`403`/`409`) a usuario inactivo o ya inscrito en otro equipo del hackatón, y filtrado exacto por habilidades excluyendo equipos completos o de hackatones cerrados.

- [ ] T003 **Implementar ciclo de solicitudes (crear, aceptar, rechazar, retirar).** Implementar el envío de solicitudes de unión con idempotencia ante dobles envíos consecutivos o concurrentes, así como las resoluciones de aceptación y rechazo por el capitán y retirada por el solicitante. Verificar autorización de actor en servidor y unicidad de equipo activo por usuario y hackatón.

  **Evidencia esperada.** Pruebas de integración pasando para AC-03, AC-04 y AC-05: doble envío simultáneo genera una única solicitud `Pendiente` (`201` y `409`), la aceptación descuenta 1 plaza y añade el miembro, y el rechazo/retirada cambia el estado sin consumir plaza.

- [ ] T004 **Implementar bloqueo de última plaza y cierres automáticos.** Implementar la transacción con bloqueo de actualización (`UPDLOCK`) sobre el equipo al aceptar solicitudes. Cuando se ocupe la última plaza, marcar el equipo como `Completo`, pasar el resto de solicitudes `Pendiente` del equipo a `Cerrada`, cerrar otras pendientes del ganador en el mismo hackatón y persistir los avisos de cierre. Emitir notificaciones SignalR tras el commit y asegurar reversión total ante fallos previos al commit.

  **Evidencia esperada.** Prueba de concurrencia AC-06 pasando en SQL Server con dos conexiones simultáneas y barrera de sincronización: 1 solicitud `Aceptada`, equipo `Completo`, 2 solicitudes `Cerrada`, 2 avisos persistidos sin duplicados tras reintentos, y reversión limpia ante fallo inducido antes del commit.

- [ ] T005 **Implementar baja de miembros y publicación de resultados finales.** Permitir que un miembro abandone el equipo antes del cierre de inscripciones liberando 1 plaza y reabriendo el equipo si estaba `Completo`. Implementar el cierre del hackatón por el organizador y el registro/consulta de la tabla de resultados finales (`Finalizado`), bloqueando cualquier modificación posterior de equipos o membresías.

  **Evidencia esperada.** Pruebas de integración pasando para AC-07 y AC-09: baja libera exactamente 1 plaza y devuelve el equipo a `Abierto` (reapareciendo en filtros por habilidad), y tras publicar resultados cualquier intento de crear equipo, solicitar unión, aceptar o darse de baja devuelve `409`.

- [ ] T006 **Ejecutar verificación completa y abrir PR hacia `dev`.** Ejecutar la suite completa de compilación y pruebas de integración en SQL Server, documentar los comandos de reproducción individual de AC-06 y preparar el PR hacia `dev` enlazando esta especificación y la matriz de resultados AC-01 a AC-09.

  **Evidencia esperada.** `dotnet restore`, `dotnet build --no-restore` y `dotnet test --no-build` pasan al 100% con cero advertencias en SQL Server, incluyendo la ejecución individual del caso de concurrencia AC-06.