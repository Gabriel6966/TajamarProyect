# T010 · Denuncias de mensajes

Gabriel aprobó el alcance de T010. La rama `codex/002-t010-denuncias-chat` parte de `dev` en `7f4d5b24a8554fd37d9bb52155e7d5b040fc016c`. Gabriel confirmó el visto bueno de Adriana a la tabla y a su índice único filtrado. [AC-10](spec.md#criterios-de-aceptación) · [D05](spec.md#decisiones-de-diseño).

## Comportamiento

- Una cuenta activa puede denunciar un mensaje ajeno solo si puede leer su conversación. La autorización se comprueba en el servidor y también se aplica al historial en solo lectura.
- El formulario ofrece **Acoso o insultos**, **Spam** y **Otro**. El comentario se muestra y se exige solo para **Otro**. La longitud admitida es de 10 a 500 caracteres después de recortar espacios. El servidor aplica la misma regla.
- La denuncia se confirma como **Pendiente**. Repetir el mismo mensaje mientras esté pendiente devuelve «Ya has denunciado este mensaje». Otro denunciante u otro mensaje del mismo autor pueden dar lugar a registros distintos.
- Se conserva una referencia al mensaje existente. El alta no envía notificaciones ni cambia el chat.

## Esquema y migración

La migración `20261213205044_AnadirDenuncias` añade la tabla `Denuncias`. El servidor escribe dentro de la transacción que protege los permisos de lectura y actividad de la cuenta. Devuelve el identificador después de confirmar el alta. [Migración de EF Core](../../src/Tajamar.Web/Datos/Migrations/20261213205044_AnadirDenuncias.cs).

| Columna | Almacenamiento |
|---|---|
| `Id` | `int IDENTITY`, clave primaria y referencia del acuse. |
| `MensajeId` | `int` requerido, FK a `Mensajes.Id`. Desde esa fila se obtiene el autor y el chat. |
| `DenuncianteId` | `int` requerido, FK a `UsuariosPrueba.Id`. Sale de la sesión. |
| `Categoria` | `tinyint` requerido. Valores 1, 2 y 3 para Acoso o insultos, Spam y Otro. |
| `Comentario` | `nvarchar(500)` nullable. Requerido solo para Otro. Se guarda recortado y con 10 a 500 caracteres. |
| `CreadaEn` | `datetimeoffset` requerido. El servidor registra la fecha en UTC. |
| `Estado` | `tinyint` requerido. El alta usa `Pendiente = 0`. El fixture usa `Resuelta = 1` para comprobar el filtro. La resolución pertenece a T012. |

Las claves foráneas conservan las referencias sin borrado en cascada. El índice único sobre `(DenuncianteId, MensajeId)` con filtro `[Estado] = 0` impide dos pendientes simultáneas. La comprobación dentro de la transacción devuelve `409` para duplicados esperados antes de intentar otra escritura. El servidor también traduce a `409` una infracción de ese índice. La clave foránea a `Mensajes` tiene su índice auxiliar por `MensajeId`.

## Contrato del alta

`POST /api/denuncias` recibe `mensajeId`, `categoria` y, para Otro, `comentario`. En el acceso con cookie exige el token CSRF de la aplicación. La primera confirmación devuelve `201` con `id` y `estado = "Pendiente"`. Un duplicado devuelve `409` con el mensaje acordado. Un mensaje inexistente o fuera del historial autorizado devuelve `404`. El propio se rechaza con `403`. Un formulario inválido o sin CSRF válido en el modo cookie devuelve `400`. Una sesión ausente o revocada devuelve `401`.

## Verificación y relevo

La actualización desde `20261212210820_AnadirPush` se comprobó en LocalDB temporal con historial previo. Las pruebas verifican el guardado con datos ficticios, incluidos los envíos simultáneos de la misma pareja y una nueva pendiente cuando la anterior se encuentra resuelta en el fixture. [Comprobaciones de T010](tasks.md#comprobaciones-de-t010).

T012 recibirá el contrato para construir la cola y la resolución. La interfaz administrativa corresponde a T013.
