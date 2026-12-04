# Quedamos · Guía funcional y técnica para desarrollo

> Aplicación web para alumnado y profesorado de Tajamar: **eventos**, **hackatones con equipos** y **coche compartido**.
> *Quedamos* es un nombre propuesto, pendiente de aprobar.

**Leyenda:** ✅ programado en `feat/001-reserva-plaza` (pendiente de revisión) · 🆕 propuesto · ❓ por decidir

## 1. Mapa del producto

```mermaid
mindmap
  root((Quedamos))
    Eventos
      Calendario
      Asistiré
      Mi agenda
    Hackatones
      Equipos
      Habilidades
      Resultados y galería
    Coche compartido
      Trayectos y mapa
      Solicitud y reserva
      Chats
    Común
      Acceso y roles
      Moderación
      Notificaciones
      Asistente con Claude
```

## 2. Quién usa la aplicación

| Actor | Qué puede hacer |
|---|---|
| Usuario activo (`ESTADO = 1`) | Publicar eventos y hackatones, apuntarse, formar equipos, ofrecer o pedir plaza |
| Conductor | Publicar su trayecto y aceptar o rechazar solicitudes |
| Viajero | Solicitar, retirar o cancelar su plaza |
| Administrador | Gestionar usuarios, eventos y denuncias |

## 3. Arquitectura

Monolito modular: un solo despliegue y una sola base de datos.

```mermaid
flowchart LR
  U[Navegador o PWA] -->|HTTP| API[ASP.NET Core .NET 10]
  U <-->|SignalR| API
  API -->|EF Core| DB[(SQL Server)]
  API --> ORS[OpenRouteService]
  API --> CL[API de Claude]
  API --> TG[Telegram y push]
  U --> MAP[Leaflet y OpenStreetMap]
```

## 4. Modelo de datos (visión funcional)

```mermaid
erDiagram
  USUARIO ||--o{ EVENTO : publica
  USUARIO ||--o{ ASISTENCIA : confirma
  EVENTO ||--o{ ASISTENCIA : recibe
  EVENTO ||--o| HACKATON : amplia
  HACKATON ||--o{ EQUIPO : tiene
  EQUIPO }o--o{ USUARIO : integra
  EVENTO |o--o{ TRAYECTO : destino
  USUARIO ||--o{ TRAYECTO : conduce
  TRAYECTO ||--o{ SOLICITUD : recibe
  USUARIO ||--o{ SOLICITUD : pide
  SOLICITUD ||--|| CONVERSACION : privado
  TRAYECTO ||--o| CONVERSACION : grupo
```

Hoy solo existe la parte de trayectos, solicitudes, conversaciones, mensajes y avisos, con usuarios ficticios (`UsuariosPrueba`).

## 5. Flujo principal: reservar plaza ✅

```mermaid
sequenceDiagram
  actor V as Viajero
  participant A as API
  participant D as SQL Server
  actor C as Conductor
  V->>A: Solicita plaza
  A->>D: Solicitud pendiente y chat privado
  C->>A: Acepta
  A->>D: Bloquea trayecto y comprueba plazas
  D-->>A: Transacción confirmada
  A-->>V: Aviso y acceso al grupo
```

```mermaid
stateDiagram-v2
  [*] --> Pendiente
  Pendiente --> Aceptada: conductor acepta
  Pendiente --> Rechazada: conductor rechaza
  Pendiente --> Retirada: viajero retira
  Pendiente --> Cerrada: se llena el coche
  Aceptada --> Cancelada: viajero se baja
```

El README también prevé cerrar las pendientes si el trayecto se completa o se cancela; eso está 🆕.

### Reglas que no se pueden romper
- Nunca más ocupantes que plazas, aunque haya dos aceptaciones a la vez.
- Una sola solicitud activa por usuario y trayecto.
- El conductor no puede pedir plaza en su propio viaje.
- Cada usuario ve solo sus conversaciones.
- Un solo equipo por usuario y hackatón.
- Las direcciones particulares no se muestran.

## 6. Carpetas y archivos

```
TajamarProyect/
├── docs/        documentación
├── specs/       qué hay que construir, una carpeta por funcionalidad
├── src/         la aplicación
└── tests/       pruebas de integración
```

### Lo que ya hay ✅

| Archivo (`src/Tajamar.Web/`) | Qué hace |
|---|---|
| `Program.cs` | Arranque y rutas de la API |
| `Acceso/AccesoDesarrollo.cs` | Sesión ficticia, solo en desarrollo |
| `Reservas/Trayecto.cs` | Usuario de prueba, trayecto, solicitud y estados |
| `Reservas/Conversacion.cs` | Conversación, miembros, mensajes y avisos |
| `Datos/TajamarDbContext.cs` y `Datos/Configuraciones/` | Tablas, restricciones y bloqueo del trayecto |
| `Reservas/TrayectosEndpoints.cs` | Buscar y consultar trayectos |
| `Reservas/SolicitudesEndpoints.cs` | Solicitar, aceptar, rechazar, retirar y cancelar |
| `Reservas/AvisosEndpoints.cs` | Consultar avisos de cierre |
| `Reservas/ActualizacionesReservas.cs` | Avisos en tiempo real |
| `Conversaciones/ConversacionesEndpoints.cs` | Leer y enviar mensajes |
| `Datos/Migrations/` | Cambios de la base de datos |

### Lo que proponemos 🆕

#### `.github/workflows/`

- `ci.yml.ejemplo`: Compilar y probar en cada PR hacia dev. Quitar .ejemplo al escribirlo.

#### `docs/marca/`

- `colores.md`: Paleta, tipografía y uso del logo.

#### `specs/002-acceso-usuarios/`

- `plan.md`: Cómo se resuelve: datos, endpoints, permisos y pruebas.
- `spec.md`: Qué debe hacer: quién actúa, qué cambia y criterios de aceptación.
- `tasks.md`: Tareas en orden, dependencias y evidencia de cada una.

#### `specs/003-eventos-calendario/`

- `plan.md`: Cómo se resuelve: datos, endpoints, permisos y pruebas.
- `spec.md`: Qué debe hacer: quién actúa, qué cambia y criterios de aceptación.
- `tasks.md`: Tareas en orden, dependencias y evidencia de cada una.

#### `specs/004-hackatones-equipos/`

- `plan.md`: Cómo se resuelve: datos, endpoints, permisos y pruebas.
- `spec.md`: Qué debe hacer: quién actúa, qué cambia y criterios de aceptación.
- `tasks.md`: Tareas en orden, dependencias y evidencia de cada una.

#### `src/Tajamar.Web/Acceso/`

- `AccesoEndpoints.cs`: Inicio y cierre de sesión.
- `Permisos.cs`: Políticas: usuario activo y ADMINISTRADOR.
- `Usuario.cs`: Usuario, rol y estado activo (tablas de Tajamar).

#### `src/Tajamar.Web/Asistente/`

- `AsistenteEndpoints.cs`: Preguntas sobre eventos y hackatones con la API de Claude. La clave va fuera del repo.

#### `src/Tajamar.Web/Datos/`

- `LEEME.md`: Destino del DbContext y las migraciones comunes. Mover después de fusionar el PR #2.

#### `src/Tajamar.Web/Eventos/`

- `AgendaEndpoints.cs`: Mi agenda y exportación .ics.
- `Asistencia.cs`: Relación usuario-evento (botón Asistiré).
- `AsistenciaEndpoints.cs`: Apuntarse y contador de asistentes.
- `Evento.cs`: Nombre, dirección, fecha, hora, web y finalización.
- `EventosEndpoints.cs`: Crear, listar, consultar; aviso de duplicado por web y fecha.

#### `src/Tajamar.Web/Hackatones/`

- `Equipo.cs`: Equipo, capacidad, miembros y habilidades.
- `EquiposEndpoints.cs`: Crear, entrar, salir y buscar; un equipo por usuario y hackatón.
- `Hackaton.cs`: Ficha vinculada a un único evento.
- `HackatonesEndpoints.cs`: Descripción, resultados, galería y enlaces.

#### `src/Tajamar.Web/Moderacion/`

- `AdminEndpoints.cs`: Panel: usuarios, eventos y denuncias.
- `Denuncia.cs`: Denuncias y bloqueos.
- `ModeracionEndpoints.cs`: Denunciar y bloquear.

#### `src/Tajamar.Web/Notificaciones/`

- `PushServicio.cs`: Notificaciones push.
- `Recordatorios.cs`: Recordatorios y enlaces a calendarios.
- `TelegramServicio.cs`: Bot de Telegram.

#### `src/Tajamar.Web/Reservas/`

- `Parada.cs`: Paradas y puntos de recogida acordados.
- `PublicacionEndpoints.cs`: El conductor publica o cancela un trayecto.
- `RutasServicio.cs`: Cálculo de ruta con OpenRouteService.

#### `src/Tajamar.Web/wwwroot/`

- `admin.html`: Panel de administración.
- `agenda.html`: Mi agenda.
- `chat.html`: Conversaciones.

#### `src/Tajamar.Web/wwwroot/css/`

- `estilos.css`: Colores y estilos comunes.

#### `src/Tajamar.Web/wwwroot/`

- `evento.html`: Detalle de evento.
- `hackaton.html`: Ficha y equipos.
- `index.html`: Portada con el calendario.

#### `src/Tajamar.Web/wwwroot/js/`

- `api.js`: Llamadas a la API.
- `calendario.js`: Vistas mes, semana, día y agenda.
- `chat.js`: Conexión SignalR.
- `mapa.js`: Leaflet y OpenStreetMap.

#### `src/Tajamar.Web/wwwroot/`

- `login.html`: Acceso.
- `service-worker.js`: PWA y notificaciones.
- `trayectos.html`: Mapa y búsqueda de viajes.

#### `tests/Tajamar.IntegrationTests/`

- `AccesoTests.cs`: Pruebas de integración de Acceso: casos válidos, permisos y errores.
- `EventosTests.cs`: Pruebas de integración de Eventos: casos válidos, permisos y errores.
- `HackatonesTests.cs`: Pruebas de integración de Hackatones: casos válidos, permisos y errores.
- `ModeracionTests.cs`: Pruebas de integración de Moderacion: casos válidos, permisos y errores.

## 7. Reparto de roles

| Persona | Desarrolla | Rol transversal | Revisa a |
|---|---|---|---|
| P1 | Acceso, moderación, administración | Responsable técnico: arquitectura y `Program.cs` | P2 |
| P2 | Eventos, agenda, notificaciones | Datos: DbContext y migraciones | P3 |
| P3 | Hackatones, equipos, asistente | Diseño de interfaz y estilos | P4 |
| P4 | Coche compartido y chats | Calidad: CI y pruebas | P1 |

Análisis funcional y facilitación (Scrum Master) pueden rotar cada sprint.

## 8. Tareas

| ID | Tarea | Quién | Depende de |
|---|---|---|---|
| T-01 | Revisar y fusionar el PR #2 | Todos | |
| T-02 | Aprobar nombre, estructura y frontend ❓ | Todos | |
| T-03 | Modelo `Usuario` y acceso | P1 | T-01 |
| T-04 | CI | P4 | T-01 |
| T-05 | Modelo `Evento` y DbContext común | P2 | T-03 |
| T-06 | Plantilla y estilos comunes | P3 | T-02 |
| T-07 | Roles, denuncias y panel | P1 | T-03 |
| T-08 | Calendario y Asistiré | P2 | T-05, T-06 |
| T-09 | Hackatones y equipos | P3 | T-05, T-06 |
| T-10 | Publicar trayectos, mapa y pantallas de reserva | P4 | T-05, T-06 |
| T-11 | Mi agenda y notificaciones | P2 | T-09, T-10 |
| T-12 | Asistente con Claude | P3 | T-08, T-09 |

```mermaid
flowchart LR
  T01 --> T03 --> T05
  T01 --> T04
  T02 --> T06
  T03 --> T07
  T05 --> T08 & T09 & T10
  T06 --> T08 & T09 & T10
  T09 & T10 --> T11
  T08 & T09 --> T12
```

**Hecho** = criterios acordados, pruebas ejecutadas y PR a `dev` aprobado por otra persona.

## 9. Decisiones abiertas ❓
- Tecnología del frontend.
- Validación de credenciales con las cuentas de Tajamar.
- ¿Se puede cancelar una reserva de un viaje ya pasado? El código actual lo permite.
- Chat privado tras aceptar o retirar.
- Plazo de respuesta del conductor ante cambios de un evento.
- Fechas del curso 3597.
