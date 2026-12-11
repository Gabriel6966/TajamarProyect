# Especificación 002. Acceso, administración y moderación

**Responsable** Gabriel · **Revisor previsto** Álvaro · **Estado** Diseño fusionado en `dev`. T005 en revisión local y pendiente de validación en el entorno autorizado.

Como alumno o profesor activo, quiero entrar y usar las funciones a las que tengo acceso con la misma identidad en todo TajaCar. Como administrador activo, quiero gestionar usuarios y denuncias dentro de los permisos que apruebe el equipo.

## Alcance y estado de los acuerdos

- **Acceso.** Identidad común en el servidor, estado activo y permisos para alumno, profesor y administrador. T004 confirmó el flujo de la API de pruebas de Tajamar. T005 lo integra en el servidor y deja pendiente la comprobación manual desde nuestra aplicación. El piloto conserva su acceso local y sus datos de desarrollo. [Contrato de la API](plan.md#confirmaciones-para-el-acceso-real) · [Integración T005](plan.md#integración-t005).
- **Etapa posterior.** Denuncias, bloqueo entre usuarios y panel de administración. La gestión de eventos desde el panel depende de las operaciones que se acuerden con Adriana. Las valoraciones y las alertas de búsquedas guardadas quedan como hitos posteriores. [Plan técnico](plan.md).
- **Acuerdos de trabajo vigentes.** El servidor verifica la identidad activa y los permisos de cada operación. Las ramas parten de `dev` y se revisan mediante PR hacia `dev`. [Principios del proyecto](../../.specify/memory/constitution.md).
- **Comportamiento comprobado en el código.** Ambos modos usan el identificador interno y consultan `UsuarioPrueba.Activo` en operaciones protegidas. El acceso real añade un vínculo único a Tajamar y usa Alumno como rol de partida en el servidor. La administración requiere una asignación explícita. [Identidad y permisos](identidad-y-permisos.md) · [Comprobaciones](tasks.md#comprobaciones-de-t005).

## Criterios de aceptación

Los criterios de esta sección describen lo que deberá comprobar la implementación. Las referencias D01 a D05 identifican las decisiones de diseño que rigen cada escenario.

| ID | Etapa | Resultado observable |
|---|---|---|
| AC-01 | Acceso común | Dos operaciones autorizadas de distintos bloques reconocen como actor a la misma persona autenticada. Una petición sin sesión queda denegada. Enviar el identificador de otra persona en una petición no cambia quién actúa ni permite operar en su nombre. |
| AC-02 | Acceso común | Una cuenta activa puede iniciar sesión si la autenticación es válida. Una cuenta inactiva, aunque tenga rol administrador, no obtiene sesión ni puede consultar datos protegidos o realizar cambios mediante una nueva petición autenticada con una sesión previa. |
| AC-03 | Acceso común | Alumno y profesor activos pueden realizar las acciones ordinarias permitidas por cada recurso. Una operación de administración permite el acceso al administrador activo y lo deniega a alumno, profesor, administrador inactivo y a una identidad sin rol reconocido. El servidor aplica la regla al acceder directamente a la API. |
| AC-04 | Acceso de desarrollo | El inicio de sesión local del piloto sigue funcionando con sus datos existentes en `Development` y desde loopback cuando se usa ese modo. La ruta de desarrollo está ausente en otros entornos y cuando se configura el acceso real. |
| AC-05 | Acceso real | En el entorno de pruebas aprobado, las credenciales válidas de una cuenta activa establecen la misma identidad interna que usan los bloques. La aplicación deniega el inicio si la cuenta está inactiva, la autenticación falla o no se obtiene un perfil válido. Tras salir, la sesión anterior queda revocada en el servidor y se rechaza al consultar recursos o volver a conectar. |
| AC-06 | Pantalla de acceso | En la interfaz Angular se puede completar el flujo aprobado con teclado. Una autenticación válida abre el destino acordado y un rechazo muestra un mensaje comprensible sin exponer datos internos o confirmar si la cuenta existe. Tras cerrar sesión, ese navegador vuelve a requerir autenticación para acceder a funciones protegidas. |
| AC-07 | Desactivación · D01 | Tras quedar registrada la desactivación, el servidor deniega el acceso en la siguiente comprobación, tanto en nuevas peticiones como en operaciones y entregas de una conexión abierta o reconectada. Si el mecanismo lo permite, se comprueba que la conexión se cierra y la sesión queda revocada. |
| AC-08 | Reservas · D02 | Al desactivar al conductor o al viajero, se conservan las solicitudes pendientes, las plazas aceptadas y el aforo del trayecto. Una petición posterior de la cuenta inactiva se deniega sin cambiar esos valores. |
| AC-09 | Conversaciones · D03 | Al desactivar a un participante, se conservan el historial y las membresías. La cuenta inactiva pierde acceso a la lectura, al envío y a la recepción, también si estaba conectada. Los demás participantes siguen accediendo a lo que les corresponde. |
| AC-10 | Moderación · D05 | Un usuario activo puede denunciar un objetivo permitido que puede consultar y recibe confirmación. La denuncia queda asociada al actor de la sesión y aparece como pendiente en la cola del administrador. Una denuncia no permitida no crea un registro. |
| AC-11 | Moderación · D04 | Un usuario activo puede bloquear y desbloquear a otra persona en los flujos de nuevas interacciones directas que se acuerden. Repetir el bloqueo mantiene un único registro para esa relación. |
| AC-12 | Administración · D05 | Un administrador activo puede abrir `admin.html`, consultar una denuncia pendiente, resolverla y realizar las operaciones de gestión de usuarios y eventos que se acuerden. Al recargar se confirma el estado resuelto. Un acceso directo al panel o a sus operaciones sin permiso no devuelve datos de administración ni permite cambios. |

## Decisiones de diseño

Gabriel aprobó la recomendación de cada fila y Álvaro revisó el diseño en el PR #8, fusionado en `dev`. Los detalles señalados requieren los acuerdos del equipo o las confirmaciones de Tajamar que correspondan. [PR #8](https://github.com/Gabriel6966/TajamarProyect/pull/8).

| ID | Escenario y opciones | Recomendación | Estado |
|---|---|---|---|
| D01 | Cuenta desactivada con sesión abierta. Revocar la sesión y cortar la conexión al aplicar el cambio, o mantener la conexión hasta su caducidad y denegar las operaciones y entregas desde la desactivación. | Aplicar la denegación desde la siguiente comprobación del servidor tras quedar registrada la desactivación. Cerrar la conexión y revocar la sesión cuando el mecanismo confirmado lo permita. Así una sesión anterior deja de dar acceso a datos protegidos. | Aprobada por Gabriel |
| D02 | Cuenta con solicitudes o reservas. Conservar pendientes, aceptadas y aforo para que el equipo pueda gestionar el caso, o automatizar cancelaciones y liberación de plazas por estado y por papel de conductor o viajero. | Conservar el estado y el aforo, y acordar con Álvaro cómo tramitar los casos que requieran intervención. Una desactivación por sí sola no adjudica ni libera plazas y se mantienen las garantías de concurrencia del piloto. | Aprobada por Gabriel |
| D03 | Cuenta que participa en un chat. Conservar historial y membresías y suspender el acceso de la cuenta, o retirar sus membresías o cerrar las conversaciones afectadas. | Conservar historial y membresías. Suspender para la cuenta inactiva la lectura, el envío y la recepción. Los demás participantes mantienen el acceso que ya les corresponde. Coordinar con Álvaro los efectos sobre los chats privados y de grupo de la 001. | Aprobada por Gabriel |
| D04 | Alcance del bloqueo entre dos usuarios. Aplicarlo a nuevas interacciones directas o extenderlo a grupos, equipos y reservas compartidas. | Empezar por las nuevas interacciones directas y definir cada efecto antes de implementarlo. Mantener el bloqueo interpersonal separado de una desactivación administrativa evita cambios implícitos en viajes y equipos. | Aprobada por Gabriel |
| D05 | Alcance de las denuncias y del panel. Empezar con los objetivos de denuncia y las acciones de gestión imprescindibles, o incorporar más objetivos, estados y acciones desde la primera entrega de moderación. | Empezar con una cola de pendientes y resueltas y con objetivos que el denunciante pueda consultar. Acordar qué tipo de desactivación puede aplicar el administrador y qué operaciones de eventos delegará Adriana. Si el estado depende de Tajamar, cualquier cambio en ese origen necesita su confirmación. | Aprobada por Gabriel |

La identidad común y el acceso local se pueden preparar una vez revisado y fusionado el diseño y aprobado el acuerdo de Usuario. Los detalles de desactivación y moderación se concretan antes de las tareas que los requieren. [Plan técnico](plan.md) · [Tareas y relevo](tasks.md).
