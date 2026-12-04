# Acuerdo: frontend

El README define PWA, Leaflet y SignalR, pero no un framework de interfaz.

## Opciones

| Opción | A favor | En contra |
|---|---|---|
| **HTML, CSS y JavaScript** | Sin paso de compilación; las páginas ya están creadas en `wwwroot/` | Más código repetido |
| Angular | Estructura y componentes | Proyecto y compilación aparte; hay que dominarlo |
| React | Componentes reutilizables | Igual: más configuración y decisiones |

## Propuesta: HTML, CSS y JavaScript
Por el plazo (15 de diciembre). Si los cuatro ya domináis Angular o React, revisadlo antes de aprobar.

## Reglas
- Todo en `src/Tajamar.Web/wwwroot/`, servido por la misma aplicación.
- Un HTML por pantalla y módulos ES en `js/`.
- Llamadas a la API solo desde `js/api.js`.
- Estilos comunes en `css/estilos.css`, a cargo de P3.
- Texto de usuarios con `textContent`, nunca `innerHTML`.
- Token en `sessionStorage`; ninguna clave de servicios en el navegador.
- Diseño primero para móvil, etiquetas en formularios y uso con teclado.

## Librerías
| Para | Librería |
|---|---|
| Calendario | FullCalendar (propuesta) |
| Mapa | Leaflet con OpenStreetMap |
| Tiempo real | Cliente de SignalR |

## Primer paso (P3)
Añadir `UseDefaultFiles` y `UseStaticFiles` en `Program.cs` (avisando a P1), plantilla común y `api.js`.
