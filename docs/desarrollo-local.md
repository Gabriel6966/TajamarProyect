# Ejecutar el piloto de reservas

Desde la raíz del repositorio se necesita el SDK de .NET 10 y acceso a SQL Server de desarrollo. En Windows, el proyecto y las pruebas admiten la instancia LocalDB `(localdb)\MSSQLLocalDB`. Los comandos siguientes usan PowerShell.

## Compilar y ejecutar las pruebas

```powershell
dotnet tool restore
dotnet restore Tajamar.slnx
dotnet build Tajamar.slnx --no-restore
dotnet test Tajamar.slnx --no-build
```

La prueba usa LocalDB por defecto en Windows. Para usar otra instancia de pruebas, configura `TAJAMAR_TEST_SQLSERVER` antes de ejecutar `dotnet test`. Por ejemplo, con una instancia local llamada `DEVELOPER` y autenticación de Windows:

```powershell
$env:TAJAMAR_TEST_SQLSERVER = 'Server=.\DEVELOPER;Database=master;Integrated Security=true;TrustServerCertificate=true'
```

El usuario de prueba necesita poder crear y eliminar su propia base en esa instancia. Cada prueba crea una base vacía llamada `TajamarTests_<identificador aleatorio>` y aplica la migración `InicialReservas`. Las pruebas de solicitudes arrancan la web en un puerto local y usan usuarios ficticios y un trayecto de esa base. El doble envío y la aceptación simultánea con una retirada se prueban con dos conexiones SQL distintas. Cada prueba elimina su base al terminar.

## Arrancar la web en desarrollo

Para disponer de una base persistente local se puede aplicar la migración sobre `TajamarDesarrollo`. El entorno `Development` carga la conexión de LocalDB incluida en el proyecto. Para usar otro SQL Server de desarrollo, define `ConnectionStrings__Tajamar` con una cadena que apunte a una base dedicada al piloto. Las credenciales se configuran en el entorno de cada persona.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project src/Tajamar.Web
dotnet run --no-build --project src/Tajamar.Web -- --urls http://localhost:5080
```

Abre `http://localhost:5080/health` para comprobar que la web responde. La prueba de integración verifica por separado la conexión, la migración y la persistencia en SQL Server.

## Solicitar plaza y consultar el privado

En `Development` puedes abrir sesión con un usuario ficticio activo desde el mismo equipo. Para preparar datos de prueba, ejecuta este SQL en la base de desarrollo del piloto.

```sql
INSERT INTO UsuariosPrueba (Nombre, Activo) VALUES (N'Conductor ficticio', 1);
DECLARE @conductorId int = CONVERT(int, SCOPE_IDENTITY());

INSERT INTO UsuariosPrueba (Nombre, Activo) VALUES (N'Viajero ficticio', 1);
DECLARE @viajeroId int = CONVERT(int, SCOPE_IDENTITY());

INSERT INTO Trayectos (ConductorId, Capacidad, Salida, Publicado)
VALUES (@conductorId, 1, DATEADD(day, 1, SYSDATETIMEOFFSET()), 1);
SELECT @conductorId AS ConductorId, @viajeroId AS ViajeroId, CONVERT(int, SCOPE_IDENTITY()) AS TrayectoId;
```

Con la web arrancada, introduce los identificadores del viajero y del trayecto.

```powershell
$api = 'http://localhost:5080/api'
$viajeroId = [int](Read-Host 'ViajeroId')
$trayectoId = [int](Read-Host 'TrayectoId')
$sesion = Invoke-RestMethod -Method Post -Uri "$api/desarrollo/sesion" -ContentType 'application/json' `
    -Body (@{ usuarioId = $viajeroId } | ConvertTo-Json)
$headers = @{ Authorization = "Bearer $($sesion.accessToken)" }
$solicitud = Invoke-RestMethod -Method Post -Uri "$api/trayectos/$trayectoId/solicitudes" -Headers $headers
$solicitud
Invoke-RestMethod -Uri "$api/conversaciones/$($solicitud.conversacionId)" -Headers $headers
```

La creación devuelve `201` con los identificadores de la solicitud y el chat. Al repetir la petición con la misma identidad devuelve `409` y persiste una sola solicitud activa.

## Aceptar, rechazar o retirar una solicitud

Las tres acciones reciben una petición `POST` sin cuerpo. Usa el token del actor correspondiente y una solicitud en estado `Pendiente`.

| Ruta | Actor |
|---|---|
| `/api/trayectos/{trayectoId}/solicitudes/{solicitudId}/aceptar` | Conductor |
| `/api/trayectos/{trayectoId}/solicitudes/{solicitudId}/rechazar` | Conductor |
| `/api/trayectos/{trayectoId}/solicitudes/{solicitudId}/retirar` | Solicitante |

Una decisión válida devuelve `200` con el estado guardado. La aceptación devuelve también `grupoId`. El conductor y los ocupantes pueden consultar el grupo en `GET /api/conversaciones/{grupoId}`. Si la solicitud ya se resolvió, la respuesta `409` incluye el estado vigente.

Para comprobar el cierre del chat privado, envía primero un mensaje mediante `POST /api/conversaciones/{conversacionId}/mensajes` con el cuerpo `{"texto":"Mensaje de prueba"}` y el token de uno de los dos participantes. Tras el rechazo, un nuevo envío devuelve `409`. Ambos participantes pueden consultar el historial con `GET /api/conversaciones/{conversacionId}`.

## Retomar el piloto

La rama del piloto es `feat/001-reserva-plaza` y su PR apunta a `dev`. Sigue las [tareas del piloto](../specs/001-reserva-plaza/tasks.md) y registra ahí la evidencia al terminar cada tarea.
