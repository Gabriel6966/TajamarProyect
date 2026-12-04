# Chats

**Carpeta:** `src/Tajamar.Web/Conversaciones/` · **Responsable propuesto:** P4

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Leer y enviar mensajes en el chat privado y en el grupo del viaje.

## Requisitos

- Solo los participantes leen y escriben.
- El privado de una solicitud rechazada o cerrada queda en solo lectura.
- El grupo se crea con la primera aceptación.
- ❓ Qué pasa con el privado tras aceptar o retirar.

## Qué va en cada archivo

### `ConversacionesEndpoints.cs (ya existe)`

- `GET /api/conversaciones/{id}`
- `POST /api/conversaciones/{id}/mensajes`
- Pendiente: límite de longitud del mensaje y paginación del historial.

## Qué hace falta para que funcione

- Hub `/hubs/reservas` de SignalR.
- El navegador envía el token de SignalR como `access_token` en la URL para WebSockets: hay que configurar el servidor para leerlo.
- Pantalla `chat.html` y `js/chat.js`.

## Hecho cuando

- [ ] Un tercero recibe `404`.
- [ ] Quien se baja deja de recibir mensajes.
- [ ] Los mensajes demasiado largos se rechazan.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `feat/005-chat`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| Límite | `Limita la longitud de los mensajes` |
| Historial | `Pagina el historial de las conversaciones` |
| Tiempo real | `Conecta la pantalla de chat con SignalR` |
