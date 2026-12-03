# Propuesta de reparto del trabajo (4 personas)

Cada persona es dueña de un bloque completo: datos, API, pantallas y pruebas.

## Bloques

| | P1 · Acceso y administración | P2 · Eventos y agenda | P3 · Hackatones y equipos | P4 · Coche compartido |
|---|---|---|---|---|
| Especificación | 002 | 003 | 004 | 001 y 005 |
| `src/Tajamar.Web/` | `Acceso/`, `Moderacion/` | `Eventos/`, `Notificaciones/` | `Hackatones/`, `Asistente/` | `Reservas/`, `Conversaciones/` |
| `wwwroot/` | `login.html`, `admin.html` | `index.html`, `evento.html`, `agenda.html`, `js/calendario.js`, `service-worker.js` | `hackaton.html` | `trayectos.html`, `chat.html`, `js/mapa.js`, `js/chat.js` |
| Pruebas | Acceso, Moderación | Eventos | Hackatones | Reservas |

P3 asume además los estilos comunes (`css/estilos.css`) y `js/api.js`.

## Archivos compartidos (donde habrá choques)

| Archivo | Responsable | Regla |
|---|---|---|
| `Program.cs` | P1 | Cada bloque registra lo suyo en un método propio; aquí solo se añade la llamada |
| `Datos/` (DbContext y migraciones) | P2 | Una configuración por entidad en cada bloque. Migraciones de una en una, avisando antes |
| `Tajamar.Web.csproj` | P1 | Avisar antes de añadir paquetes |
| `css/estilos.css`, `js/api.js` | P3 | Los cambios se piden a P3 |
| `README.md`, `docs/`, `.gitignore` | Quien lo necesite | PR pequeño y aparte |

## Orden para no bloquearse

1. **Todos:** fusionar el PR #2 y la estructura.
2. **Todos:** acordar `Usuario` (id, rol, activo) y `Evento` (id, nombre, fecha, lugar).
3. **P1 y P2:** subir esos dos modelos y el DbContext común.
4. **Todos en paralelo.** Hasta que esté el acceso real, usar el acceso de desarrollo con usuarios ficticios.

## Dependencias

| Quién | Necesita | De quién |
|---|---|---|
| P2, P3, P4 | `Usuario` y permisos | P1 |
| P3, P4 | `Evento` | P2 |
| P2 (Mi agenda) | Equipos y viajes | P3, P4. Dejarlo para el final |
| P4 (chat) y P2 (push) | Acordar qué avisos se envían | Entre ambos |

## Forma de trabajar

- Una rama por tarea desde `dev`: `feat/003-crear-evento`.
- PR pequeños, revisados por otra persona. Rotación: P1 revisa a P2, P2 a P3, P3 a P4 y P4 a P1.
- `git pull` de `dev` cada día antes de empezar.
- Nadie edita carpetas de otro bloque sin avisar.

## Nombres

| Bloque | Persona |
|---|---|
| P1 | |
| P2 | |
| P3 | |
| P4 | |
