# Plan técnico de hackatones y equipos

Este plan traduce los [criterios de aceptación](./spec.md) de la funcionalidad 004 a una operación comprobable en SQL Server. El diseño parte de `dev` en la rama `docs/004-especificacion`. Una vez aprobado el PR de diseño, la implementación comenzará por T001 en `feat/004-hackatones-equipos`, creada desde `dev`, entregando el código y las pruebas en un mismo PR hacia `dev`.

## Alcance y estructura

La aplicación ASP.NET Core sobre .NET 10 alojará el módulo de hackatones y equipos dentro del mismo proceso que el resto de funcionalidades de Tajamar. EF Core usará una única base SQL Server para que las reservas de plaza en equipos, los cierres por aforo, las bajas y la publicación de resultados se confirmen de forma atómica. SignalR notificará en tiempo real los cambios de estado de solicitudes y el cierre de equipos completos.

En el PR de implementación, la carpeta propuesta `src/Tajamar.Web/Hackatones/` concentrará los servicios de dominio, consultas y endpoints del módulo. Las pruebas de integración vivirán en `tests/Tajamar.IntegrationTests/Hackatones/`. Se partirá de fichas de evento ya publicadas y usuarios ficticios de desarrollo (organizador, capitanes, participantes e inactivos). La identidad del actor se resolverá en el servidor.

## Contrato de la aplicación

| Acción | Quién puede realizarla | Resultado que deben observar los clientes |
| --- | --- | --- |
| Consultar hackatón y ficha vinculada | Usuario activo (o público según visibilidad de la ficha base) | Obtiene los metadatos de la ficha vinculada, reglas del hackatón, plazas globales libres, lista de equipos con sus vacantes y habilidades buscadas, y resultados si está finalizado. |
| Filtrar equipos por habilidades | Usuario activo | Devuelve únicamente equipos en estado **Abierto** del hackatón con plazas libres que coincidan con las habilidades consultadas. |
| Crear equipo | Usuario activo sin equipo activo en ese hackatón, mientras el hackatón esté **Abierto** | Crea el equipo en estado **Abierto**, registra al creador como **Capitán** (ocupando 1 plaza) y asocia sus habilidades requeridas. |
| Solicitar unirse a un equipo | Usuario activo sin equipo activo en ese hackatón, sobre un equipo **Abierto** con plazas libres | Crea una solicitud **Pendiente** para ese equipo. No modifica las plazas libres del equipo. |
| Aceptar solicitud | Capitán del equipo sobre una solicitud **Pendiente**, con plazas libres y hackatón **Abierto** | La solicitud pasa a **Aceptada**, el usuario entra como miembro del equipo y se ocupa 1 plaza. Si se alcanza el máximo del equipo, pasa a **Completo** y se cierran las demás pendientes del equipo y otras pendientes del mismo usuario en ese hackatón. |
| Rechazar / retirar solicitud | El capitán rechaza una **Pendiente**; el solicitante retira su **Pendiente** | Pasa a **Rechazada** o **Retirada**. No modifica plazas libres ni membresías. |
| Abandonar equipo | Miembro activo del equipo antes del cierre de inscripciones | La membresía pasa a **Baja**, se libera 1 plaza y, si el equipo estaba **Completo**, vuelve a **Abierto**. |
| Publicar resultados | Organizador del hackatón | El hackatón pasa a **Finalizado**, se bloquean cambios en equipos/solicitudes y se persiste la clasificación (posición, puntuación, premio/observación) visible para todos los usuarios con acceso. |

Las respuestas HTTP permiten distinguir éxito (`200`/`201`), identidad no autorizada (`403`), recurso inexistente (`404`) y conflicto de estado o aforo agotado (`409`). Ante el reintento de una operación ya resuelta, el servidor devuelve el estado vigente sin duplicar miembros, plazas ni avisos.

## Modelo mínimo en SQL Server

* **Hackaton.** Identificador `IDENTITY`, referencia obligatoria (`EventoId` / `FichaId` único) a la ficha de actividad vinculada, organizador, `MinMiembrosEquipo`, `MaxMiembrosEquipo`, `MaxEquipos` (o `AforoTotalParticipantes`), `FechaLimiteInscripcion` y `Estado` (`Borrador`, `Abierto`, `EnCurso`, `Finalizado`).
* **Equipo.** Identificador `IDENTITY`, `HackatonId`, `Nombre` (único por hackatón), `Descripcion`, `Estado` (`Abierto`, `Completo`, `Disuelto`) y `CapacidadMaxima` heredada o acotada por el hackatón. Las plazas libres se calculan restando a la capacidad máxima el recuento de miembros activos del equipo.
* **MiembroEquipo.** Identificador `IDENTITY`, `EquipoId`, `HackatonId`, `UsuarioId`, `Rol` (`Capitán`, `Miembro`), `Estado` (`Activo`, `Baja`) y `FechaAlta`. Un índice único filtrado sobre `(HackatonId, UsuarioId)` donde `Estado = 'Activo'` garantiza a nivel de base de datos que un usuario nunca pertenezca simultáneamente a dos equipos del mismo hackatón.
* **SolicitudEquipo.** Identificador `IDENTITY`, `EquipoId`, `UsuarioId`, `Estado` (`Pendiente`, `Aceptada`, `Rechazada`, `Retirada`, `Cerrada`) y fechas de creación/resolución. Un índice único filtrado sobre `(EquipoId, UsuarioId)` donde `Estado = 'Pendiente'` evita solicitudes duplicadas concurrentes al mismo equipo.
* **EquipoHabilidad.** Tabla de relación entre `EquipoId` y la habilidad requerida (`HabilidadId` o `NombreNormalizado`, según resolución de **❓ D-04**), con clave única compuesta `(EquipoId, Habilidad)` para evitar etiquetas repetidas en un mismo equipo.
* **ResultadoHackaton.** Identificador `IDENTITY`, `HackatonId`, `EquipoId`, `Posicion` (única por hackatón), `Puntuacion` y `Mencion`. Sólo admite escritura cuando el hackatón pasa a estado `Finalizado`.
* **AvisoEquipo.** Registra notificaciones persistidas para candidatos afectados por cierres automáticos (equipo completo o candidato aceptado en otro equipo), con restricción de unicidad por `(SolicitudId, DestinatarioId)` para evitar duplicados.

Las nuevas claves principales seguirán la convención `IDENTITY` del repositorio. Las tablas de identidad del centro quedan fuera de las migraciones del módulo.

## Control de concurrencia y última plaza

1. **Bloqueo de actualización al resolver solicitudes:** Al aceptar una solicitud, abrir una transacción y adquirir un bloqueo de actualización (`UPDLOCK`, `ROWLOCK`) sobre la fila del `Equipo` (y sobre el `Hackaton` si se controla aforo global), conservándolo hasta el commit.
2. **Validación doble dentro de la transacción:** Releer estado del hackatón (`Abierto`), estado del equipo (`Abierto`), plazas libres actuales y comprobar que el candidato no tenga ya un registro `Activo` en `MiembroEquipo` para ese `HackatonId`.
3. **Cierre automático por última plaza:** Si la aceptación ocupa la última plaza del equipo:
   * Actualizar el estado del equipo a `Completo`.
   * Pasar todas las demás solicitudes `Pendiente` de ese `EquipoId` a `Cerrada`.
   * Pasar a `Cerrada` cualquier otra solicitud `Pendiente` que el usuario recién aceptado tuviera abierta en otros equipos del mismo `HackatonId`.
   * Registrar un `AvisoEquipo` por cada solicitud cerrada.
4. **Atomicidad y tiempo real:** Confirmar la transacción como una unidad. Si ocurre un error antes del commit, revertir membresía, estado del equipo, cierres y avisos. Tras confirmar, emitir las notificaciones por SignalR únicamente a los usuarios implicados.
5. **Baja y reapertura:** Cuando un miembro causa baja antes del cierre de inscripciones, tomar el bloqueo sobre el `Equipo`, marcar su membresía como `Baja` y, si el equipo estaba `Completo`, devolverlo a `Abierto` en la misma transacción.

## Prueba de aceptación del diseño

* **Concurrencia en última plaza (AC-06):** Un hackatón `Abierto` con un equipo de capacidad 3 que ya tiene 2 miembros activos (1 plaza libre) y 3 solicitudes `Pendiente`. Dos conexiones SQL independientes intentan aceptar dos solicitudes distintas de forma simultánea mediante una barrera de sincronización. Tras el commit, la base de datos debe reflejar exactamente 3 miembros activos, estado `Completo`, 1 solicitud `Aceptada`, 2 solicitudes `Cerrada` y 2 avisos persistidos. Repetir las peticiones devuelve el estado ya confirmado sin alterar contadores.
* **Incompatibilidad de doble equipo (AC-04):** Un mismo candidato tiene solicitudes `Pendiente` en el Equipo A y el Equipo B del mismo hackatón. Los capitanes de A y B aceptan simultáneamente. Solo una aceptación prospera; la otra falla por regla de unicidad de participación por hackatón (`409`) y la solicitud restante queda `Cerrada`.
* **Ciclo de habilidades, baja y resultados (AC-07, AC-08, AC-09):** Verificar que el equipo `Completo` desaparece del filtro por habilidades, reaparece tras la baja de un miembro, y que tras publicar los resultados (`Finalizado`) cualquier intento de alta, baja o nueva solicitud recibe `409`.