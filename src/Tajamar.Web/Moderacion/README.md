# Moderación y administración

**Carpeta:** `src/Tajamar.Web/Moderacion/` · **Responsable propuesto:** P1

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Denunciar, bloquear y administrar.

## Requisitos

- Denuncias y bloqueo entre usuarios.
- El rol ADMINISTRADOR gestiona usuarios, eventos y denuncias.
- ❓ Qué efecto tiene un bloqueo (chat, viajes, equipos). ❓ Estados de una denuncia.

## Qué va en cada archivo

### `Denuncia.cs`

- `Denuncia`: autor, tipo y id de lo denunciado, motivo, estado, fecha.
- `Bloqueo`: quién bloquea a quién, único por pareja.

### `ModeracionEndpoints.cs`

- `POST /api/denuncias`
- `PUT` y `DELETE /api/bloqueos/{usuarioId}`

### `AdminEndpoints.cs`

- `GET /api/admin/denuncias`
- `PUT /api/admin/denuncias/{id}`
- Gestión de usuarios y eventos.
- Todo protegido con la política `Administrador`.

## Qué hace falta para que funcione

- Acceso y roles.
- Pantalla `admin.html`.

## Hecho cuando

- [ ] Un usuario normal recibe `403`.
- [ ] Una denuncia se puede crear y resolver.
- [ ] Pruebas en `ModeracionTests.cs` ejecutadas.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `feat/007-moderacion`
- `feat/007-panel-admin`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| Denuncias | `Permite denunciar contenido y usuarios` |
| Bloqueos | `Permite bloquear usuarios` |
| Panel | `Añade el panel de administración` |
| Pruebas | `Prueba los permisos de moderación` |
