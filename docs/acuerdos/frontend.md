# Acuerdo: frontend

## Decisión vigente

Gabriel confirmó HTML, CSS y JavaScript nativos para el frontend. David (P3) coordina la estructura compartida y la integración de las pantallas. [Reparto de trabajo](<../plan-completo-15-diciembre (2).pdf>).

## Requisitos compartidos

- Diseño primero para móvil, formularios con etiquetas y recorridos utilizables con teclado.
- PWA y notificaciones push según el alcance del producto.
- Mapas con Leaflet y OpenStreetMap. Actualizaciones en tiempo real mediante SignalR.
- Mostrar el contenido aportado por usuarios como texto y mantener las claves de servicios en el servidor.

[Alcance del producto](../../README.md) · [Guía de estilo](../marca/guia-de-estilo.md).

## Páginas y sesión

- ASP.NET Core sirve las páginas públicas de `wwwroot`. Las pantallas nativas usan módulos ES en `js/` y hojas de estilos en `css/`. `/admin.html` es una ruta protegida que sirve la vista privada de Moderación. [Arranque de la aplicación](../../src/Tajamar.Web/Program.cs) · [Ruta del panel](../../src/Tajamar.Web/Moderacion/PanelModeracionEndpoints.cs).
- El acceso real usa la cookie de sesión de la aplicación y peticiones del mismo origen. El cliente solicita CSRF al servidor para iniciar o cerrar sesión y para resolver denuncias. El token de desarrollo en `sessionStorage` pertenece al piloto local, limitado a `Development` y loopback. [Acceso real](../../specs/002-acceso-usuarios/plan.md#integración-t005) · [Cliente del piloto](../../src/Tajamar.Web/wwwroot/js/api.js).
- Los enlaces Admin de escritorio y móviles se muestran si el servidor devuelve `esAdministrador: true` para la sesión. La vista y la API comprueban en el servidor que la cuenta sea administradora activa. El cambio de navegación llegó a `dev` mediante los PR #48 y #47. [Menú](../../src/Tajamar.Web/wwwroot/js/nav.js) · [PR #48](https://github.com/Gabriel6966/TajamarProyect/pull/48) · [PR #47](https://github.com/Gabriel6966/TajamarProyect/pull/47).

## Antecedentes

Angular fue una propuesta anterior a la decisión vigente. En el diseño del piloto estático se propusieron FullCalendar y el uso de `textContent` para mostrar el contenido aportado por usuarios.
