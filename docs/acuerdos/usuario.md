# Acuerdo: Usuario

## Lo que ya dice el repositorio
- Se reutilizan `ROLESCHARLASTAJAMAR`, `CURSOSTAJAMAR`, `USUARIOSTAJAMAR` y `CURSOSUSUARIOSTAJAMAR`, con identificadores manuales.
- Roles: profesor, alumno y administrador.
- Acceso y creación de contenido solo con `ESTADO = 1`.
- Las migraciones del piloto no incluyen las tablas heredadas.
- El código usa `UsuarioPrueba` (`Id`, `Nombre`, `Activo`).

## Propuesta

| Campo | Tipo | Uso |
|---|---|---|
| `Id` | int | Es el `UsuarioId` que usan todos los bloques |
| `Nombre` | texto | Mostrar en pantalla |
| `Activo` | bool | Equivale a `ESTADO = 1` |
| `Rol` (nuevo) | Alumno, Profesor, Administrador | Permisos |

- Mantener `UsuarioPrueba` hasta tener el esquema real.
- `Rol` entra en la misma migración que `Evento`.
- El usuario actual se obtiene en el servidor con `AccesoDesarrollo.ObtenerUsuarioId`.
- Ningún bloque recibe el id del usuario actual en el cuerpo de la petición.
- Políticas: usuario activo (ya existe) y administrador (P1).
- Solo P1 modifica el modelo de usuario.

## Falta pedir a Tajamar
- [ ] `CREATE TABLE` de las cuatro tablas
- [ ] Cómo se validan las credenciales y qué representa el hash repetido
- [ ] Una base de pruebas sin datos reales
- [ ] Confirmar que el id de usuario es `int`

**Riesgo:** pasar al login real depende de esas respuestas.
