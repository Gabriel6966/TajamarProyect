# Pruebas de integración

**Carpeta:** `tests/Tajamar.IntegrationTests/` · **Responsable propuesto:** Cada persona las de su bloque

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Comprueban la aplicación contra SQL Server real.

## Requisitos

- .NET 10, xUnit y SQL Server o LocalDB.
- Base temporal por prueba y solo datos ficticios.
- Cubrir caso válido, permisos, errores y concurrencia.

## Qué va en cada archivo

### `Ya existen en la rama de reservas`

- `BaseSqlTemporal.cs`, `SolicitudesSqlServerTests*.cs`, `TrayectosSqlServerTests.cs`.

### `AccesoTests.cs`

- Activo, inactivo, roles.

### `EventosTests.cs`

- Crear, duplicado, asistencia repetida.

### `HackatonesTests.cs`

- Última plaza simultánea y un equipo por hackatón.

### `ModeracionTests.cs`

- Permisos de administrador y denuncias.

## Qué hace falta para que funcione

- Fuera de Windows definir `TAJAMAR_TEST_SQLSERVER` apuntando a `master`.
- El usuario SQL debe poder crear y borrar bases.
- `dotnet test Tajamar.slnx`

## Hecho cuando

- [ ] Todas pasan en local y en CI.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `La misma rama de la funcionalidad`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| Por bloque | `Prueba <comportamiento>` |
