# Hackatones y formación de equipos

**Revisión del diseño.** Propuesta inicial de la funcionalidad 004 (`docs/004-especificacion`) pendiente de revisión y aprobación por el equipo antes de fusionar en `dev`. La implementación se entregará en el PR de `feat/004-hackatones-equipos` hacia `dev`.

Como participante activo, quiero consultar las fichas de los hackatones disponibles, crear un equipo o unirme a uno según las habilidades buscadas y conocer el resultado final. Como organizador o capitán de equipo, quiero gestionar las plazas y las habilidades requeridas para que ningún equipo supere el aforo máximo ni se altere tras cerrarse las inscripciones.

## Alcance

Esta funcionalidad parte de usuarios activos e inactivos ficticios y de fichas de evento o actividad base ya existentes en el sistema, a las que se vincula cada hackatón. Abarca la consulta de la ficha vinculada del hackatón, la creación de equipos, la solicitud o incorporación de miembros, la ocupación de la última plaza del equipo y del hackatón, el etiquetado y filtrado por habilidades requeridas, la baja de miembros antes del cierre y la publicación y consulta de resultados.

Se observarán los estados del hackatón y de los equipos, el cumplimiento de aforos, la lista de habilidades demandadas por equipo, los avisos de cierre por falta de plazas y la clasificación final. La autenticación real del centro, el envío de entregas de código/repositorios y la votación pública quedan fuera del alcance de esta especificación.

## Decisiones pendientes del equipo (❓)

* **❓ D-01 (Mecanismo de entrada a un equipo):** ¿La incorporación a un equipo con plazas libres es **directa/inmediata** (primer clic ocupa plaza, estilo reserva instantánea) o requiere **solicitud pendiente + aprobación del capitán** (como en `001-reserva-plaza`)? *(En esta propuesta se modela con solicitud y aceptación del capitán para garantizar control de habilidades, con opción de simplificar a unión directa).*
* **❓ D-02 (Aforo mínimo y máximo por equipo):** ¿Cada hackatón define su propio rango `[MinMiembros, MaxMiembros]` (ej. mínimo 2, máximo 5) o existe un límite fijo global para todo el centro?
* **❓ D-03 (Unicidad de participación):** ¿Un usuario activo puede pertenecer únicamente a **un equipo por hackatón** (pudiendo participar en distintos hackatones simultáneos), y puede tener solo **una solicitud pendiente** a la vez dentro del mismo hackatón?
* **❓ D-04 (Catálogo de habilidades):** ¿Las habilidades (`Frontend`, `Backend`, `Diseño`, `Datos`, `DevOps`, etc.) provienen de un catálogo cerrado administrado por el sistema o los capitanes pueden introducir etiquetas libres?
* **❓ D-05 (Quién publica resultados y formato):** ¿Solo el organizador del hackatón publica la clasificación final (puesto, puntuación y mención/premio), y al publicarse se cierra automáticamente cualquier cambio en los equipos?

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
* El chat interno de equipo reutilizará el módulo `Conversaciones` de `001-reserva-plaza` una vez cerrada esta especificación, pero su integración no bloquea las pruebas de dominio de `004-hackatones-equipos`.