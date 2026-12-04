# Cómo retomar el trabajo en Tajamar

Empieza por el [README](README.md) para entender el producto. Lee los [acuerdos de trabajo](.specify/memory/constitution.md) y la [arquitectura](docs/architecture.md). La descripción del PR debe identificar la carpeta de la funcionalidad. Dentro de ella, lee `spec.md`, `plan.md`, `tasks.md` y la lista de revisión humana, en ese orden.

## Primer relevo

El piloto es [Solicitar y aceptar una plaza](specs/001-reserva-plaza/spec.md). El [plan](specs/001-reserva-plaza/plan.md) describe la solución propuesta y las [tareas](specs/001-reserva-plaza/tasks.md) indican por dónde continuar.

- **Diseño del piloto.** El PR #1 de `spec/001-reserva-plaza` se fusionó en `main`. El equipo creó `dev` desde esa fusión. La [lista de revisión](specs/001-reserva-plaza/checklists/revision-humana.md) recoge los criterios AC-01 a AC-09.
- **Implementación y relevo.** Quien inicia el piloto se encarga de T001 en `feat/001-reserva-plaza`, que parte de `dev`. Cuando retomes el piloto, continúa en esa misma rama y en su PR hacia `dev`. Consulta la primera tarea pendiente y las pruebas registradas en `tasks.md`. El PR enlaza el diseño (#1) y lo revisa otra persona antes de fusionarlo.
- **Al dejar trabajo a medias.** En la rama de la funcionalidad, anota en `tasks.md` la última tarea terminada, el resultado real de las pruebas, el siguiente paso y cualquier bloqueo. Un resultado previsto y una prueba ejecutada deben poder distinguirse.
- **Si surge una duda de producto.** Cita el escenario afectado, presenta al equipo las opciones y recomienda una con su motivo. Continúa por las tareas independientes. Incorpora la respuesta en la especificación y sométela a revisión si modifica el diseño aprobado.

Las siguientes ramas de trabajo parten de `dev`, la rama predeterminada. Se revisan y se fusionan mediante un PR hacia `dev`. Al terminar el proyecto, el equipo abre el PR final de `dev` a `main`.

## Usar otra IA

La configuración compartida usa Spec Kit 1.4.5 con la integración `none`. Los documentos se pueden leer y revisar directamente. Si tu herramienta no abre esta guía por sí sola, indícale «Lee AGENTS.md y retoma la funcionalidad 001 desde la última tarea pendiente».

Para usar los comandos del asistente en tu copia local, instala la versión compartida con `uv tool install specify-cli==1.4.5`, ejecuta `specify integration switch <clave>` (por ejemplo `codex` o `claude`) y abre el asistente desde la raíz. Antes de preparar el commit, ejecuta `specify integration switch none` y revisa `specify integration status` y `git diff`. Versiona los documentos del equipo y conserva la configuración neutral en Git.

Al cambiar de rama o abrir una terminal PowerShell, selecciona el piloto desde la raíz con estos comandos.

```powershell
$env:SPECIFY_FEATURE_DIRECTORY = 'specs/001-reserva-plaza'
./.specify/scripts/powershell/check-prerequisites.ps1 -RequireTasks -IncludeTasks -Json
```

La salida debe señalar la carpeta `001-reserva-plaza` e incluir `tasks.md`. El selector que Spec Kit guarda en `.specify/feature.json` es local a la copia. [Guía de equipos con distintos asistentes](https://github.github.io/spec-kit/integrations/index.html#working-in-a-team).
