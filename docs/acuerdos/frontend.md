# Acuerdo: frontend

## Decisión de Gabriel para revisión del equipo

Gabriel elige Angular como framework del frontend. David (P3) debe revisar la decisión con el equipo y acordar la versión, las dependencias, la integración con la aplicación, la estructura, la herramienta de calendario y la planificación de la migración. [Reparto de trabajo](<../plan-completo-15-diciembre (2).pdf>).

## Requisitos compartidos

- Diseño primero para móvil, formularios con etiquetas y recorridos utilizables con teclado.
- PWA y notificaciones push según el alcance del producto.
- Mapas con Leaflet y OpenStreetMap. Actualizaciones en tiempo real mediante SignalR.
- Mostrar el contenido aportado por usuarios como texto y mantener las claves de servicios en el servidor.

[Alcance del producto](../../README.md) · [Guía de estilo](../marca/guia-de-estilo.md).

## Referencia del piloto estático

La propuesta previa de HTML, CSS y JavaScript incluía estas pautas para el piloto estático.

- Páginas en `src/Tajamar.Web/wwwroot/`, un HTML por pantalla, módulos ES en `js/`, llamadas en `js/api.js` y estilos comunes en `css/estilos.css`.
- Uso de `textContent` para el texto de usuarios y propuesta de guardar el token en `sessionStorage`.
- Propuesta de arranque con `UseDefaultFiles` y `UseStaticFiles` en `Program.cs`, previa coordinación con Gabriel, y de FullCalendar para el calendario.
