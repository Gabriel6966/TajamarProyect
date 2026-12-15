# Hackatones y formación de equipos

**Estado del diseño.** Especificación `004` fusionada desde `docs/004-especificacion` (PR #29) e implementada en `feat/004-hackatones-equipos` hacia `dev`.

Como participante activo, quiero consultar las fichas de los hackatones disponibles, crear un equipo o unirme a uno según las habilidades buscadas y conocer el resultado final. Como organizador o capitán de equipo, quiero gestionar las plazas y las habilidades requeridas para que ningún equipo supere el aforo máximo ni se altere tras cerrarse las inscripciones.

## Alcance

Esta funcionalidad parte de usuarios activos e inactivos ficticios y de fichas de evento o actividad base ya existentes en el sistema, a las que se vincula cada hackatón. Abarca la configuración del hackatón sobre su ficha de evento, la consulta de la ficha vinculada, la creación de equipos, la solicitud o incorporación de miembros, la ocupación de la última plaza del equipo y del hackatón, el etiquetado y filtrado por habilidades requeridas, la baja de miembros antes del cierre y la publicación y consulta de resultados.

Se observarán los estados del hackatón y de los equipos, el cumplimiento de aforos, la lista de habilidades demandadas por equipo, los avisos de cierre por falta de plazas y la clasificación final. La autenticación real del centro, el envío de entregas de código/repositorios y la votación pública quedan fuera del alcance de esta especificación.

## Decisiones resueltas del equipo

* **D-01 (Mecanismo de entrada a un equipo, resuelta):** La incorporación a un equipo requiere solicitud pendiente y aceptación explícita del capitán (`AC-03` a `AC-06`).
* **D-02 (Aforo mínimo y máximo por equipo, resuelta):** Cada hackatón define su propio rango `[MinMiembrosEquipo, MaxMiembrosEquipo]` y opcionalmente `AforoTotalParticipantes`.
* **D-03 (Unicidad de participación, resuelta):** Un usuario activo pertenece como máximo a un único equipo activo por hackatón (índice único filtrado en SQL Server) y puede tener solicitudes pendientes en distintos equipos del mismo hackatón; al aceptarse una, las demás pendientes en otros equipos del hackatón se cierran automáticamente.
* **D-04 (Catálogo de habilidades, resuelta):** Los capitanes introducen etiquetas libres normalizadas por equipo en `EquipoHabilidades` (`EquipoId`, `Habilidad`).
* **D-05 (Quién publica resultados y formato, resuelta):** Solo el organizador del hackatón (`OrganizadorId`) publica la clasificación final (posición, puntuación y mención opcional), pasando el hackatón a `Finalizado` y bloqueando cualquier cambio posterior en equipos o solicitudes (`AC-09`). Solo se clasifican equipos con al menos `MinMiembrosEquipo` miembros activos.

## Criterios de aceptación

| ID | Situación | Resultado observable |
| --- | --- | --- |
| **AC-01** | Un usuario activo consulta un hackatón vinculado a una ficha de evento publicada. | Visualiza los datos propios del hackatón (fechas límite de inscripción, tamaño máximo de equipo, aforo total, estado) junto con los datos de la ficha vinculada y el listado de equipos con sus plazas libres y habilidades buscadas. |
| **AC-02** | Un usuario activo crea un equipo nuevo en un hackatón abierto, indicando nombre, descripción y las habilidades que busca. Un usuario inactivo o uno que ya pertenece a un equipo de ese hackatón intenta crear otro. | Se crea el equipo en estado **Abierto**, el creador queda registrado automáticamente como **Capitán** ocupando 1 plaza y se guardan las habilidades requeridas. El usuario inactivo y el usuario ya inscrito en otro equipo del mismo hackatón reciben rechazo sin crear registros. |
| **AC-03** | Un usuario activo sin equipo en ese hackatón solicita unirse a un equipo abierto con plazas libres. Repite el envío dos veces consecutivas o simultáneas. | Queda una única solicitud **Pendiente** del usuario para ese equipo. Las plazas libres del equipo no varían hasta que el capitán acepte la solicitud. |
| **AC-04** | El capitán acepta una solicitud **Pendiente** cuando el equipo aún tiene plazas libres y el candidato no pertenece todavía a ningún equipo del hackatón. | La solicitud pasa a **Aceptada**, el candidato entra como miembro del equipo y se descuenta exactamente una plaza libre. Si el candidato ya había sido aceptado previamente en otro equipo del mismo hackatón, la aceptación se rechaza sin alterar plazas. |
| **AC-05** | El capitán rechaza una solicitud **Pendiente**, o el solicitante la retira antes de ser resuelta. | La solicitud pasa a **Rechazada** o **Retirada** respectivamente. No se consume ninguna plaza y el usuario sigue libre para postularse a otros equipos del hackatón. |
| **AC-06** | Queda **1 última plaza** en un equipo y hay tres solicitudes **Pendientes**. El capitán intenta aceptar dos a la vez (o llegan dos peticiones concurrentes sobre esa última plaza). | Exactamente una solicitud queda **Aceptada** y ocupa la última plaza. El equipo pasa automáticamente a estado **Completo**, todas sus demás solicitudes pendientes pasan a **Cerrada** y cada candidato afectado recibe un aviso de cierre. Ningún otro usuario puede unirse mientras esté completo. |
| **AC-07** | Un miembro (no capitán) abandona un equipo **Completo** antes de la fecha límite de inscripción. | Su membresía pasa a **Baja**, se libera exactamente una plaza y el equipo vuelve automáticamente a estado **Abierto**, reapareciendo en los filtros de equipos con plazas disponibles. El historial de su participación anterior se conserva. |
| **AC-08** | Un usuario filtra los equipos abiertos de un hackatón por una o varias **habilidades** requeridas (ej. `Backend`, `UI/UX`). | Solo se devuelven equipos en estado **Abierto** (con al menos 1 plaza libre) que busquen alguna/todas las habilidades filtradas. Los equipos **Completos** o de hackatones cerrados quedan excluidos de la búsqueda de vacantes. |
| **AC-09** | El organizador del hackatón cierra las inscripciones y publica los **resultados** finales asignando posición y puntuación a los equipos participantes. | El hackatón pasa a estado **Finalizado**. Se bloquean nuevas creaciones de equipo, solicitudes, aceptaciones y bajas. Cualquier usuario con acceso al hackatón puede consultar la tabla de resultados ordenada por posición, con los integrantes finales de cada equipo. |

## Límites de los acuerdos

* En **AC-06**, cuando compiten dos operaciones sobre la última plaza de un equipo, cualquiera de los dos candidatos puede obtenerla siempre que nunca se supere el máximo de miembros del equipo ni el aforo global del hackatón.
* Cuando el capitán abandona el equipo (**❓ D-06, resuelta el 2026-12-14**), el rol de capitán se transfiere al miembro activo más antiguo (`FechaAlta`); si no queda ningún integrante activo, el equipo pasa a estado **Disuelto**.
* Si el evento base vinculado se cancela (`Evento.Cancelado = 1`), el hackatón se muestra como **Cancelado** en todas las vistas, pasa al bloque de finalizados/pasados en el listado y rechaza nuevas inscripciones, ediciones de ficha o publicación de resultados (`409`).
* El chat interno de equipo reutilizará el módulo `Conversaciones` de `001-reserva-plaza` una vez cerrada esta especificación, pero su integración no bloquea las pruebas de dominio de `004-hackatones-equipos`.