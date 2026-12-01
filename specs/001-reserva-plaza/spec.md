# Reserva de una plaza en coche compartido

**Revisión del diseño.** El PR #1 incorporó este diseño a `main`. La implementación se revisa en el PR de `feat/001-reserva-plaza` hacia `dev`.

Como viajero activo, quiero solicitar una plaza y saber si el conductor me la ha reservado. Como conductor, quiero decidir sobre las solicitudes y que el número de ocupantes nunca supere las plazas que he ofrecido.

## Alcance

El piloto parte de un trayecto ya publicado, de un conductor identificado y de usuarios de prueba. Abarca la solicitud, la decisión del conductor, la última plaza, la baja de un ocupante y la posibilidad de volver a solicitar plaza. Se observarán los estados de las solicitudes, los permisos de los chats, los avisos de cierre y el resultado de buscar el trayecto. Se puede verificar el aviso sin elegir todavía el canal de entrega.

El PR de diseño reunió la especificación, el plan, las tareas y la revisión del equipo. El PR de implementación aportará el código y las pruebas de este comportamiento. El mapa, las paradas, los cambios de evento y la autenticación real quedan para otras funcionalidades.

## Criterios de aceptación

| ID | Situación | Resultado observable |
| --- | --- | --- |
| **AC-01** | Una viajera activa solicita una plaza disponible en un trayecto de otro usuario. | Se crea una solicitud **Pendiente** y se abre un chat privado entre la viajera y el conductor. La cifra de plazas libres sigue igual hasta la aceptación. |
| **AC-02** | Un viajero envía dos veces su solicitud para el mismo trayecto, incluso a la vez. En dos comprobaciones independientes, el conductor intenta solicitar en su propio trayecto y un usuario inactivo intenta solicitar una plaza. | Para el doble envío queda una sola solicitud activa del viajero en ese trayecto. El conductor y el usuario inactivo no generan solicitudes con sus intentos. |
| **AC-03** | El conductor acepta una solicitud **Pendiente** con plazas disponibles. Más tarde acepta otra en el mismo trayecto. | Cada aceptación deja la solicitud **Aceptada**, reserva exactamente una plaza e incorpora al viajero al grupo del trayecto. La comprobación de disponibilidad, la reserva y el cambio de estado forman una única transacción. La primera aceptación crea el grupo con el conductor y el primer ocupante. La segunda incorpora al siguiente ocupante al mismo grupo. |
| **AC-04** | El conductor rechaza una solicitud **Pendiente**. | Pasa a **Rechazada**. No consume plaza y el chat privado de esa solicitud deja de admitir mensajes nuevos. |
| **AC-05** | Un viajero retira una solicitud **Pendiente** antes de que el conductor decida. | Pasa a **Retirada**. El número de plazas libres sigue igual y el viajero no entra en el grupo. |
| **AC-06** | Queda una plaza y hay tres solicitudes **Pendientes**, cada una con su privado. El conductor intenta aceptar dos a la vez. | Exactamente una queda **Aceptada** y ocupa la última plaza. Todas las demás pendientes pasan automáticamente a **Cerrada** y cada viajero afectado recibe aviso del cierre. Los privados de las solicitudes cerradas dejan de admitir mensajes de cualquiera de sus participantes. Solo el conductor y el viajero de cada privado pueden leer su historial. Ninguno de los viajeros con solicitud cerrada entra en el grupo por esa solicitud. |
| **AC-07** | Tras llenarse el trayecto, un tercero lo busca. El conductor y un ocupante consultan su viaje y utilizan el chat de grupo. | El viaje desaparece de las búsquedas y sigue visible para el conductor y los ocupantes. El grupo permanece activo y pueden seguir intercambiando mensajes. |
| **AC-08** | Un ocupante se baja de un viaje lleno, futuro y publicado. Por separado, se buscan dos trayectos con plazas libres, uno pasado y otro sin publicar. | La solicitud del ocupante pasa de **Aceptada** a **Cancelada**, el viajero sale del grupo y se libera exactamente una plaza. El viaje futuro que sigue publicado vuelve a las búsquedas. Los trayectos de comparación siguen fuera de las búsquedas. |
| **AC-09** | Una viajera cuya solicitud se cerró al llenarse el coche vuelve a pedir plaza en el mismo trayecto después de liberarse una. | Liberar la plaza mantiene la solicitud anterior **Cerrada**. La nueva petición crea otra solicitud **Pendiente** y otro chat privado con el conductor. El historial anterior sigue legible solo para sus dos participantes y cerrado a la escritura. Un mensaje del chat nuevo aparece únicamente en la conversación nueva. |

## Límites de los acuerdos

La elección de quién obtiene la última plaza en AC-06 depende de cuál de las aceptaciones consigue reservarla. Los dos resultados válidos deben respetar las mismas garantías. El equipo aún no ha acordado qué ocurre con el chat privado después de **Aceptar** o **Retirar**. Esos permisos quedan fuera de los criterios de este piloto.
