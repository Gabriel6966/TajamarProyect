# Verificación de T009

Rama `codex/002-t009-chat-desactivacion` actualizada a `origin/dev` en `e1b46f1e3671a060c9a0b60ef7468a539ece846f`, con T007 y T008 fusionadas. [PR de T007](https://github.com/Gabriel6966/TajamarProyect/pull/23) · [PR de T008](https://github.com/Gabriel6966/TajamarProyect/pull/27).

## Acuerdo de D03

- Desde la baja, una cuenta inactiva pierde acceso a la lectura, el envío y las nuevas entregas, incluso mientras siga abierta su conexión. Los miembros activos siguen leyendo, enviando y recibiendo en los chats que les corresponden.
- Solo para una reserva aceptada que D02 acaba de cancelar por una baja anterior a la hora de salida, retirar al viajero del grupo de ese trayecto y dejar el privado en solo lectura. El otro participante autorizado conserva su historial. Reactivar la cuenta no restituye su entrada en ese grupo.
- Se preservan los mensajes, las conversaciones de otras reservas y las membresías ajenas.

## Verificación previa a la integración

- Compilación final con 0 avisos y 0 errores. Pasaron 4 de 4 casos enfocados y 124 de 124 en la suite completa en bases temporales de LocalDB, con Tajamar simulado. Pasó `git diff --check`. [Pruebas de T009](../../tests/Tajamar.IntegrationTests/DesactivacionAccesoTests.Conversaciones.cs).
- En un grupo y en un privado, la baja SQL ya estaba confirmada mientras el WebSocket de la cuenta afectada seguía abierto. El envío del miembro activo fue autorizado. El evento llegó al destinatario activo y el marcador ordenado confirmó que la cuenta inactiva y un tercero ajeno quedaron fuera de esa entrega. La cuenta inactiva recibió `401` al consultar o enviar y el tercero recibió `404`. El miembro activo conservó el historial.
- Con una pausa de prueba entre autorizar destinatarios y encolar, una segunda conexión SQL no pudo confirmar la baja hasta que terminó el encolado. Un evento encolado antes de confirmar la baja puede seguir en tránsito. La exclusión se aplica a nuevos envíos.
- Con el identificador de una reserva cancelada simulada cuya salida era futura, y con el bloqueo del trayecto, el contrato retiró solo al viajero del grupo afectado y dejó su privado en solo lectura. El conductor leyó el historial y un envío al privado devolvió `409`. Los miembros activos mantuvieron el acceso al grupo, se conservaron los mensajes y la reactivación no restableció el acceso a ese grupo. Se comprobó una reserva cancelada de control fuera del conjunto y se repitió la operación.

## Integración verificada con T008

- La baja llama a `ConversacionesPorDesactivacion.AplicarCancelacionesAsync` dentro de la transacción, con los identificadores exactos que T008 acaba de cambiar de `Aceptada` a `Cancelada`. Se quita al viajero del grupo afectado y se deja el privado en solo lectura. El historial y los permisos de los demás participantes se mantienen. Si la baja ocurre a la hora de salida o después, T007 revoca el acceso y T008 no cancela reservas ni genera cambios de membresía.
- En LocalDB temporal, el recorrido de baja conservó las reservas de control y las conversaciones de otras solicitudes. Se comprobó el privado en solo lectura, la revocación del WebSocket, la exclusión de nuevas entregas durante su cierre, el acceso de los miembros activos y el grupo inaccesible tras reactivar al viajero. Las pruebas del límite de salida conservaron membresías e historiales. El fallo antes del commit revirtió los efectos sobre cuenta, sesión, reserva y chat. [Pruebas de chat](../../tests/Tajamar.IntegrationTests/DesactivacionAccesoTests.Conversaciones.cs) · [Regresión de reservas y avisos](../../tests/Tajamar.IntegrationTests/SolicitudesSqlServerTests.BajaDeCuenta.cs).
- Compilación con 0 avisos y 0 errores. Se ejecutaron en serie **21 de 21 pruebas enfocadas y 138 de 138 en la suite completa**, con LocalDB temporal y Tajamar simulado. Pasó `git diff --check`.
- En Chrome, desde `login.html` y la portada, viajera, conductor y otro ocupante usaron el chat en un servidor HTTPS local con Tajamar simulado y LocalDB temporal. El conductor recibió el aviso privado de T008 con el nombre de perfil simulado y pudo recuperarlo por HTTP. La viajera perdió la sesión y la conexión. El privado conservó su historial y devolvió `409` al intentar escribir. El grupo siguió activo para el conductor y el ocupante. SQL confirmó una plaza liberada y la reserva anterior intacta. Tras reactivar a la viajera, el grupo afectado quedó fuera de su lista y devolvió `404`. Su grupo anterior conservó el acceso.

El corte de conexiones de T007 se ha verificado en una instancia. Los eventos encolados antes de confirmar la baja pueden terminar de llegar. T009 excluye las nuevas entregas desde la confirmación.
