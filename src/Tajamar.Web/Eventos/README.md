# Eventos, calendario y agenda

**Carpeta:** `src/Tajamar.Web/Eventos/` · **Responsable propuesto:** P2

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Publicar eventos, confirmar asistencia y ver la agenda personal.

## Requisitos

- Cualquier usuario registrado y activo puede publicar.
- Datos: nombre, dirección, fecha, hora y estado de finalización. Web obligatoria en eventos y opcional en hackatones.
- Si hay web y ya existe un evento con la misma web y fecha, se muestra un **aviso**.
- Asistiré registra la asistencia, actualiza el contador y da acceso a los trayectos vinculados.
- Si cambia la hora o se cancela, se avisa a asistentes y conductores vinculados.
- ❓ Plazo de respuesta del conductor. ❓ Quién puede editar o cancelar un evento.

## Qué va en cada archivo

### `Evento.cs`

- `Id` (IDENTITY), `CreadorId`, `Nombre`, `Direccion`, `FechaHora`, `Web?`, `Finalizado`, `Cancelado`.
- Longitudes máximas y campos obligatorios.

### `Asistencia.cs`

- `EventoId`, `UsuarioId`, `CreadaEn`.
- Índice único `(EventoId, UsuarioId)`.

### `EventosEndpoints.cs`

- `GET /api/eventos?desde&hasta`
- `GET /api/eventos/{id}`
- `POST /api/eventos` (devuelve el aviso de posible duplicado)
- `PUT /api/eventos/{id}`

### `AsistenciaEndpoints.cs`

- `PUT /api/eventos/{id}/asistencia`: repetirlo no duplica.
- `DELETE /api/eventos/{id}/asistencia`
- El contador se calcula contando asistencias.

### `AgendaEndpoints.cs`

- `GET /api/agenda`: eventos, hackatones, equipos y viajes del usuario.
- `GET /api/agenda.ics`: exportación de calendario.

## Qué hace falta para que funcione

- `Usuario` y permisos (P1).
- DbContext común y migración.
- Pantallas `index.html`, `evento.html`, `agenda.html`.
- Guardar fechas como `DateTimeOffset`.

## Hecho cuando

- [ ] Se puede crear, listar y consultar un evento.
- [ ] El duplicado muestra aviso.
- [ ] Dos clics en Asistiré cuentan una vez.
- [ ] Pruebas en `EventosTests.cs` ejecutadas.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `feat/003-eventos`
- `feat/003-asistencia`
- `feat/003-agenda`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| Especificación | `Define la especificación de eventos y calendario` |
| Modelo | `Añade el modelo de eventos y asistencia` |
| Crear y listar | `Permite publicar y consultar eventos` |
| Duplicados | `Avisa de eventos con la misma web y fecha` |
| Asistiré | `Registra la asistencia y actualiza el contador` |
| Agenda | `Reúne las actividades del usuario en Mi agenda` |
| .ics | `Exporta la agenda en formato ics` |
| Pruebas | `Prueba los eventos y la asistencia` |
