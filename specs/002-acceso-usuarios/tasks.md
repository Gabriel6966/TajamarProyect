# Tareas 002. Acceso, administración y moderación

Leer primero la especificación y el plan técnico. Cada tarea de código comienza después de aprobar el diseño y se entrega con el resultado real de sus pruebas. [Especificación](spec.md) · [Plan técnico](plan.md).

## Hecho en la fase documental

- [x] T001 **Preparar la 002 para revisión.** Leer las guías y acuerdos, redactar la especificación, el plan y estas tareas en `docs/002-especificacion` y registrar la aprobación de Gabriel de D01 a D05. Álvaro aprobó formalmente el PR documental y se fusionó en `dev`. [PR #8](https://github.com/Gabriel6966/TajamarProyect/pull/8) · [Decisiones de diseño](spec.md#decisiones-de-diseño).

- [x] T004 **Documentar el contrato de acceso real.** Prueba manual en Swagger: login válido y perfil HTTP `200` con un alumno activo. [Contrato y evidencia](plan.md#confirmaciones-para-el-acceso-real).

## En curso

- [ ] T002 **Acordar la identidad común y la matriz de permisos.** Propuesta documental preparada en `feat/002-acceso-usuarios` desde `dev` en `634d061`. Incluye los consumidores, la coordinación de D01 a D03 y las pruebas positivas y negativas previstas para AC-01 a AC-03. Gabriel aprobó la matriz y confirmó `int` para el ID interno. La aprobación del PR de T001 corresponde al diseño inicial. Para cerrar T002, el equipo debe aprobar el acuerdo de Usuario y la matriz. [Identidad y permisos](identidad-y-permisos.md).

## Tareas y evidencias previstas

Todos los resultados de esta tabla son esperados. Las decisiones D01 a D05 indican el alcance aprobado por Gabriel y qué detalles quedan por acordar. [Decisiones de diseño](spec.md#decisiones-de-diseño).

| Tarea | Trabajo | Dependencias | Criterios y evidencia esperada |
|---|---|---|---|
| T002 | Acordar la identidad interna y revisar con el equipo la matriz aprobada por Gabriel. Identificar los consumidores y documentar el contrato interno de acceso. | T001, revisión y fusión del diseño en `dev` cumplidas en el PR #8. | AC-01 a AC-03. Acuerdo de Usuario y matriz aprobados por el equipo. Referencia al identificador, nombre, estado y rol para el acceso de desarrollo. El mapeo real se confirma en T004. |
| T003 | Implementar la identidad y las políticas comunes en `Acceso/`. Mantener el inicio local del piloto y usar los datos de pruebas existentes para verificar el comportamiento. | T002. Aviso previo si afecta a archivos comunes. | AC-01 a AC-04. Pruebas de actor derivado de sesión, estado, matriz de roles y límites del acceso de desarrollo, con el resultado de cada prueba. |
| T004 | Obtener y registrar las confirmaciones de Tajamar para integrar el acceso real. | T001. Puede avanzar por separado del acceso local. | AC-05. [Contrato de la API y prueba manual](plan.md#confirmaciones-para-el-acceso-real), sin datos de credenciales. |
| T005 | Integrar el inicio y cierre de la sesión real en `Acceso/`, con la misma identidad interna que consume el resto de la aplicación. | T003 y T004. | AC-05. En el entorno autorizado, evidencia de inicio válido para una cuenta activa, rechazo por autenticación inválida o falta de actividad y cierre efectivo. |
| T006 | Conectar `login.html` y revisar su recorrido con David. | T005 y coordinación de la pantalla. | AC-06. Registro del recorrido con teclado, errores, destino al entrar y acceso protegido tras el cierre de sesión. |
| T007 | Aplicar la decisión de desactivación a sesiones y conexiones abiertas. | T003 y D01. La variante de sesión real requiere T005. | AC-07. Secuencia reproducible con la misma sesión antes y después de la desactivación, nueva petición y reconexión. |
| T008 | Aplicar y verificar el tratamiento acordado para las reservas de la cuenta desactivada. | T003, D02 y coordinación con Álvaro. | AC-08. Estados y aforo antes y después para solicitudes pendientes y aceptadas, como conductor y como viajero. |
| T009 | Aplicar y verificar el tratamiento acordado para el chat abierto y su historial. | T007, D03 y coordinación con Álvaro. Considerar T008 si la decisión sobre reservas cambia las membresías. | AC-09. Lectura, envío, recepción e historial desde las cuentas afectadas y las aún autorizadas. |
| T010 | Implementar el registro de denuncias en `Moderacion/`. | T003 y objetivos de denuncia acordados según D05. | AC-10. Denuncia pendiente asociada al actor. La comprobación de la cola se completa con T012. |
| T011 | Implementar bloqueo y desbloqueo en los flujos acordados. | T003 y efecto del bloqueo definido para cada interacción directa según D04. | AC-11. Prueba de unicidad al repetir el bloqueo y de efecto al bloquear y desbloquear. |
| T012 | Implementar las operaciones administrativas y protegerlas con la política correspondiente. | T003, T010 y acciones de administración acordadas según D05. La acción de desactivar requiere T007 a T009. Las acciones sobre eventos se coordinan con Adriana. | AC-10 y AC-12. Cola y resolución de denuncias, operaciones aprobadas y pruebas de API que impiden el acceso a roles sin permiso. |
| T013 | Conectar `admin.html` a las operaciones administrativas y revisar la pantalla con David. | T012 y coordinación de la pantalla. | AC-12. Recorrido de administración con resultado visible tras recargar y comprobación de acceso directo sin permiso. |
| T014 | Ejecutar las comprobaciones del bloque y registrar el relevo para el PR hacia `dev`. | T003 y T005 a T013. | AC-01 a AC-12. Comandos y resultados de compilación, pruebas de la 002 y regresión de la 001, y recorridos de pantalla. Vincular criterios y evidencias y dejar cualquier bloqueo explícito. |

## Comprobaciones de T001

- Rama documental creada desde `dev` con árbol limpio, en `fdae848`. Al preparar la publicación, se verificó la misma base en `origin/dev` y que la rama documental aún carecía de referencia remota.
- Leídos el [README](../../README.md), [AGENTS.md](../../AGENTS.md), la [constitución](../../.specify/memory/constitution.md), la [arquitectura](../../docs/architecture.md), la [guía local](../../docs/desarrollo-local.md), los [acuerdos](../../docs/acuerdos/README.md), la [guía de estilo](../../docs/marca/guia-de-estilo.md) y las dos guías del encargo, de 1 y 9 páginas respectivamente. [Guía de trabajo con IA](<../../docs/guia-trabajar-con-ia (1).pdf>) · [Plan del equipo](<../../docs/plan-completo-15-diciembre (2).pdf>).
- El formato de criterios, relevo y evidencia se contrastó con la [lista de revisión humana](../001-reserva-plaza/checklists/revision-humana.md) y la [verificación de la 001](../001-reserva-plaza/verificacion.md).
- Se comprobaron los enlaces y anclas de los tres documentos, la relación entre criterios, decisiones y tareas, el alcance del diff y `git diff --check`.
- Pruebas de aplicación, SQL Server, SignalR y pantallas. **Planificadas, sin ejecutar en esta fase documental.**

## Comprobaciones de T002

- Se verificó `dev` limpio en `634d061`, con los PR #8 y #9 fusionados. La rama de trabajo se creó desde ese commit.
- Se contrastaron el acuerdo de Usuario, la especificación de la 002 y las reglas de la 001 y la 005 con el código que obtiene el actor y autoriza reservas, conversaciones y entregas en el piloto.
- Se comprobaron los enlaces y anclas de la propuesta y el relevo, el alcance de los cambios y `git diff --check`. Las pruebas de T003 están **propuestas y sin ejecutar**. [Casos previstos](identidad-y-permisos.md#pruebas-propuestas-para-t003).
- Se verificaron los diffs del índice y del árbol de trabajo, el alcance de las cinco ediciones documentales y sus enlaces.

## Revisión humana de T002

- [x] Gabriel aprueba la matriz de T002 y confirma `UsuarioId` de tipo `int` para el contrato interno. [Matriz de permisos](identidad-y-permisos.md#matriz-de-permisos).
- [ ] El equipo revisa el acuerdo de Usuario, la matriz y los campos que consume cada módulo. Quedan por concretar la obtención y asignación de `Rol` en desarrollo. [Decisiones para el equipo](identidad-y-permisos.md#decisiones-que-gabriel-lleva-al-equipo).

## Coordinación de acuerdos compartidos

- Revisar con Adriana (P2) y Álvaro las decisiones de Evento y el detalle del plazo del conductor. [Evento](../../docs/acuerdos/evento.md).
- Revisar con David (P3) los detalles de Angular. [Frontend](../../docs/acuerdos/frontend.md).

## Relevo

- **Última tarea terminada** T004, contrato de acceso real documentado a partir de la prueba manual. T001 ya está fusionada en `dev`.
- **Siguiente paso** Gabriel lleva al equipo el contrato y la matriz que aprobó. Registrar la revisión de los acuerdos compartidos y la aprobación del equipo antes de cerrar T002. T003 depende del acuerdo de Usuario y de la matriz. [Decisiones para el equipo](identidad-y-permisos.md#decisiones-que-gabriel-lleva-al-equipo).
- **Bloqueos** Revisión de equipo del contrato y de los permisos de T002. Los detalles de Evento y Angular se coordinan con sus responsables. T004 quedó documentada. T005 espera a T003 y debe verificar los casos de error y el cierre de sesión. [Contrato y evidencia](plan.md#confirmaciones-para-el-acceso-real)..
