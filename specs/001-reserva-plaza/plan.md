# Plan técnico de reserva de plaza

Este plan traduce los [criterios de aceptación](./spec.md) del piloto a una operación comprobable en SQL Server. El PR de diseño #1 se fusionó en `main` y dio origen a `dev`. La implementación empieza por T001 en `feat/001-reserva-plaza`, rama creada desde `dev`. En el relevo, el equipo continúa las [tareas](./tasks.md) en esa misma rama y entrega el código y las pruebas en el mismo PR hacia `dev`.

## Alcance y estructura

Una aplicación ASP.NET Core sobre .NET 10 alojará los módulos de viajes, reservas y conversaciones en un mismo proceso. EF Core usará una única base SQL Server para que la reserva y sus consecuencias se confirmen juntas. SignalR comunicará a los clientes el resultado ya confirmado.

En el PR de implementación, la carpeta propuesta `src/Tajamar.Web/Reservas/` concentrará las operaciones y consultas del piloto. `src/Tajamar.Web/Conversaciones/` controlará el acceso al chat y los envíos en tiempo real. Las pruebas vivirán en `tests/Tajamar.IntegrationTests/`. Se partirá de trayectos ya publicados y usuarios ficticios de desarrollo, con identidades distintas para conductor, viajeros y terceros. La identidad de la acción se obtendrá en el servidor. La autenticación real sigue pendiente de Tajamar.

## Contrato de la aplicación

| Acción | Quién puede realizarla | Resultado que deben observar los clientes |
|---|---|---|
| Solicitar plaza | Viajero activo, distinto del conductor, en un trayecto publicado, futuro y con disponibilidad | Obtiene el identificador de su solicitud pendiente y de su privado con el conductor. Las plazas libres siguen igual. |
| Aceptar | Conductor del trayecto sobre una solicitud pendiente | Una plaza queda reservada. Se crea el grupo en la primera aceptación o se reutiliza el existente. El nuevo ocupante entra en el grupo. Si se agota la capacidad, se ejecuta el cierre descrito abajo. |
| Rechazar / retirar | El conductor rechaza una pendiente. Su solicitante puede retirarla antes de la resolución. | La solicitud pasa a Rechazada o Retirada, respectivamente. El rechazo cierra la escritura en el privado. Ninguna de las dos acciones consume plaza. |
| Cancelar la reserva | Titular de una solicitud aceptada | La solicitud pasa a Cancelada, el ocupante sale del grupo y libera exactamente una plaza. |
| Buscar / consultar | Usuario activo, con acceso según su relación con el trayecto | Sólo aparecen en búsquedas los publicados y futuros con plazas libres. Un trayecto lleno sigue accesible para su conductor y sus ocupantes. |
| Leer / enviar mensajes | Participantes autorizados de la conversación | El servidor comprueba participantes y permiso de escritura en cada operación. El acceso a un privado histórico es independiente de la visibilidad del trayecto y de la pertenencia al grupo. |

Las respuestas permiten distinguir el éxito, una identidad sin acceso y una transición incompatible con el estado actual. Ante un reintento de la misma decisión, el actor autorizado debe poder consultar el resultado vigente sin volver a reservar, liberar, dar de alta o avisar. Las identidades ficticias sólo se habilitarán en pruebas y desarrollo. La recepción de mensajes en directo también debe respetar una baja ya confirmada, incluso si el antiguo ocupante mantiene abierta la conexión.

## Modelo mínimo en SQL Server

- **Trayecto.** Identificador, conductor, capacidad de pasajeros, fecha y hora de salida, y estado de publicación. Las plazas libres se obtienen restando a la capacidad el número de solicitudes aceptadas. Esta misma regla alimenta la búsqueda y la confirmación de plazas.
- **Solicitud.** Identificador propio, viajero, trayecto y uno de los seis estados de la especificación. Un índice único filtrado sobre viajero y trayecto para Pendiente y Aceptada protege la unicidad activa incluso con dos escrituras simultáneas. Las solicitudes anteriores conservan su propio identificador.
- **Conversación, participación y mensaje.** El privado se vincula de forma única a la solicitud, y el grupo se vincula de forma única al trayecto. Se registran los participantes del grupo y el cierre de escritura del privado. Un mensaje siempre pertenece a una conversación concreta.
- **Aviso de cierre.** Se guarda con su solicitud y destinatario. Una restricción de unicidad para el mismo cierre evita duplicarlo. El cliente puede consultar su aviso aunque estuviera desconectado durante la actualización de SignalR.

Las nuevas claves principales de negocio seguirán la convención `IDENTITY` del [README](../../README.md). Las pruebas usarán una base aislada con datos ficticios. Las tablas de identidad del centro y sus identificadores manuales quedan fuera de las migraciones del piloto.

## Aceptación concurrente y entrega de avisos

1. Abrir la transacción y tomar un bloqueo de actualización sobre la fila del trayecto, conservado hasta el fin de la transacción. Todas las operaciones que cambien las solicitudes o las plazas del mismo trayecto tomarán ese bloqueo en el mismo orden. Así se serializa también una petición nueva que llega mientras se ocupa la última plaza.
2. Leer de nuevo la solicitud y comprobar actor, estado y plazas. Sólo si sigue pendiente y queda capacidad se marca Aceptada y se incorpora al viajero al grupo. Un segundo intento encuentra el estado ya confirmado.
3. Si la aceptación agota las plazas, pasar las demás pendientes del trayecto a Cerrada, cerrar sus privados para escritura y registrar un aviso por viajero afectado. Conservar los mensajes para sus dos participantes. El grupo del viaje sigue activo.
4. Confirmar los cambios como una unidad. Un fallo previo a la confirmación revierte reserva, grupo, cierres y avisos. Después de confirmar, SignalR informa sólo a los destinatarios autorizados. Al reconectar, el cliente consulta el estado y los avisos persistidos.
5. Si un ocupante causa baja, tomar el mismo bloqueo, registrar la cancelación y quitarle del grupo en la misma transacción. La consulta de búsqueda volverá a incluir el trayecto cuando siga publicado y sea futuro. Una plaza libre permite crear una solicitud y un privado nuevos, conservando el historial de la anterior.

## Prueba de aceptación del diseño

El caso decisivo comienza con un trayecto futuro de una plaza, un conductor y tres solicitudes pendientes con mensajes en sus privados. Dos conexiones independientes a SQL Server intentan aceptar dos de ellas al mismo tiempo. Tras las confirmaciones, una lectura independiente debe encontrar una Aceptada, dos Cerradas, cero plazas libres, un grupo con el conductor y el ganador, y un único aviso de cierre para cada uno de los otros dos viajeros. Se repetirán ambas decisiones y se comprobará que las cantidades se mantienen. El nombre del ganador es indiferente.

Otra prueba seguirá el recorrido desde el chat cerrado hasta la baja del ganador y la nueva solicitud de uno de los viajeros cuyo privado se cerró. Verificará el retorno del trayecto a la búsqueda, los identificadores distintos de ambas conversaciones, sus permisos y la conservación del historial. Los casos AC-01 a AC-09 y los comandos que aportan evidencia para el PR se recogen en las [tareas de implementación](./tasks.md).
