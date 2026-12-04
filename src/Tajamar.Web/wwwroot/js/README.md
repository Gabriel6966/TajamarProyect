# JavaScript

**Carpeta:** `src/Tajamar.Web/wwwroot/js/` · **Responsable propuesto:** P2, P3 y P4

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Lógica de las pantallas.

## Requisitos

- Módulos ES (`type="module"`).
- Toda llamada a la API pasa por `api.js`.

## Qué va en cada archivo

### `api.js (P3)`

- `fetch` con token y manejo de `401`, `403`, `404`, `409`.

### `calendario.js (P2)`

- Vistas mes, semana, día y agenda. ❓ Propuesta: FullCalendar.

### `mapa.js (P4)`

- Leaflet con OpenStreetMap y su atribución.
- Filtros y rutas aproximadas.

### `chat.js (P4)`

- Cliente de SignalR, reconexión y recarga por HTTP.

## Qué hace falta para que funcione

- Librerías: Leaflet y cliente de SignalR.
- API en marcha.

## Hecho cuando

- [ ] Sin errores en la consola.
- [ ] Los errores se muestran al usuario.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `feat/ui-api`
- `feat/003-calendario`
- `feat/005-mapa`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| API | `Añade el cliente común de la API` |
| Calendario | `Muestra el calendario con sus vistas` |
| Mapa | `Muestra los trayectos en el mapa` |
| Chat | `Conecta el chat en tiempo real` |
