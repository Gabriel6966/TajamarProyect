# Principios de trabajo del proyecto Tajamar

La versión inicial 1.0.0 de estos acuerdos se incorporó con el PR de diseño #1. Las revisiones quedan registradas en GitHub.

## I. Reglas de negocio revisables

Cada funcionalidad describe quién puede actuar, qué cambia y qué puede observarse. El equipo conserva los acuerdos en el repositorio. Cuando una decisión de producto esté abierta, la persona o el asistente que la detecte expone las opciones y recomienda una. El equipo decide antes de implementar el comportamiento afectado.

## II. Ramas y revisión humana

`dev` es la rama predeterminada. Cada rama de trabajo parte de `dev` y se fusiona en ella mediante un PR aprobado por un compañero distinto del autor. Al terminar el proyecto, el equipo presenta el PR final de `dev` a `main`.

El diseño del piloto entró en `main` con el PR #1, antes de crear `dev`. La implementación se entrega en un segundo PR, de `feat/001-reserva-plaza` a `dev`. Quien inicia el piloto toma T001 y documenta sus resultados para que el resto del equipo pueda continuar en la misma rama y el mismo PR.

## III. Relevo entre personas y asistentes

Las decisiones comunes viven en [la arquitectura](../../docs/architecture.md) y las específicas en la carpeta de cada funcionalidad. [AGENTS.md](../../AGENTS.md) permite localizar los documentos con una sesión nueva. Al entregar una tarea se registra lo comprobado, lo pendiente y el próximo paso. Las aprobaciones corresponden a revisores humanos.

## IV. Datos y permisos verificables

El servidor valida la identidad activa y los permisos para cada operación. SQL Server preserva la capacidad y la unicidad de las reservas ante operaciones simultáneas. Las pruebas del piloto usan usuarios ficticios y reproducen la disputa por la última plaza contra SQL Server. La aplicación facilita a cada usuario únicamente los mensajes e historiales a los que tiene acceso.

## Cambios de acuerdos

Un cambio transversal presenta en su PR el motivo y las funcionalidades afectadas. Una decisión nueva sobre una funcionalidad actualiza su especificación y los criterios correspondientes. El siguiente compañero debe poder reconstruir la decisión desde la rama revisada.
