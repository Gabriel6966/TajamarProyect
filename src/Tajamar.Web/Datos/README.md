# Datos

Contexto único de EF Core (`TajamarDbContext`), configuraciones y migraciones.

## Reglas del README del proyecto
- Las tablas nuevas usan claves `IDENTITY`.
- `ROLESCHARLASTAJAMAR`, `CURSOSTAJAMAR`, `USUARIOSTAJAMAR` y `CURSOSUSUARIOSTAJAMAR` se reutilizan, con identificadores manuales. Las migraciones no deben crearlas ni alterarlas.
- Solo acceden y crean contenido los usuarios con `ESTADO = 1`.
- Un equipo por usuario y hackatón: índice único `(IDHACKATON, IDUSUARIO)`.
- Las plazas se asignan en una transacción que comprueba la disponibilidad.
- Una sola solicitud activa por usuario y trayecto; el conductor no puede solicitar la suya.

## Cómo añadir una entidad
1. La clase va en la carpeta de su bloque.
2. Su configuración va en `Configuraciones/<Entidad>Configuracion.cs`.
3. Añade el `DbSet` en `TajamarDbContext`.
4. Crea la migración, de una en una y avisando al equipo:
   `dotnet ef migrations add Nombre --project src/Tajamar.Web --output-dir Datos/Migrations`

Todavía se usa `UsuarioPrueba`: falta el esquema real de las tablas de Tajamar.
