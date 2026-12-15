# Eventos, calendario y agenda

**Responsable:** P2 · **Estado:** propuesta pendiente de revisión del equipo.

Como persona usuaria activa, quiero publicar eventos y hackatones, verlos en un calendario, decir que asistiré y llevarlos a mi agenda.

Los datos y las relaciones del evento siguen [el acuerdo «Evento»](../../docs/acuerdos/evento.md).

## Alcance

1. Publicar, consultar, editar y cancelar eventos.
2. Marcar o retirar la asistencia y ver cuántas personas asisten.
3. Calendario, ficha del evento, portada y «Mi agenda».
4. Añadir un evento a un calendario externo (`.ics`, Google Calendar y Outlook.com).
5. Avisos y recordatorios.

Queda fuera: el acceso de usuarios (`002`), las fichas y equipos de hackatón (`004`), los trayectos (`005`) y la moderación.

## Criterios de aceptación implementados

| ID | Situación | Resultado observable |
| --- | --- | --- |
| **AC-01** | Una persona activa publica un evento con nombre, dirección, fecha y hora y web `http` o `https`. | El evento se guarda, ella queda como creadora y aparece en el calendario. |
| **AC-02** | Se publica sin web. | Si es hackatón, se guarda. Si es un evento, se rechaza. |
| **AC-03** | Faltan datos obligatorios, la web no es válida o las coordenadas están incompletas o fuera de rango. | Se rechaza con un mensaje y no se guarda nada. |
| **AC-04** | Ya existe un evento no cancelado con la misma web el mismo día (hora de Madrid). | Se guarda y se avisa de un posible duplicado. |
| **AC-05** | Sin sesión se abre una pantalla de eventos o se llama a la API. | La API responde `401`. Con el acceso de Tajamar la pantalla lleva a `login.html`; en desarrollo pide el usuario de prueba. |
| **AC-06** | Una persona pulsa «Asistiré», incluso varias veces. | Cuenta una sola vez y puede retirar su asistencia. |
| **AC-07** | Se intenta asistir a un evento cancelado, finalizado o inexistente. | Se rechaza (`409` o `404`) sin cambiar el contador. |
| **AC-08** | La creadora edita o cancela su evento. | Los cambios se guardan. Al cancelar, el evento y sus asistencias se conservan. |
| **AC-09** | Otra persona, aunque sea administradora, intenta editarlo o cancelarlo. | Recibe `403` y no cambia nada. La ficha no le muestra esos botones. |
| **AC-10** | Se intenta editar o cancelar un evento ya cancelado. | Se rechaza con `409`. |
| **AC-11** | Se abre el calendario. | Muestra la vista mensual y permite cambiar a semana, día, agenda o todo, y avanzar o retroceder. |
| **AC-12** | Se abre la portada. | Muestra hasta seis próximos eventos no cancelados, con enlace a cada ficha. |
| **AC-13** | Se abre «Mi agenda». | Muestra los eventos a los que la persona ha dicho que asistirá. |
| **AC-14** | En una ficha se elige añadir al calendario. | Se puede descargar un `.ics` o abrir Google Calendar u Outlook.com. Como el evento no tiene hora de fin, se supone una hora de duración. |
| **AC-15** | Se pulsa «Salir» en una pantalla de eventos. | La sesión se cierra. Con el acceso de Tajamar se vuelve al login. |
| **AC-19** | Termina el día en que se celebra un evento (hora de Madrid). | El evento figura como **Finalizado** y ya no admite nuevas asistencias. |
| **AC-16** | Cambia la hora o se cancela un evento. | Cada asistente, salvo quien lo creó, ve un aviso en «Mi agenda». |
| **AC-21** | Una persona conecta Telegram desde «Mi agenda» y después cambia la hora o se cancela un evento al que va. | Recibe el aviso en su chat una sola vez. Puede dejar de recibirlos desde la aplicación o con `/parar`. |
| **AC-20** | Cambia la hora o se cancela un evento con trayectos publicados hacia él. | Sus conductores, salvo quien creó el evento, reciben el mismo aviso que los asistentes, una sola vez. |
| **AC-18** | Se instala la web desde el navegador (con HTTPS o en `localhost`). | Se abre como aplicación, con su icono. Sin conexión muestra un aviso; no guarda eventos ni datos personales. |
| **AC-22** | La persona activa las notificaciones en «Mi agenda» y después recibe un aviso o un recordatorio. | El dispositivo muestra una notificación genérica que lleva a «Mi agenda». Puede desactivarlas, y «Salir» también las quita. |
| **AC-17** | Faltan 24 horas o menos para un evento al que la persona asistirá. | Ve un recordatorio en «Mi agenda» y, si conectó Telegram, lo recibe también allí. Solo una vez por fecha del evento. |

## Criterios pendientes

| ID | Situación | Resultado esperado |
| --- | --- | --- |

## Accesibilidad

Las pantallas tienen enlace para saltar al contenido, se pueden usar con teclado y no distinguen los hackatones solo por el color (llevan «◆»). Falta probarlas con un lector de pantalla y con el zoom al 200 %.

## Decisiones tomadas

- El plazo de 24 horas vence 24 horas después del envío de la solicitud.
- Un evento queda **Finalizado** al acabar el día en que se celebra.
- Telegram y las notificaciones son opcionales: solo para quien las marque.
- Al cancelar un evento se conservan sus registros y asistencias; los hackatones vinculados pasan a mostrarse como **Cancelado** sin admitir cambios, y los trayectos vinculados dejan de aparecer en búsquedas públicas y de admitir plazas y paradas nuevas, mientras conservan reservas e historial hasta que el conductor decida cancelarlos.
