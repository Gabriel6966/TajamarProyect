# Acuerdo: Usuario

## Lo que ya dice el repositorio
- El repositorio prevé reutilizar `ROLESCHARLASTAJAMAR`, `CURSOSTAJAMAR`, `USUARIOSTAJAMAR` y `CURSOSUSUARIOSTAJAMAR`, descritas con identificadores manuales.
- Roles: profesor, alumno y administrador.
- Acceso y creación de contenido solo con `ESTADO = 1`.
- Las migraciones del piloto no incluyen las tablas heredadas.
- El código usa `UsuarioPrueba` (`Id`, `Nombre`, `Activo`).

## Decisiones de Gabriel para revisión del equipo

- `UsuarioId` es el identificador interno estable que comparten los módulos y su tipo es `int`.
- Alumno es el rol de partida para el alcance actual. El contrato conserva Alumno, Profesor y Administrador. Los permisos de administrador requieren una asignación explícita por separado.

El equipo debe revisar el acuerdo y concretar el origen de `Rol` y su asignación en desarrollo. [Identidad y permisos de T002](../../specs/002-acceso-usuarios/identidad-y-permisos.md).

## Propuesta para desarrollo

| Campo | Tipo | Uso |
|---|---|---|
| `Id` | int | Es el `UsuarioId` interno que usan todos los bloques, con tipo confirmado por Gabriel |
| `Nombre` | texto | Mostrar en pantalla |
| `Activo` | bool | Se consulta en `UsuarioPrueba`. El perfil real devuelve `usuario.estadoUsuario` (booleano) |
| `Rol` (nuevo) | Alumno, Profesor, Administrador | Permisos |

- Mantener `UsuarioPrueba` para el acceso de desarrollo hasta integrar el flujo real en T005.
- La propuesta de incorporar `Rol` en la misma migración que `Evento` sigue pendiente de revisión y coordinación con Adriana (P2).
- El usuario actual se obtiene en el servidor con `AccesoDesarrollo.ObtenerUsuarioId`.
- Ningún bloque recibe el id del usuario actual en el cuerpo de la petición.
- Políticas: usuario activo (ya existe) y administrador (P1).
- Solo P1 modifica el modelo de usuario.

## Confirmaciones de Tajamar para T004

El servidor valida con la API de Tajamar, sin comprobar contraseñas en SQL. El perfil devuelve `usuario.idUsuario` (persona), `usuario.estadoUsuario` (estado de la cuenta) y `usuario.idRole` y `usuario.role`. `usuario.idCursoUsuario` identifica una matrícula. El vínculo con el `UsuarioId` interno se concreta en T005. [Contrato y evidencia de T004](../../specs/002-acceso-usuarios/plan.md#confirmaciones-para-el-acceso-real).
