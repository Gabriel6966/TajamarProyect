# T002. Identidad interna y permisos

**Estado** Matriz aprobada por Gabriel. Acuerdo transversal pendiente de revisión del equipo.

Acceso identifica al actor y comprueba su estado. Cada módulo aplica además las reglas de la operación, como la titularidad de una reserva o la pertenencia a un chat. El diseño de la 002 y D01 a D05 están en `dev` desde el PR #8. [Especificación 002](spec.md) · [Acuerdo de Usuario](../../docs/acuerdos/usuario.md) · [Estado de los acuerdos](../../docs/acuerdos/README.md).

## Contrato mínimo del servidor

| Campo | Qué representa | Origen en el piloto y estado del acuerdo |
|---|---|---|
| `Id` | Identificador estable de la cuenta entre sesiones y módulos. Se usa para las referencias de propietario, autor, miembro o destinatario. | Gabriel confirma `int` para el `UsuarioId` interno compartido. El piloto ya usa el `Id` entero de `UsuarioPrueba`. Se propone conservar esos identificadores en desarrollo. T004 debe confirmar el tipo externo y su correspondencia con el ID interno. |
| `Nombre` | Nombre que un módulo puede mostrar cuando la vista está autorizada. | En el piloto sale de `UsuarioPrueba.Nombre`. Los permisos se evalúan con el identificador, el estado, el rol cuando corresponda y las relaciones del recurso. |
| `Activo` | Estado de la cuenta utilizado al autorizar operaciones protegidas. | En el piloto se consulta `UsuarioPrueba.Activo` en la base. El acuerdo recoge `ESTADO = 1` para Tajamar. El origen y el mapeo reales quedan pendientes de T004. |
| `Rol` | Alumno, Profesor o Administrador para los permisos que exigen un rol. Alumno es el rol de partida para el alcance actual. Los permisos de administrador requieren una asignación explícita por separado. | Se propone obtenerlo de datos controlados por el servidor, con `UsuarioPrueba.Rol` como opción para desarrollo. El equipo debe acordar el origen y la asignación en desarrollo. El origen y el mapeo de roles de Tajamar quedan para T004. |

En `Development`, el inicio de sesión local recibe un `UsuarioId` de prueba desde el mismo equipo. Tras comprobar la cuenta activa, `AccesoDesarrollo` emite una identidad autenticada con `NameIdentifier`. En las operaciones protegidas, la política consulta el estado de la cuenta y Reservas y Conversaciones obtienen el actor con `AccesoDesarrollo.ObtenerUsuarioId`. Los identificadores que aporta el cliente pueden designar un recurso o destinatario. El servidor obtiene siempre al actor de la sesión autenticada. [Acceso de desarrollo](../../src/Tajamar.Web/Acceso/AccesoDesarrollo.cs) · [Modelo del piloto](../../src/Tajamar.Web/Reservas/Trayecto.cs) · [Arranque y rutas](../../src/Tajamar.Web/Program.cs).

## Matriz de permisos

Gabriel aprueba la matriz de T002. Queda la revisión del equipo. La 001 ya comprueba actividad, titularidad y membresía. Cada operación protegida requiere una cuenta autenticada y activa. Una acción con requisito de rol exige un rol reconocido y autorizado en el servidor. [Principios del proyecto](../../.specify/memory/constitution.md) · [Alcance del producto](../../README.md) · [AC-01 a AC-03 de la 002](spec.md#criterios-de-aceptación).

| Operación | Anónimo | Inactivo, cualquier rol | Alumno activo | Profesor activo | Administrador activo | Condición del recurso y estado del acuerdo |
|---|---|---|---|---|---|---|
| Buscar trayectos o solicitar una plaza | Denegar | Denegar | Según reglas del trayecto | Según reglas del trayecto | Según reglas del trayecto | Vigente en la 001. La búsqueda aplica su visibilidad y la solicitud requiere un viaje disponible de otra persona y las condiciones de la reserva. |
| Consultar o resolver una solicitud | Denegar | Denegar | Según titularidad | Según titularidad | Según titularidad | Vigente en la 001. Conductor y solicitante consultan. El conductor titular acepta o rechaza. El viajero titular retira o cancela cuando el estado lo permite. |
| Leer, escribir o recibir en una conversación | Denegar | Denegar | Según membresía | Según membresía | Según membresía | Vigente en la 001. Se requiere pertenecer al chat. La escritura necesita una conversación abierta. La entrega en tiempo real se dirige a miembros activos. |
| Publicar un evento o hackatón | Denegar | Denegar | Permitir con validaciones | Permitir con validaciones | Permitir con validaciones | El README permite publicar a cualquier usuario registrado y activo. Cada módulo valida los datos y registra al creador desde la sesión. |
| Editar o cancelar un evento | Denegar | Denegar | Solo si es creador | Solo si es creador | Solo si es creador | Decisión de Gabriel. El `UsuarioId` del actor debe coincidir con `CreadorId`, incluido cuando el actor es administrador. |
| Registrar asistencia, consultar la agenda personal o entrar en un equipo | Denegar | Denegar | Según reglas del módulo | Según reglas del módulo | Según reglas del módulo | Alcance del producto. La asistencia y la agenda se vinculan al actor. Al entrar en un equipo se aplican capacidad y pertenencia única por hackatón. |
| Consultar equipos públicos | Denegar | Denegar | Permitir | Permitir | Permitir | Decisión de Gabriel. Son visibles para cuentas con sesión iniciada y activa. Consultarlos no requiere pertenecer al equipo. |
| Ejecutar acciones administrativas expresamente acordadas | Denegar | Denegar | Denegar | Denegar | Permitir acciones acordadas | AC-03 exige administrador activo con asignación explícita. D05 deja por concretar el catálogo y, cuando dependa de Tajamar, su origen. |
| Ejecutar una acción cuyo permiso sigue abierto | Denegar | Denegar | Denegar | Denegar | Denegar | Denegación por defecto en la matriz aprobada por Gabriel hasta que el equipo acuerde el permiso. |

La pertenencia a un recurso se comprueba por `Id` también cuando el actor es administrador. Se propone conservar las operaciones vigentes del piloto que solo requieren usuario activo y autorización sobre el recurso mientras se acuerda cómo asignar `Rol` a los datos de desarrollo. Si una operación requiere un rol, se deniega cuando el servidor carece de un rol reconocido para el actor. [Reserva de plaza](../001-reserva-plaza/spec.md) · [Coche compartido](../005-coche-compartido/spec.md) · [Acuerdo de Evento](../../docs/acuerdos/evento.md).

## Consumidores y coordinación

| Módulo | Campos que consume | Qué acordar y con quién |
|---|---|---|
| Acceso y Moderación | `Id` del actor o del objetivo autorizado, `Activo` y `Rol` para aplicar las políticas. `Nombre` en las vistas aprobadas. | Gabriel lleva al equipo el contrato, el origen de los roles de desarrollo y la matriz. El catálogo de acciones de moderación se concreta en sus tareas posteriores. |
| Eventos, Agenda y Notificaciones | `Id` al asociar creador, asistencia, agenda y destinatarios autorizados. `Activo` para operar y `Rol` donde se acuerde un permiso explícito. `Nombre` si la vista autorizada lo necesita. | Adriana revisa el uso de `CreadorId` para editar y cancelar y el alcance de otras acciones. Si se ratifica guardar `Rol`, coordinar con ella la propuesta que lo sitúa junto a la migración de Evento. |
| Hackatones, Equipos y Asistente | `Id` para creador, miembro y contexto de la consulta. `Activo` en operaciones protegidas, incluida la consulta de equipos públicos, `Nombre` de presentación y `Rol` solo en permisos acordados. | David valida los datos que necesitan equipos y asistente y qué información devuelve la API a la interfaz. |
| Reservas y trayectos | `Id` de conductor, viajero, titular o destinatario de avisos y `Activo` para operar. `Nombre` para la presentación autorizada del conductor cuando proceda. Los permisos de la 001 se resuelven por la relación con el trayecto. | Álvaro comprueba que las referencias de la 001 y la 005 siguen usando la misma identidad y que la desactivación respeta las reservas y el aforo. |
| Conversaciones y SignalR | `Id` para autor, miembro y destinatario. `Activo` al autorizar el acceso y filtrar entregas. La pertenencia y el estado del chat deciden lectura y escritura. | Álvaro valida el uso de la misma identidad en HTTP, conexiones y entregas, y la compatibilidad con los privados y los grupos existentes. |
| Frontend | `Nombre` y la información de sesión y permisos que autorice el contrato de la API. Las operaciones se autorizan en el servidor. | David coordina qué necesita la interfaz de acceso, administración y los módulos que consumen la API. Quedan por acordar con él los detalles de Angular. |

### D01 a D03 en reservas y chat

- **D01.** Desde la siguiente comprobación posterior a la desactivación, se deniega el acceso de la cuenta. El cierre y la revocación dependen de lo que permita el mecanismo. Hoy el hub exige usuario activo al conectar y cierra al caducar la autenticación. Los avisos y los eventos de nuevos mensajes filtran destinatarios activos. T007 comprobará el caso de la sesión y la conexión que ya estaban abiertas. [Arranque y rutas](../../src/Tajamar.Web/Program.cs) · [Entregas de SignalR](../../src/Tajamar.Web/Reservas/ActualizacionesReservas.cs).
- **D02.** La desactivación conserva el estado de las solicitudes y reservas y el aforo. Álvaro y Gabriel deben concretar el flujo de revisión de casos que requieran intervención. T008 verificará la conservación de estado y plazas. [Decisión aprobada](spec.md#decisiones-de-diseño).
- **D03.** La desactivación conserva membresías e historiales. La cuenta inactiva pierde lectura, envío y recepción. Los demás miembros conservan el acceso que les corresponde. T009 comprobará el historial, los mensajes y las entregas con la conexión ya abierta. [Acceso a conversaciones](../../src/Tajamar.Web/Conversaciones/ConversacionesEndpoints.cs) · [Decisión aprobada](spec.md#decisiones-de-diseño).

## Pruebas propuestas para T003

Casos previstos para el acceso de desarrollo. Reutilizar la infraestructura y los datos de la 001, con roles controlados por el servidor según lo que apruebe el equipo. Registrar respuesta y efectos persistidos, además del criterio que demuestra cada caso. [Pruebas del piloto](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.cs) · [Guía de desarrollo local](../../docs/desarrollo-local.md).

| Criterio de la 002 | Caso positivo | Casos negativos y qué observar |
|---|---|---|
| AC-01. Actor común | Con una sola sesión válida, solicitar plaza y enviar un mensaje en el privado abierto por la solicitud. Comprobar que `ViajeroId` y `AutorId` coinciden con la cuenta autenticada. | Llamar a ambas operaciones sin sesión y comprobar la denegación sin escrituras. En una petición autenticada que incluya otro identificador como actor, comprobar que el actor sigue siendo el de la sesión o que la petición se rechaza sin cambios. |
| AC-02. Estado activo | Iniciar sesión local como usuario activo y realizar una lectura y una acción para las que tiene permiso sobre el recurso. | Intentar iniciar sesión como inactivo. Abrir una sesión autorizada, desactivar esa cuenta y repetir con la sesión previa una lectura y una escritura protegidas. Cubrir también el administrador inactivo. Comprobar que se deniega el acceso a los datos y que los registros afectados conservan su estado. |
| AC-03. Rol y recurso | Alumno y profesor activos realizan una acción ordinaria para la que son titulares o miembros. Un administrador activo accede a una operación HTTP de prueba protegida por la política de administrador. | Llamar a la misma operación protegida con alumno, profesor, un administrador inactivo y una identidad sin rol reconocido. Comprobar la denegación, también si un alumno presenta un rol distinto en la petición. Comprobar que un administrador activo ajeno a una reserva o conversación protegida tampoco adquiere acceso por su rol. |

La prueba de la política administrativa pertenece a T003. Los recorridos del panel y las comprobaciones de desactivación con SignalR abierto corresponden a sus tareas posteriores. En T002 las pruebas quedan propuestas para revisión. [Plan técnico](plan.md) · [Tareas de la 002](tasks.md).

## Decisiones que Gabriel lleva al equipo

1. **Identidad en desarrollo.** Revisar con el equipo el contrato con `UsuarioId` interno de tipo `int`, dónde se lee `Rol` y cómo se aplica Alumno como rol de partida y la asignación explícita de permisos de administrador. Se recomienda partir de `UsuarioPrueba` como propone el acuerdo, porque los módulos ya comparten su identificador.
2. **Límites de los permisos.** Revisar la matriz aprobada por Gabriel con los responsables de Evento y Equipos, incluida la edición y cancelación solo por el creador y la consulta de equipos públicos con sesión activa. Queda por acordar el catálogo de acciones administrativas. [Acuerdo de Evento](../../docs/acuerdos/evento.md).
3. **Datos por módulo.** Validar con Adriana, David y Álvaro la identidad que consume cada bloque y qué campos deben llegar a las pantallas. Con David queda por revisar la integración del frontend. Los detalles de intervención y comprobación de D01 a D03 se coordinan en sus tareas con el alcance ya aprobado. [Acuerdo de frontend](../../docs/acuerdos/frontend.md).

El esquema y el tipo de ID externo, su correspondencia con el ID interno, el origen y mapeo de roles y estado, la validación de credenciales y el entorno de pruebas quedan para T004. T002 se cierra con el acuerdo de Usuario y la matriz aprobados por el equipo. [Confirmaciones pendientes](plan.md#confirmaciones-para-el-acceso-real) · [Relevo](tasks.md#relevo).
