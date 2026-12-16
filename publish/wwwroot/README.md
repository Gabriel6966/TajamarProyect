# Interfaz web

**Carpeta:** `src/Tajamar.Web/wwwroot/` · **Responsable propuesto:** P3 coordina; cada persona hace sus pantallas

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Páginas que ve el usuario. HTML, CSS y JavaScript es una propuesta ❓.

## Requisitos

- Diseño adaptable a móvil y accesible (etiquetas, contraste, teclado).
- Calendario mensual por defecto, con semana, día y agenda.
- Insertar texto de usuarios con `textContent`, nunca como HTML.

## Qué va en cada archivo

### `index.html (P2)`

- Calendario.

### `login.html (P1)`

- Formulario de acceso y errores.

### `evento.html (P2)`

- Detalle, Asistiré, contador y trayectos.

### `hackaton.html (P3)`

- Ficha, equipos, buscador y galería.

### `trayectos.html (P4)`

- Mapa, filtros y solicitud.

### `chat.html (P4)`

- Historial, envío y aviso de solo lectura.

### `agenda.html (P2)`

- Mi agenda y exportación.

### `admin.html (P1)`

- Denuncias, usuarios y eventos.

### `service-worker.js (P2)`

- Caché básica y notificaciones. Falta además un `manifest.webmanifest` para la PWA.

## Qué hace falta para que funcione

- Añadir `app.UseDefaultFiles()` y `app.UseStaticFiles()` en `Program.cs`.
- API disponible.

## Hecho cuando

- [ ] Se ve bien en móvil y escritorio.
- [ ] Cada pantalla trata carga, vacío y error.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `feat/ui-plantilla`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| Plantilla | `Añade la plantilla común de la interfaz` |
| Estáticos | `Sirve los archivos de la interfaz` |
| PWA | `Convierte la web en instalable` |
