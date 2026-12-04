# Coche compartido: trayectos y reservas

**Carpeta:** `src/Tajamar.Web/Reservas/` · **Responsable propuesto:** P4

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Publicar viajes, buscarlos y reservar plaza. La reserva ya está programada en `feat/001-reserva-plaza`.

## Requisitos

- Trayecto de ida, vuelta o ida y vuelta, con fecha, hora y plazas; destino Tajamar o un evento.
- Mapa limitado a la Comunidad de Madrid; direcciones particulares ocultas.
- Estados: Pendiente, Aceptada, Rechazada, Retirada, Cancelada, Cerrada.
- Nunca más ocupantes que plazas; una solicitud activa por usuario y trayecto; el conductor no se solicita a sí mismo.
- Un trayecto lleno o pasado no aparece en búsquedas.
- Parada o desvío aceptado: recalcular ruta y hora, y avisar.
- ❓ Cancelar una reserva de un viaje pasado (el código lo permite).

## Qué va en cada archivo

### `Ya existen (no reescribir)`

- `Trayecto.cs`, `Conversacion.cs`, `ReservasDbContext.cs`, `SolicitudesEndpoints.cs`, `TrayectosEndpoints.cs`, `AvisosEndpoints.cs`, `ActualizacionesReservas.cs`, `Migrations/`.

### `Parada.cs`

- `TrayectoId`, `SolicitudId`, coordenadas del punto de recogida, orden y estado.

### `PublicacionEndpoints.cs`

- `POST /api/trayectos`: publicar tras confirmación.
- `POST /api/trayectos/{id}/cancelar`: cerrar pendientes y avisar.
- Ampliar `Trayecto` con origen aproximado, destino, sentido, `EventoId?` y si admite paradas.

### `RutasServicio.cs`

- Llamada a OpenRouteService con `HttpClient`.
- Tiempo límite y comportamiento si el servicio falla.
- Devuelve ruta aproximada y hora estimada.

## Qué hace falta para que funcione

- Clave de OpenRouteService en secretos, solo en el servidor.
- Migración nueva (no editar la inicial).
- Pantalla `trayectos.html` y `js/mapa.js`.

## Hecho cuando

- [ ] AC-01 a AC-09 siguen pasando.
- [ ] Se puede publicar y cancelar un trayecto.
- [ ] La respuesta de la API no incluye direcciones particulares.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `feat/005-publicar-trayectos`
- `feat/005-mapa-rutas`
- `feat/005-paradas`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| Publicar | `Permite al conductor publicar un trayecto` |
| Cancelar viaje | `Cancela el trayecto y avisa a los ocupantes` |
| Rutas | `Calcula la ruta con OpenRouteService` |
| Paradas | `Gestiona las paradas acordadas` |
| Pruebas | `Prueba la publicación y cancelación de trayectos` |

## ⚠️ Ojo

- Toda operación que cambie plazas debe usar `BloquearTrayectoAsync` dentro de una transacción.
- Fusionad el PR #2 antes de tocar esta carpeta.
