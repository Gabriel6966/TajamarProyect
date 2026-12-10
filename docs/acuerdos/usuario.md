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
| `Activo` | bool | Se consulta en `UsuarioPrueba`. El mapeo con `ESTADO = 1` se verifica en T004 |
| `Rol` (nuevo) | Alumno, Profesor, Administrador | Permisos |

- Mantener `UsuarioPrueba` hasta tener el esquema real.
- La propuesta de incorporar `Rol` en la misma migración que `Evento` sigue pendiente de revisión y coordinación con Adriana (P2).
- El usuario actual se obtiene en el servidor con `AccesoDesarrollo.ObtenerUsuarioId`.
- Ningún bloque recibe el id del usuario actual en el cuerpo de la petición.
- Políticas: usuario activo (ya existe) y administrador (P1).
- Solo P1 modifica el modelo de usuario.

## Confirmaciones de Tajamar para T004

- [ ] Esquema y claves de las cuatro tablas, incluido el tipo del ID externo.
- [ ] Correspondencia del ID externo con el `UsuarioId` interno de tipo `int`.
- [ ] Origen y correspondencia de los roles y del estado de la cuenta, incluida la regla `ESTADO = 1`.
- [ ] Mecanismo que valida las credenciales y significado del hash repetido.
- [ ] Entorno autorizado de pruebas con datos de pruebas.

El acceso real depende de estas confirmaciones. [Plan de la 002](../../specs/002-acceso-usuarios/plan.md#confirmaciones-para-el-acceso-real).
