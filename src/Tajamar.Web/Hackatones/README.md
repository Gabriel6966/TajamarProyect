# Hackatones y equipos

**Carpeta:** `src/Tajamar.Web/Hackatones/` · **Responsable propuesto:** P3

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Ficha de hackatón, equipos y resultados.

## Requisitos

- Cada hackatón se vincula a **un único** evento; fecha y lugar viven en el evento.
- La ficha añade descripción, equipos, resultados y galería.
- Equipos públicos; quien crea fija la capacidad.
- Un solo equipo por usuario y hackatón: índice único `(IDHACKATON, IDUSUARIO)`.
- El buscador usa habilidades para sugerir equipos.
- Al finalizar se añaden enlaces a repositorios y demos.
- ❓ Qué pasa si sale quien creó el equipo. ❓ Quién sube resultados y fotos, y dónde se guardan.

## Qué va en cada archivo

### `Hackaton.cs`

- `Id`, `EventoId` (único), `Descripcion`, `Resultados`.
- Elementos de galería: URL y autor.

### `Equipo.cs`

- `Equipo`: `Id`, `HackatonId`, `Nombre`, `Capacidad` > 0, `RepositorioUrl?`, `DemoUrl?`.
- `MiembroEquipo`: `HackatonId`, `EquipoId`, `UsuarioId`.
- Habilidades que ofrece cada usuario y que busca cada equipo.

### `HackatonesEndpoints.cs`

- `POST /api/eventos/{id}/hackaton`
- `GET /api/hackatones/{id}`
- `PUT /api/hackatones/{id}` (descripción, resultados, galería)

### `EquiposEndpoints.cs`

- `GET /api/hackatones/{id}/equipos?habilidad=`
- `POST /api/hackatones/{id}/equipos`
- `PUT` y `DELETE /api/equipos/{id}/miembros/yo`
- Entrar comprueba plazas dentro de una transacción con bloqueo.

## Qué hace falta para que funcione

- `Evento` (P2) y `Usuario` (P1).
- Migración con el índice único.
- Pantalla `hackaton.html`.

## Hecho cuando

- [ ] Dos personas no pueden ocupar a la vez la última plaza.
- [ ] Nadie está en dos equipos del mismo hackatón.
- [ ] Las plazas libres cambian al entrar y salir.
- [ ] Pruebas en `HackatonesTests.cs` ejecutadas.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `feat/004-hackatones`
- `feat/004-equipos`
- `feat/004-habilidades`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| Especificación | `Define la especificación de hackatones y equipos` |
| Ficha | `Vincula la ficha de hackatón con su evento` |
| Equipos | `Permite crear equipos con capacidad` |
| Entrar y salir | `Gestiona las plazas de los equipos` |
| Habilidades | `Sugiere equipos según el perfil buscado` |
| Resultados | `Publica resultados, galería y enlaces` |
| Pruebas | `Prueba el aforo y la unicidad de equipo` |
