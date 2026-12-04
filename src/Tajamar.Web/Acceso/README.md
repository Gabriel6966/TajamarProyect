# Acceso y usuarios

**Carpeta:** `src/Tajamar.Web/Acceso/` · **Responsable propuesto:** P1

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Identifica quién es cada usuario y qué puede hacer. El resto de bloques depende de esto.

## Requisitos

- Solo acceden y crean contenido los usuarios con `ESTADO = 1`.
- Roles existentes: profesor, alumno y administrador.
- Se reutilizan `ROLESCHARLASTAJAMAR`, `CURSOSTAJAMAR`, `USUARIOSTAJAMAR` y `CURSOSUSUARIOSTAJAMAR`, con identificadores manuales.
- El servidor valida identidad y permisos en cada operación; el id de usuario nunca se toma del cuerpo de la petición.
- ❓ Cómo se validan hoy las credenciales y qué representa el hash repetido. Migrar a `PasswordHasher` es solo una propuesta.

## Qué va en cada archivo

### `Usuario.cs`

- Entidad mapeada a `USUARIOSTAJAMAR`: id, nombre, rol, estado.
- ❓ Nombres y tipos de columnas: pedir el esquema real.
- Marcar las tablas heredadas con `ExcludeFromMigrations()` para que EF no las cree ni las altere.

### `AccesoEndpoints.cs`

- `POST /api/sesion`: iniciar sesión.
- `DELETE /api/sesion`: cerrar sesión.
- `GET /api/sesion`: usuario actual y rol.
- Respuesta de error igual si falla el usuario o la contraseña.

### `Permisos.cs`

- Política `UsuarioActivo`: autenticado y `ESTADO = 1`, comprobado contra la base.
- Política `Administrador`.

### `AccesoDesarrollo.cs (ya existe en la rama de reservas)`

- Sesión ficticia solo en `Development` y desde el propio equipo. Se usa hasta tener el acceso real.

## Qué hace falta para que funcione

- Registrar autenticación y autorización en `Program.cs`.
- Ahora la API solo se publica en `Development`: habrá que sacarla de esa condición cuando exista acceso real.
- Cadena de conexión fuera del repo (`ConnectionStrings__Tajamar` o `dotnet user-secrets`).
- Usuarios ficticios para pruebas.

## Hecho cuando

- [ ] Un usuario inactivo no puede operar, aunque conserve su token.
- [ ] Un no administrador recibe `403` en rutas de administración.
- [ ] Pruebas en `AccesoTests.cs` ejecutadas.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `feat/002-acceso-usuarios`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| Especificación | `Define la especificación de acceso y usuarios` |
| Modelo | `Añade el modelo de usuario sobre las tablas de Tajamar` |
| Sesión | `Implementa el inicio y cierre de sesión` |
| Permisos | `Añade las políticas de usuario activo y administrador` |
| Pruebas | `Prueba el acceso de usuarios activos e inactivos` |

## ⚠️ Ojo

- No uséis cuentas ni datos reales hasta aclarar las credenciales.
