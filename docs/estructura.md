# Estructura propuesta

Archivos nuevos y qué va en cada uno. Los que ya existen en el repo no se incluyen.


## `.github/workflows/`

- `ci.yml.ejemplo`: Compilar y probar en cada PR hacia dev. Quitar .ejemplo al escribirlo.

## `docs/marca/`

- `colores.md`: Paleta, tipografía y uso del logo.

## `specs/002-acceso-usuarios/`

- `plan.md`: Cómo se resuelve: datos, endpoints, permisos y pruebas.
- `spec.md`: Qué debe hacer: quién actúa, qué cambia y criterios de aceptación.
- `tasks.md`: Tareas en orden, dependencias y evidencia de cada una.

## `specs/003-eventos-calendario/`

- `plan.md`: Cómo se resuelve: datos, endpoints, permisos y pruebas.
- `spec.md`: Qué debe hacer: quién actúa, qué cambia y criterios de aceptación.
- `tasks.md`: Tareas en orden, dependencias y evidencia de cada una.

## `specs/004-hackatones-equipos/`

- `plan.md`: Cómo se resuelve: datos, endpoints, permisos y pruebas.
- `spec.md`: Qué debe hacer: quién actúa, qué cambia y criterios de aceptación.
- `tasks.md`: Tareas en orden, dependencias y evidencia de cada una.

## `src/Tajamar.Web/Acceso/`

- `AccesoEndpoints.cs`: Inicio y cierre de sesión.
- `Permisos.cs`: Políticas: usuario activo y ADMINISTRADOR.
- `Usuario.cs`: Usuario, rol y estado activo (tablas de Tajamar).

## `src/Tajamar.Web/Asistente/`

- `AsistenteEndpoints.cs`: Preguntas sobre eventos y hackatones con la API de Claude. La clave va fuera del repo.

## `src/Tajamar.Web/Datos/`

- `LEEME.md`: Destino del DbContext y las migraciones comunes. Mover después de fusionar el PR #2.

## `src/Tajamar.Web/Eventos/`

- `AgendaEndpoints.cs`: Mi agenda y exportación .ics.
- `Asistencia.cs`: Relación usuario-evento (botón Asistiré).
- `AsistenciaEndpoints.cs`: Apuntarse y contador de asistentes.
- `Evento.cs`: Nombre, dirección, fecha, hora, web y finalización.
- `EventosEndpoints.cs`: Crear, listar, consultar; aviso de duplicado por web y fecha.

## `src/Tajamar.Web/Hackatones/`

- `Equipo.cs`: Equipo, capacidad, miembros y habilidades.
- `EquiposEndpoints.cs`: Crear, entrar, salir y buscar; un equipo por usuario y hackatón.
- `Hackaton.cs`: Ficha vinculada a un único evento.
- `HackatonesEndpoints.cs`: Descripción, resultados, galería y enlaces.

## `src/Tajamar.Web/Moderacion/`

- `AdminEndpoints.cs`: Panel: usuarios, eventos y denuncias.
- `Denuncia.cs`: Denuncias y bloqueos.
- `ModeracionEndpoints.cs`: Denunciar y bloquear.

## `src/Tajamar.Web/Notificaciones/`

- `PushServicio.cs`: Notificaciones push.
- `Recordatorios.cs`: Recordatorios y enlaces a calendarios.
- `TelegramServicio.cs`: Bot de Telegram.

## `src/Tajamar.Web/Reservas/`

- `Parada.cs`: Paradas y puntos de recogida acordados.
- `PublicacionEndpoints.cs`: El conductor publica o cancela un trayecto.
- `RutasServicio.cs`: Cálculo de ruta con OpenRouteService.

## `src/Tajamar.Web/wwwroot/`

- `admin.html`: Panel de administración.
- `agenda.html`: Mi agenda.
- `chat.html`: Conversaciones.

## `src/Tajamar.Web/wwwroot/css/`

- `estilos.css`: Colores y estilos comunes.

## `src/Tajamar.Web/wwwroot/`

- `evento.html`: Detalle de evento.
- `hackaton.html`: Ficha y equipos.
- `index.html`: Portada con el calendario.

## `src/Tajamar.Web/wwwroot/js/`

- `api.js`: Llamadas a la API.
- `calendario.js`: Vistas mes, semana, día y agenda.
- `chat.js`: Conexión SignalR.
- `mapa.js`: Leaflet y OpenStreetMap.

## `src/Tajamar.Web/wwwroot/`

- `login.html`: Acceso.
- `service-worker.js`: PWA y notificaciones.
- `trayectos.html`: Mapa y búsqueda de viajes.

## `tests/Tajamar.IntegrationTests/`

- `AccesoTests.cs`: Pruebas de integración de Acceso: casos válidos, permisos y errores.
- `EventosTests.cs`: Pruebas de integración de Eventos: casos válidos, permisos y errores.
- `HackatonesTests.cs`: Pruebas de integración de Hackatones: casos válidos, permisos y errores.
- `ModeracionTests.cs`: Pruebas de integración de Moderacion: casos válidos, permisos y errores.
