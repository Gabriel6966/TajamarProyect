# Tareas 002. Acceso, administración y moderación

Leer primero la especificación y el plan técnico. Cada tarea de código comienza después de aprobar el diseño y se entrega con el resultado real de sus pruebas. [Especificación](spec.md) · [Plan técnico](plan.md).

## Hecho en la fase documental

- [x] T001 **Preparar la 002 para revisión.** Leer las guías y acuerdos, redactar la especificación, el plan y estas tareas en `docs/002-especificacion` y registrar la aprobación de Gabriel de D01 a D05. La revisión de Álvaro queda pendiente. [Decisiones de diseño](spec.md#decisiones-de-diseño).

## Tareas y evidencias previstas

Todos los resultados de esta tabla son esperados. Las decisiones D01 a D05 indican el alcance aprobado por Gabriel y qué detalles quedan por acordar. [Decisiones de diseño](spec.md#decisiones-de-diseño).

| Tarea | Trabajo | Dependencias | Criterios y evidencia esperada |
|---|---|---|---|
| T002 | Acordar la identidad interna y la matriz de permisos con el equipo. Identificar los consumidores y confirmar con Gabriel el contrato interno de acceso. | T001, revisión de Álvaro y fusión del diseño en `dev`. | AC-01 a AC-03. Acuerdo de Usuario aprobado y referencia al identificador, nombre, estado y rol para el acceso de desarrollo. El mapeo real se confirma en T004. |
| T003 | Implementar la identidad y las políticas comunes en `Acceso/`. Mantener el inicio local del piloto y usar los datos de pruebas existentes para verificar el comportamiento. | T002. Aviso previo si afecta a archivos comunes. | AC-01 a AC-04. Pruebas de actor derivado de sesión, estado, matriz de roles y límites del acceso de desarrollo, con el resultado de cada prueba. |
| T004 | Obtener y registrar las confirmaciones de Tajamar para integrar el acceso real. | T001. Puede avanzar por separado del acceso local. | AC-05. Referencia al esquema y mapeo aprobados, al mecanismo y al entorno de pruebas autorizado, sin datos de credenciales. |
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

## Comprobaciones de esta fase

- Rama documental creada desde `dev` con árbol limpio, en `fdae848`. Al preparar la publicación, se verificó la misma base en `origin/dev` y que la rama documental aún carecía de referencia remota.
- Leídos el [README](../../README.md), [AGENTS.md](../../AGENTS.md), la [constitución](../../.specify/memory/constitution.md), la [arquitectura](../../docs/architecture.md), la [guía local](../../docs/desarrollo-local.md), los [acuerdos](../../docs/acuerdos/README.md), la [guía de estilo](../../docs/marca/guia-de-estilo.md) y las dos guías del encargo, de 1 y 9 páginas respectivamente. [Guía de trabajo con IA](<../../docs/guia-trabajar-con-ia (1).pdf>) · [Plan del equipo](<../../docs/plan-completo-15-diciembre (2).pdf>).
- El formato de criterios, relevo y evidencia se contrastó con la [lista de revisión humana](../001-reserva-plaza/checklists/revision-humana.md) y la [verificación de la 001](../001-reserva-plaza/verificacion.md).
- Se comprobaron los enlaces y anclas de los tres documentos, la relación entre criterios, decisiones y tareas, el alcance del diff y `git diff --check`.
- Pruebas de aplicación, SQL Server, SignalR y pantallas. **Planificadas, sin ejecutar en esta fase documental.**

## Revisión humana

- [x] Gabriel aprueba las recomendaciones de D01 a D05. [Decisiones de diseño](spec.md#decisiones-de-diseño).
- [ ] Álvaro revisa el alcance documental, la identidad y los permisos de AC-01 a AC-04 y las condiciones y evidencias previstas para AC-05 y AC-06.
- [ ] Álvaro revisa D01 a D05 y los detalles que quedan por acordar para reservas, conversaciones y moderación.

## Relevo

- **Última tarea terminada** T001, documentación de la 002 con la aprobación de Gabriel de D01 a D05.
- **Siguiente paso** Álvaro revisa el PR documental hacia `dev`. Una vez fusionado el diseño, empezar T002 en la rama descrita en el plan y acordar la identidad común y la matriz de permisos.
- **Bloqueos** La revisión y la fusión del diseño preceden a T002, que debe cerrar el acuerdo de Usuario. La coordinación con Álvaro sobre reservas y conversaciones y los detalles de moderación con el equipo siguen pendientes. T005 y T006 dependen de las confirmaciones de esquema, mecanismo y entorno de T004. El equipo ya dispone de credenciales.
