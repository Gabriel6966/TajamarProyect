# Plan técnico 002. Acceso, administración y moderación

El diseño extiende la aplicación ASP.NET Core, EF Core y SQL Server del equipo. Acceso proporciona a los bloques la identidad y los permisos del actor. Reservas, conversaciones, eventos y hackatones siguen aplicando sus reglas de pertenencia y permisos sobre sus propios recursos. [Arquitectura](../../docs/architecture.md) · [Especificación 002](spec.md).

## Identidad y permisos en el servidor

| Dato o regla | Aplicación en el servidor |
|---|---|
| Identificador del actor | Ambos modos leen el `UsuarioId` interno de la identidad autenticada. El servidor valida por separado los identificadores de recursos o destinatarios. T005 vincula `usuario.idUsuario` con el ID interno según el esquema descrito abajo. |
| Nombre visible | El inicio real guarda el `usuario.nombre` válido del perfil en `UsuarioPrueba.Nombre` y actualiza la cuenta vinculada. Si el perfil carece de nombre válido, se guarda el marcador local «Usuario de Tajamar». El aviso al conductor usa un texto genérico en ese caso. |
| Estado activo | El inicio real exige `usuario.estadoUsuario = true`. La política común consulta `UsuarioPrueba.Activo` en cada operación protegida y para administrar. |
| Rol | El contrato interno conserva Alumno, Profesor y Administrador. Alumno es el rol de partida. En T012, el servidor conserva el rol administrativo validado en `SesionesAcceso.RolAutorizado` tras comprobar el par `3` / `ADMINISTRADOR` en login y perfil activo. [Asignación administrativa](administracion-t012.md#asignación-administrativa-y-decisiones-del-equipo). |

El inicio local del piloto por `/api/desarrollo/sesion` exige `Development`, loopback y una cuenta del piloto activa. Al configurar el acceso real, la aplicación deshabilita esa ruta incluso en `Development`. [Acceso de desarrollo](../../src/Tajamar.Web/Acceso/AccesoDesarrollo.cs) · [Acuerdo de Usuario](../../docs/acuerdos/usuario.md) · [Desarrollo local](../../docs/desarrollo-local.md).

## Confirmaciones para el acceso real

**T004, evidencia manual del 10 de diciembre de 2026.** El profesor indicó la API de pruebas de Tajamar. Una cuenta autorizada de alumno obtuvo un token en Swagger y su perfil respondió HTTP `200`. Se verificó el contrato de prueba, no el inicio de sesión de nuestra aplicación.

1. El servidor de nuestra aplicación llama a `POST /api/Auth/Login` con JSON (`userName` y `password`). La respuesta observada contiene `response` (token), `role` e `idrole`.
2. El servidor llama a `GET /api/Usuarios/Perfil` con la cabecera `Authorization: Bearer <token>`. No se envía un identificador de usuario en la ruta ni en los parámetros. La pantalla de acceso envía la petición a TajaCar. El servidor valida las credenciales con Tajamar y consulta SQL Server.
3. El perfil observado contiene `usuario.idUsuario` (identificador entero de la persona), `usuario.estadoUsuario` (booleano), `usuario.nombre`, rol y matrícula. La autenticación sigue utilizando el identificador y el estado. T008 reutiliza el nombre del mismo perfil para el aviso autorizado.

## Integración T005

Gabriel aprobó el servidor de pruebas como único proveedor, el vínculo de identidad, la sesión SQL revocable y la comprobación con las consultas de reservas y chat. Gabriel confirmó el visto bueno de Adriana a la migración incremental.

1. **Proveedor.** `AccesoTajamar__UrlBase` habilita el acceso real con la URL autorizada. El servidor llama a los dos endpoints de T004 por HTTPS y mantiene el token externo en memoria únicamente durante el intercambio. Un rechazo de autenticación o una cuenta inactiva devuelve `401`. Una respuesta inválida del proveedor o un fallo de disponibilidad devuelve `503`. En ambos casos se deniega el inicio. [API de pruebas de Tajamar](https://apicharlasalumnostajamartesting2026.azurewebsites.net) · [Cliente del servidor](../../src/Tajamar.Web/Acceso/ClienteTajamar.cs).
2. **Identidad.** `UsuariosPrueba.IdUsuarioTajamar` permite nulos y tiene un índice único filtrado. El primer acceso válido crea un `UsuarioId` propio. Los accesos sucesivos recuperan ese vínculo y, si coinciden dos altas, el índice garantiza una sola cuenta. Las filas del piloto conservan sus IDs y el vínculo vacío. Las FK de reservas y chats siguen apuntando a `UsuariosPrueba.Id`. La migración `20261211204424_AccesoRealTajamar` añade el vínculo y `SesionesAcceso`. [Migración](../../src/Tajamar.Web/Datos/Migrations/20261211204424_AccesoRealTajamar.cs).
3. **Sesión.** Por HTTPS, `GET /api/acceso/csrf` devuelve el valor que `POST /api/acceso/sesion` y `DELETE /api/acceso/sesion` requieren en `X-CSRF-TOKEN`. El inicio recibe JSON con `userName` y `password`. Un inicio o cierre correcto devuelve `204`. La cookie `HttpOnly`, `Secure` y `SameSite=Strict` lleva la referencia protegida a una sesión SQL de ocho horas, sin renovación automática. El servidor revoca la sesión al salir. Otra petición o una nueva conexión SignalR con la cookie anterior recibe `401`. Las conexiones que ya estén abiertas se abordan en T007. [Endpoints](../../src/Tajamar.Web/Acceso/AccesoEndpoints.cs) · [Sesión del servidor](../../src/Tajamar.Web/Acceso/AccesoReal.cs).
4. **Consumo.** Las consultas existentes de solicitud y conversación usan el mismo actor interno y mantienen las comprobaciones de titularidad y membresía. La pantalla nativa de T006 consume las rutas de acceso desde el mismo origen y obtiene un valor CSRF para cada inicio o cierre. La comprobación de la administración real corresponde a T012. [Cliente de inicio](../../src/Tajamar.Web/wwwroot/js/login.js) · [Cliente de sesión](../../src/Tajamar.Web/wwwroot/js/sesion.js).

La comprobación manual con la API autorizada de Tajamar se completó el 11 de diciembre de 2026 desde el servidor de nuestra aplicación, en una copia y una base temporales. Se confirmó el login, la consulta del perfil y el rechazo de la sesión anterior después del cierre. Solo se conservaron estados HTTP y el resultado. T004 verificó el contrato en Swagger; la revocación de T005 corresponde a la sesión propia de la aplicación. [Evidencia de T005](tasks.md#comprobaciones-de-t005).

## Secuencia técnica y coordinación

1. **Acceso común.** Definir el punto de acceso a la identidad y las políticas de usuario activo y administrador en `Acceso/`. Conservar el flujo local y comprobar permisos con la matriz de AC-01 a AC-04. Usar Reservas y Conversaciones para verificar que dos módulos reconocen al mismo actor. Gabriel lleva el acuerdo de Usuario y el mapeo al equipo, porque las funcionalidades 003, 004 y 005 consumen la misma identidad. [Módulo de Acceso](../../src/Tajamar.Web/Acceso/README.md).
2. **Acceso real y pantalla.** T005 integra el servidor en `Acceso/`. T006 usa `login.html` en HTML, CSS y JavaScript nativos. El PR #20 conectó la entrada con la portada y «Salir» con el cierre del servidor. T014 comprobó navegación con teclado, mensajes y cierre en la base indicada en su evidencia. [Acuerdo de frontend](../../docs/acuerdos/frontend.md) · [Guía de estilo](../../docs/marca/guia-de-estilo.md).
3. **Desactivación con actividad en curso.** Verificar peticiones HTTP, SignalR y entregas a conexiones abiertas. T008 integra las reglas de reservas y T009 aplica al chat solo los efectos de D03. Revisar cada tarea en su PR y ejecutar las regresiones de la 001. [Integración de T008](#integración-de-la-baja-en-reservas-t008) · [Verificación de la 001](../001-reserva-plaza/verificacion.md).
4. **Moderación y administración.** T010 y T011 cubren las denuncias de mensajes y el bloqueo entre usuarios. T012 y T013 protegen `/admin.html` y las operaciones de cola, detalle y resolución con la política de administrador activo. La interfaz consulta `GET /api/acceso/rol` para mostrar Admin en los menús de escritorio y móvil. La resolución requiere CSRF y el estado se consulta por ID después de recargar. Los permisos de Evento corresponden a su propio módulo. Consultar D05 para acordar cualquier ampliación del panel. [Ruta del panel](../../src/Tajamar.Web/Moderacion/PanelModeracionEndpoints.cs) · [API de denuncias](../../src/Tajamar.Web/Moderacion/AdminDenunciasEndpoints.cs) · [Acuerdo de Evento](../../docs/acuerdos/evento.md).

**Archivos comunes.** Si una tarea requiere una modificación concreta en `Program.cs`, `Datos/`, `DbContext`, migraciones, snapshot, `.csproj`, utilidades de pruebas compartidas u otro archivo común, Gabriel recibe aviso previo con el cambio y su impacto. Las pruebas de la funcionalidad se ubicarán en los archivos dedicados [AccesoTests.cs](../../tests/Tajamar.IntegrationTests/AccesoTests.cs) y [ModeracionTests.cs](../../tests/Tajamar.IntegrationTests/ModeracionTests.cs) cuando corresponda.

**Migraciones.** T005 incorpora la migración del vínculo y las sesiones. En T012, Adriana dio el visto bueno al campo `SesionesAcceso.RolAutorizado` para el rol por sesión. Coordinar con Adriana el orden y la revisión de cambios futuros de SQL Server. [Acuerdo de Usuario](../../docs/acuerdos/usuario.md) · [Plan del equipo](<../../docs/plan-completo-15-diciembre (2).pdf>).

## Integración de la baja en reservas (T008)

1. **Conductor.** Excluir sus trayectos de las búsquedas y listados para solicitar plaza mientras esté inactivo. Quien ya tiene acceso como participante conserva el detalle al que tenía permiso. La API responde `404` ante una nueva solicitud y comprueba la actividad del conductor dentro de la transacción que bloquea el trayecto y guarda la solicitud. Se preservan el trayecto, sus solicitudes y sus plazas ocupadas. [Listado y detalle](../../src/Tajamar.Web/Reservas/TrayectosEndpoints.cs) · [Creación de solicitudes](../../src/Tajamar.Web/Reservas/SolicitudesEndpoints.cs).
2. **Viajero.** Integrar las transiciones en la transacción de T007. Capturar un instante UTC del reloj controlable y acotar a solicitudes propias con `Salida > ahora`. Marcar pendientes como `Retirada` y aceptadas como `Cancelada`. Las plazas libres se deducen de las aceptadas que quedan. El corte de T007 se aplica a partir de la baja cualquiera que sea la hora de salida. [PR de T007](https://github.com/Gabriel6966/TajamarProyect/pull/23).
3. **Concurrencia y verificación.** Ordenar los bloqueos de trayectos y cuenta al aplicar el cambio. Comparar visibilidad, límites temporales, estados y aforo con LocalDB temporal. Cubrir una cuenta de control, ambas ordenaciones con solicitudes en curso, repetición y reversión. Persistir el aviso privado solo para cambios efectivos dentro de la transacción y emitirlo después del commit. Usar el nombre del perfil guardado al iniciar sesión. Si falta, es un marcador o contiene un correo, el aviso genérico omite el nombre y las referencias a la solicitud y el trayecto. La baja opera con los datos locales.
4. **Entrega entre tareas.** T008 identifica exactamente las reservas aceptadas que pasan a `Cancelada` por esa operación. Tras fusionar T008, conectar a T009 con esa lista dentro de la misma transacción, con los trayectos afectados ya bloqueados. T009 puede preparar el contrato con datos de prueba sin depender de un cambio de aforo. El plazo de 24 horas pertenece a su propio flujo.

## Verificación prevista

- **Acceso común.** Pruebas de integración de identidad, estado, permisos con los tres roles, peticiones directas a la API y límites del inicio local. Comprobar el resultado y la ausencia de cambios persistidos en las operaciones denegadas.
- **Acceso real.** AC-05 tiene pruebas automatizadas con Tajamar simulado y una comprobación anterior con cuenta autorizada. AC-06 tiene evidencia de Chrome en la pantalla nativa y la portada. Las ejecuciones se registran por base y entorno, sin valores de credenciales. [Evidencia de AC-05](tasks.md#comprobaciones-de-t005) · [Recorrido de AC-06](verificacion-t014.md#pantalla-de-acceso-en-chrome).
- **Actividad abierta.** Para AC-07 a AC-09, usar una sesión y un chat abiertos antes del cambio de estado. Comprobar una nueva petición, envío, recepción, reconexión, lectura del historial y comparación de solicitudes y aforo antes y después, de acuerdo con las decisiones aprobadas.
- **Moderación.** Comprobar la cola de denuncias, el efecto de bloquear y desbloquear y las acciones del panel con cada rol. Usar SQL Server de pruebas para los cambios persistidos y ejecutar la regresión de 001. Registrar los comandos y sus resultados como en la [guía local](../../docs/desarrollo-local.md) y el [relevo del piloto](../001-reserva-plaza/tasks.md).

## Hitos posteriores

| Hito | Dependencia |
|---|---|
| Valoraciones | Trayectos finalizados y reglas de participación de movilidad acordadas con Álvaro. |
| Alertas de búsquedas guardadas | Publicación y búsqueda de trayectos de la 005. El canal y la entrega de avisos se acuerdan con Adriana si se reutiliza el bloque de notificaciones. |

## Ramas y relevo

El acceso real, el panel de denuncias y la verificación T014 del alcance técnico se fusionaron en `dev`. La evidencia de T014 corresponde a `220b789` con Tajamar simulado para la ejecución integrada. Los cambios de documentación siguen el mismo flujo de revisión hacia `dev`. D05 conserva su alcance pendiente. [Guía de trabajo con IA](<../../docs/guia-trabajar-con-ia (1).pdf>) · [Tareas y relevo](tasks.md).
