# Plan técnico 002. Acceso, administración y moderación

El diseño extiende la aplicación ASP.NET Core, EF Core y SQL Server del equipo. Acceso proporciona a los bloques la identidad y los permisos del actor. Reservas, conversaciones, eventos y hackatones siguen aplicando sus reglas de pertenencia y permisos sobre sus propios recursos. [Arquitectura](../../docs/architecture.md) · [Especificación 002](spec.md).

## Identidad y permisos en el servidor

| Dato o regla | Base actual y propuesta para revisar |
|---|---|
| Identificador del actor | El piloto obtiene el identificador de la identidad autenticada con `AccesoDesarrollo.ObtenerUsuarioId`. La interfaz interna común conserva esa regla. El servidor obtiene el actor de la sesión y valida por separado otros identificadores que señalen un recurso o destinatario. Con Tajamar se confirma el tipo de la clave real y su relación con el identificador que consumen los demás bloques. |
| Nombre visible | `UsuarioPrueba` ya tiene `Nombre`. El origen del nombre de la identidad real se confirma con el esquema. |
| Estado activo | En local se consulta `UsuarioPrueba.Activo`. El acuerdo recoge `ESTADO = 1` para Tajamar. Verificar su origen y mapeo al integrar. La política de usuario activo se aplica a operaciones protegidas y también es requisito para administrar. |
| Rol | El acuerdo propone incorporar Alumno, Profesor y Administrador a la identidad interna. Los permisos se resuelven en el servidor a partir de un origen autorizado. Un rol enviado por el cliente o sin mapeo confirmado no concede permisos de administración. |

Mantener el contrato de acceso local del piloto mientras se ratifica el acuerdo de Usuario. Hoy el inicio local por `/api/desarrollo/sesion` usa `AccesoDesarrollo` y está limitado a `Development` y loopback. Para las comprobaciones locales se reutilizarán los datos y la infraestructura de pruebas existentes. [Acceso de desarrollo](../../src/Tajamar.Web/Acceso/AccesoDesarrollo.cs) · [Acuerdo de Usuario](../../docs/acuerdos/usuario.md) · [Desarrollo local](../../docs/desarrollo-local.md).

## Confirmaciones para el acceso real

| Pendiente con Tajamar | Qué debe quedar registrado antes de implementar el acceso real |
|---|---|
| Esquema e identidad | Definición y claves de `USUARIOSTAJAMAR`, `ROLESCHARLASTAJAMAR`, `CURSOSTAJAMAR` y `CURSOSUSUARIOSTAJAMAR`, incluyendo tipo del identificador de usuario, origen del estado y correspondencia de roles. |
| Validación y sesión | Mecanismo que valida las credenciales, qué representa el hash mencionado en el acuerdo y qué permite el mecanismo al iniciar, cerrar o revocar una sesión. El contrato de arranque y cierre del acceso real se concreta con esa información. |
| Entorno de pruebas | Confirmación de un entorno separado, autorizado para validar el flujo y con datos de pruebas. |

La disponibilidad de usuario y contraseña ya está confirmada. La evidencia de las confirmaciones pendientes se documentará sin sus valores ni otros secretos. [Acuerdo de Usuario](../../docs/acuerdos/usuario.md).

## Secuencia técnica y coordinación

1. **Acceso común.** Definir el punto de acceso a la identidad y las políticas de usuario activo y administrador en `Acceso/`. Conservar el flujo local y comprobar permisos con la matriz de AC-01 a AC-04. Usar Reservas y Conversaciones para verificar que dos módulos reconocen al mismo actor. Gabriel lleva el acuerdo de Usuario y el mapeo al equipo, porque las funcionalidades 003, 004 y 005 consumen la misma identidad. [Módulo de Acceso](../../src/Tajamar.Web/Acceso/README.md).
2. **Acceso real y pantalla.** Con las confirmaciones registradas, implementar el acceso en `Acceso/` y conectar `login.html`. Coordinar con David la integración de la plantilla, el uso de la API compartida y los estados de éxito y error. Verificar navegación con teclado, mensajes y cierre de sesión según la especificación. [Pantalla de acceso](../../src/Tajamar.Web/wwwroot/login.html) · [Acuerdo de frontend](../../docs/acuerdos/frontend.md) · [Guía de estilo](../../docs/marca/guia-de-estilo.md).
3. **Desactivación con actividad en curso.** Aplicar D01 a D03 tras la revisión del diseño y verificar peticiones HTTP, SignalR y entregas a conexiones abiertas. Coordinar con Álvaro los casos que requieran intervención en reservas y los efectos sobre conversaciones. Comprobar la conservación de plazas, membresías e historiales con los escenarios y las pruebas de regresión de la 001. [Plan de la reserva](../001-reserva-plaza/plan.md) · [Verificación de la 001](../001-reserva-plaza/verificacion.md).
4. **Moderación y administración.** Acordar con el equipo el efecto del bloqueo en cada flujo directo y las acciones permitidas según D04 y D05. Llevar denuncias, bloqueos y operaciones administrativas a `Moderacion/`. Aplicar la política de administrador a cada operación del panel. Con David, conectar `admin.html` a las acciones autorizadas. Con Adriana, cerrar el alcance de las operaciones sobre eventos. Las rutas y modelos del README de Moderación son propuestas. [Módulo de Moderación](../../src/Tajamar.Web/Moderacion/README.md) · [Panel](../../src/Tajamar.Web/wwwroot/admin.html) · [Acuerdo de Evento](../../docs/acuerdos/evento.md).

**Archivos comunes.** Si una tarea requiere una modificación concreta en `Program.cs`, `Datos/`, `DbContext`, migraciones, snapshot, `.csproj`, utilidades de pruebas compartidas u otro archivo común, Gabriel recibe aviso previo con el cambio y su impacto. Las pruebas de la funcionalidad se ubicarán en los archivos dedicados [AccesoTests.cs](../../tests/Tajamar.IntegrationTests/AccesoTests.cs) y [ModeracionTests.cs](../../tests/Tajamar.IntegrationTests/ModeracionTests.cs) cuando corresponda.

**Migraciones.** Si se aprueba persistir `Rol` u otro dato de la 002, acordar con Adriana el turno y la revisión de las entidades y los cambios de SQL Server. La propuesta de incluir `Rol` en la migración de `Evento` se debe conciliar con la secuencia de migraciones del plan del equipo. Se genera una migración a la vez. [Acuerdo de Usuario](../../docs/acuerdos/usuario.md) · [Plan del equipo](<../../docs/plan-completo-15-diciembre (2).pdf>).

## Verificación prevista

- **Acceso común.** Pruebas de integración de identidad, estado, permisos con los tres roles, peticiones directas a la API y límites del inicio local. Comprobar el resultado y la ausencia de cambios persistidos en las operaciones denegadas.
- **Acceso real.** Prueba funcional en el entorno autorizado y recorrido de `login.html`. Registrar el entorno, el resultado y los criterios comprobados sin valores de credenciales.
- **Actividad abierta.** Para AC-07 a AC-09, usar una sesión y un chat abiertos antes del cambio de estado. Comprobar una nueva petición, envío, recepción, reconexión, lectura del historial y comparación de solicitudes y aforo antes y después, de acuerdo con las decisiones aprobadas.
- **Moderación.** Comprobar la cola de denuncias, el efecto de bloquear y desbloquear y las acciones del panel con cada rol. Usar SQL Server de pruebas para los cambios persistidos y ejecutar la regresión de 001. Registrar los comandos y sus resultados como en la [guía local](../../docs/desarrollo-local.md) y el [relevo del piloto](../001-reserva-plaza/tasks.md).

## Hitos posteriores

| Hito | Dependencia |
|---|---|
| Valoraciones | Trayectos finalizados y reglas de participación de movilidad acordadas con Álvaro. |
| Alertas de búsquedas guardadas | Publicación y búsqueda de trayectos de la 005. El canal y la entrega de avisos se acuerdan con Adriana si se reutiliza el bloque de notificaciones. |

## Ramas y relevo

La rama `docs/002-especificacion` recoge la aprobación de Gabriel de D01 a D05. El PR documental hacia `dev` tiene a Álvaro como revisor previsto. Tras revisar y fusionar el diseño, `feat/002-acceso-usuarios` partirá del `dev` actualizado y T002 acordará la identidad común y la matriz de permisos. El futuro PR de implementación tendrá como destino `dev` y enlazará esta carpeta con los criterios y sus evidencias. [Guía de trabajo con IA](<../../docs/guia-trabajar-con-ia (1).pdf>) · [Tareas y relevo](tasks.md).
