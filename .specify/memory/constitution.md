# Principios de trabajo del proyecto Tajamar

Versión propuesta 1.0.0 para el primer PR de diseño. La aprobación queda registrada en GitHub.

## I. Reglas de negocio revisables

Cada funcionalidad describe quién puede actuar, qué cambia y qué puede observarse. El equipo conserva los acuerdos en el repositorio. Cuando una decisión de producto esté abierta, la persona o el asistente que la detecte expone las opciones y recomienda una. El equipo decide antes de implementar el comportamiento afectado.

## II. Ramas y revisión humana

La rama principal es `main`. Cada cambio se prepara en una rama propia y entra mediante un PR aprobado por un compañero distinto del autor. Para el piloto hay dos PR sucesivos. El primero fija la especificación, el diseño, las tareas y los criterios de aceptación. Después de su fusión, otro integrante crea la rama de implementación desde la nueva `main` y presenta las pruebas en el segundo PR.

## III. Relevo entre personas y asistentes

Las decisiones comunes viven en [la arquitectura](../../docs/architecture.md) y las específicas en la carpeta de cada funcionalidad. [AGENTS.md](../../AGENTS.md) permite localizar los documentos con una sesión nueva. Al entregar una tarea se registra lo comprobado, lo pendiente y el próximo paso. Las aprobaciones corresponden a revisores humanos.

## IV. Datos y permisos verificables

El servidor valida la identidad activa y los permisos para cada operación. SQL Server preserva la capacidad y la unicidad de las reservas ante operaciones simultáneas. Las pruebas del piloto usan usuarios ficticios y reproducen la disputa por la última plaza contra SQL Server. La aplicación facilita a cada usuario únicamente los mensajes e historiales a los que tiene acceso.

## Cambios de acuerdos

Un cambio transversal presenta en su PR el motivo y las funcionalidades afectadas. Una decisión nueva sobre una funcionalidad actualiza su especificación y los criterios correspondientes. El siguiente compañero debe poder reconstruir la decisión desde la rama revisada.
