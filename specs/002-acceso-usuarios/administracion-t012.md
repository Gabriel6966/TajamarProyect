# T012 · Administración de denuncias

La rama `codex/002-t012-administracion` parte de `origin/dev` en `9e075c74ccc122b88f094c23a4666d7a8b60da62`, que incluye la fusión de T011. D05 autoriza consultar y resolver denuncias de mensajes de T010. La interfaz administrativa corresponde a T013. [PR #34](https://github.com/Gabriel6966/TajamarProyect/pull/34) · [Especificación 002](spec.md#criterios-de-aceptación) · [Contrato de T010](denuncias-t010.md).

## Contrato de administración

Las tres rutas exigen una sesión autenticada con rol interno **Administrador** y una cuenta que siga activa. Las solicitudes sin sesión reciben `401`; las cuentas autenticadas sin permiso, `403`. El servidor obtiene al operador de la identidad autenticada y evita conservar las respuestas de administración en caché.

| Operación | Resultado |
| --- | --- |
| `GET /api/admin/denuncias?despuesDeId=<id>` | Página ordenada por identificador ascendente de hasta 20 denuncias **Pendiente**. Devuelve `denuncias` con `id`, `categoria`, `creadaEn` y `estado`, más `siguienteCursorId` para continuar. Omitir el cursor para la primera página. |
| `GET /api/admin/denuncias/{id}` | Datos de la denuncia, su comentario y `mensaje` con `id`, `texto` y `enviadoEn`. Devuelve `404` para una denuncia inexistente. Admite consultar el estado **Resuelta** tras recargar. |
| `PUT /api/admin/denuncias/{id}/resolucion` | Petición sin cuerpo. Con cookie exige `X-CSRF-TOKEN`. Pasa de **Pendiente** a **Resuelta** y devuelve `200` con `id` y `estado`. Repetirla devuelve el mismo estado. Un ID inexistente devuelve `404`. |

Los códigos de categoría son `acoso-o-insultos`, `spam` y `otro`, los mismos de T010. El detalle se limita al mensaje referenciado y al motivo de esa denuncia. El módulo de conversaciones conserva su autorización por membresía. Al resolver queda guardado el estado de la denuncia y el registro de aplicación identifica la transición efectiva por ID de denuncia, ID interno del administrador e instante UTC. El texto y el comentario quedan fuera de ese registro.

## Asignación administrativa y decisiones del equipo

- Gabriel confirmó que, para la misma cuenta en Swagger de pruebas, el login devuelve `idrole = 3` y `role = ADMINISTRADOR`, y `GET /api/Usuarios/Perfil` devuelve un `usuario.idUsuario` válido, `usuario.estadoUsuario = true` y `usuario.idRole = 3` con `usuario.role = ADMINISTRADOR`. Los campos de curso pueden valer `0` en ese perfil. El servidor vincula a la persona con `idUsuario`. El OpenAPI público anuncia la operación y la confirmación del ejemplo autenticado procede de Gabriel. [Acuerdo de Usuario](../../docs/acuerdos/usuario.md#confirmaciones-de-tajamar-para-t004) · [OpenAPI de pruebas de Tajamar](https://apicharlasalumnostajamartesting2026.azurewebsites.net/swagger/v1/swagger.json).
- Gabriel aprobó que ese par, confirmado en el login y el perfil obtenidos directamente por el servidor, habilite el rol interno **Administrador** para una cuenta activa. El identificador de persona sale de `usuario.idUsuario`. Una sesión anterior o una respuesta con rol ausente, inválido o discrepante conserva **Alumno** como rol de partida.
- Gabriel confirmó el visto bueno verbal de Adriana a `SesionesAcceso.RolAutorizado`. La migración `20261214205843_AnadirRolAutorizadoASesionesAcceso` añade el campo con Alumno como valor para las sesiones existentes. La cookie lleva la referencia protegida y el servidor reconstruye el rol desde la sesión SQL vigente. Las rutas administrativas comprueban además que la cuenta local sigue activa. Cerrar sesión revoca esa sesión y la baja de la cuenta revoca todas las suyas. [Migración de EF Core](../../src/Tajamar.Web/Datos/Migrations/20261214205843_AnadirRolAutorizadoASesionesAcceso.cs) · [Identidad y permisos](identidad-y-permisos.md#contrato-mínimo-del-servidor).
- El esquema de denuncias guarda el estado. Si el equipo necesita consultar quién resolvió y cuándo directamente en SQL, se propone incorporar `ResueltaPorId int NULL` con referencia a `UsuariosPrueba` y `ResueltaEn datetimeoffset NULL`, ambos escritos en la misma transición. Los nulos conservan los registros anteriores. El equipo debe revisar ese cambio con Adriana antes de añadir la migración.
- D01 a D03 y T007 a T009 fijan qué ocurre tras la baja y ya tienen una operación interna. Gabriel confirmó que la futura acción de T012 invocará esa operación interna. D05 conserva pendiente el alcance de las cuentas sobre las que puede actuar un administrador y las acciones de eventos que se acuerden con Adriana. La edición y la cancelación de eventos siguen reservadas al creador conforme al acuerdo actual. [Decisiones D01 a D05](spec.md#decisiones-de-diseño) · [Acuerdo de Evento](../../docs/acuerdos/evento.md).

## Comprobación con la cuenta real

La comprobación se ejecutó en TajaCar por HTTPS local, con la API autorizada de pruebas de Tajamar y una base LocalDB temporal migrada. El inicio de sesión devolvió `204`, `GET /api/admin/denuncias` devolvió `200` y el cierre de sesión devolvió `204`. Al repetir la consulta reutilizando la sesión anterior, el servidor devolvió `401`. Se eliminó la base temporal al terminar.

## Relevo para T013

`src/Tajamar.Web/wwwroot/admin.html` es un marcador sin contenido. Ya hay enlaces de escritorio `#nav-admin-link` en Inicio, Mi agenda, Calendario, Chat, Evento, Hackatón y Trayectos. Gabriel ya entregó la captura de Stitch. En T013, Gabriel y David deben revisar el destino en móvil y escritorio, el lugar donde se muestra el acceso y la presentación de cola y detalle. La implementación será en HTML, CSS y JavaScript nativos. Las referencias a Angular que siguen en los documentos de la 002 y el acuerdo de frontend quedaron desactualizadas.

Para el futuro panel, reutilizar la sesión del mismo origen y `solicitarApi` sin solicitar el token del piloto. Pedir un CSRF válido al ejecutar la resolución. Conservar, si el diseño lo admite, solo el ID seleccionado en la URL de `admin.html` y consultar otra vez el detalle al recargar. Tras resolver, actualizar cola y detalle con las respuestas del servidor. Ante `401` o `403`, limpiar el contenido de administración y mostrar el estado adecuado. Si el detalle devuelve `404`, cerrarlo y refrescar la cola. Mantener foco visible, anunciar los estados de carga y resultado, y renderizar textos de usuarios con `textContent`.
