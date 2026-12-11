# Chats

**Carpeta:** `src/Tajamar.Web/Conversaciones/` · **Responsable propuesto:** P4

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Leer y enviar mensajes en el chat privado y en el grupo del viaje.

## Requisitos

- Solo los participantes leen y escriben.
- El privado de una solicitud rechazada o cerrada queda en solo lectura. El equipo ratificó la opción B para aplicar también solo lectura al aceptar o retirar.
- El grupo se crea con la primera aceptación.
- Tras aceptar, el grupo del viaje pasa a ser el canal activo.

## Qué va en cada archivo

### `ConversacionesEndpoints.cs (ya existe)`

- `GET /api/conversaciones/{id}`
- `POST /api/conversaciones/{id}/mensajes`
- Límite de 1.000 caracteres tras `Trim()`, paginación por cursor (`antesDeId`, `limite`), 50 mensajes por defecto y 100 como máximo (PR #5, ya fusionado).

## Qué hace falta para que funcione

- Hub `/hubs/reservas` de SignalR.
- El navegador envía el token como `access_token` en la URL para WebSockets; `Program.cs` lo acepta solo en `/hubs/reservas` y aplica la política de usuario activo.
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
