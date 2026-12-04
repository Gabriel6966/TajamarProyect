# Notificaciones y recordatorios

**Carpeta:** `src/Tajamar.Web/Notificaciones/` · **Responsable propuesto:** P2

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Avisar de recordatorios, mensajes y cambios de ruta.

## Requisitos

- Notificaciones push.
- Recordatorios con `.ics` y enlaces a Google Calendar y Outlook.
- Bot de Telegram.
- El usuario da su consentimiento y puede darse de baja.
- Se envía después de guardar en la base; un fallo de envío no deshace la operación.

## Qué va en cada archivo

### `PushServicio.cs`

- Guardar y borrar suscripciones.
- Enviar con Web Push y claves VAPID.
- Eliminar suscripciones caducadas.

### `Recordatorios.cs`

- Tarea en segundo plano (`BackgroundService`).
- Generar enlaces a calendarios.
- Evitar enviar dos veces el mismo recordatorio.

### `TelegramServicio.cs`

- Vincular la cuenta con un código de un solo uso.
- Enviar mensajes con la API de bots.

## Qué hace falta para que funcione

- Claves VAPID y token del bot en secretos.
- Paquete de Web Push en el `.csproj` (avisar a P1).
- `service-worker.js` y HTTPS.
- ❓ Con cuánta antelación se recuerda.

## Hecho cuando

- [ ] Llega un aviso de prueba.
- [ ] Darse de baja detiene los envíos.
- [ ] Ningún secreto está en el repo.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `feat/006-push`
- `feat/006-recordatorios`
- `feat/006-telegram`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| Suscripción | `Guarda las suscripciones push` |
| Envío | `Envía notificaciones push` |
| Recordatorios | `Programa recordatorios de actividades` |
| Telegram | `Añade el bot de Telegram` |
