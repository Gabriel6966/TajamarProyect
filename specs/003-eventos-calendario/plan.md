# Plan técnico 003

Implementa [la especificación 003](spec.md) con Minimal APIs, EF Core y SQL Server, y pantallas en HTML, CSS y JavaScript.

## Datos

| Tabla | Contenido | Reglas |
| --- | --- | --- |
| `Eventos` | Nombre (200), dirección (300), fecha y hora con desfase, web (500), tipo, coordenadas opcionales, finalizado y cancelado. | La web es obligatoria si no es hackatón. Índice por fecha. |
| `Asistencias` | Evento, usuario y fecha de alta. | Clave compuesta: una por persona y evento. El contador se calcula, no se guarda. |

Migraciones: `AnadirEventos` y `AnadirAsistencias` (`--context TajamarDbContext`).

## API

Todas las rutas exigen una cuenta activa.

| Método y ruta | Qué hace | Respuestas |
| --- | --- | --- |
| `GET /api/eventos?desde&hasta` | Lista por fecha, incluidos los cancelados. | `200`, `400` si el periodo está al revés |
| `GET /api/eventos/{id}` | Ficha con asistentes, `asisto` y `esMio`. | `200`, `404` |
| `POST /api/eventos` | Publica e indica si puede estar duplicado. | `201`, `400` |
| `PUT /api/eventos/{id}` | Edita (solo la creadora). | `200`, `400`, `403`, `404`, `409` |
| `POST /api/eventos/{id}/cancelar` | Cancela (solo la creadora). | `204`, `400`, `403`, `404`, `409` |
| `PUT /api/eventos/{id}/asistencia` | Asistiré. | `200`, `400`, `404`, `409` |
| `DELETE /api/eventos/{id}/asistencia` | Retira la asistencia. | `200`, `400`, `404` |

Con el acceso de Tajamar la sesión va en una cookie y las peticiones que cambian datos llevan el token CSRF (`X-CSRF-TOKEN`); si falta, responden `400`.

`finalizado` se calcula al consultar: es cierto si el evento es anterior a hoy en Madrid (`AC-19`). No hace falta una tarea programada.

Los avisos a asistentes se guardan en `AvisosEvento` (migración `AnadirAvisosEvento`) junto con el cambio que los provoca y se consultan con `GET /api/eventos/avisos`.

**Telegram** (`AC-21`): tabla `VinculosTelegram` (una por usuario, código de un solo uso de 10 minutos) y rutas `GET`, `DELETE /api/telegram` y `POST /api/telegram/codigo`. Un servicio en segundo plano consulta el bot y envía los avisos pendientes cada 5 segundos. El bot se configura con `Telegram__Token` y `Telegram__Bot`; sin ellos, la opción no aparece. Migración `AnadirTelegram`.

**Recordatorios** (`AC-17`): un servicio en segundo plano revisa cada minuto los eventos de las próximas 24 horas y crea un aviso de tipo `Recordatorio` por asistente. Se guarda en `AvisosEvento`; no necesita migración.

## Aplicación instalable

`manifest.webmanifest`, iconos en `img/` y `service-worker.js`, registrado por `js/pwa.js`. El service worker solo guarda `sin-conexion.html`.

**Notificaciones push** (`AC-22`): tabla `SuscripcionesPush` (migración `AnadirPush`) y rutas `GET`, `POST /api/push`, `POST /api/push/estado` y `/api/push/baja`. Se envían sin contenido, firmadas con claves VAPID; no hacen falta paquetes nuevos. La clave privada se toma de `Push__ClavePrivada` o se crea en `%LOCALAPPDATA%/TajaCar/push.key`. En producción conviene fijarla: si cambia, hay que volver a activar las notificaciones. Solo se aceptan direcciones de Google, Mozilla, Apple y Microsoft.

## Pantallas

| Archivo | Script |
| --- | --- |
| `index.html` | `js/portada.js` |
| `calendario.html` | `js/calendario.js` |
| `evento.html` | `js/evento.js`, `js/exportar.js` |
| `agenda.html` | `js/agenda.js` |

`js/sesion.js` resuelve las dos formas de acceso (Tajamar y usuario de prueba). Los textos escritos por usuarios se insertan con `textContent`. El estilo está en `css/stitch.css`, con letras de Google Fonts.

## Pruebas

- `tests/Tajamar.IntegrationTests/EventosTests.cs`: modelo, publicación, duplicados, asistencia, permisos y cancelación, sobre bases temporales de LocalDB.
- Las pantallas no tienen pruebas automáticas en el repositorio; se comprueban a mano.
- El token CSRF de las rutas de eventos con el acceso real no tiene prueba automática.

## Pendiente

- P4: permitir publicar trayectos hacia un evento (hoy responde `409`) y añadir la clave foránea `Trayecto.EventoId`. Los avisos a sus conductores (`AC-20`) ya están hechos.
- Cada persona elige si quiere Telegram o notificaciones; hay que guardar esa preferencia.
- Las notificaciones push no se han probado en un móvil: hace falta publicar la web con HTTPS.
