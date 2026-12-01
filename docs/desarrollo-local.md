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

El usuario de prueba necesita poder crear y eliminar su propia base en esa instancia. Cada prueba crea una base vacía llamada `TajamarTests_<identificador aleatorio>` y aplica la migración `InicialReservas`. Las pruebas de solicitudes arrancan la web en un puerto local y usan usuarios ficticios y un trayecto de esa base. El caso del doble envío sincroniza dos peticiones con conexiones SQL distintas. Cada prueba elimina su base al terminar.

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
SELECT @viajeroId AS ViajeroId, CONVERT(int, SCOPE_IDENTITY()) AS TrayectoId;
```

Con la web arrancada, introduce los dos identificadores que devuelve el SQL.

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

## Retomar el piloto

La rama del piloto es `feat/001-reserva-plaza` y su PR apunta a `dev`. Sigue las [tareas del piloto](../specs/001-reserva-plaza/tasks.md) y registra ahí la evidencia al terminar cada tarea.
