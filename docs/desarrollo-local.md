# Ejecutar el piloto de reservas

Desde la raíz del repositorio se necesita el SDK de .NET 10 y acceso a SQL Server de desarrollo. En Windows, el proyecto y las pruebas admiten la instancia LocalDB `(localdb)\MSSQLLocalDB`. Los comandos siguientes usan PowerShell.

## Compilar y comprobar T001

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

El usuario de prueba necesita poder crear y eliminar su propia base en esa instancia. Cada ejecución crea una base vacía llamada `TajamarTests_<identificador aleatorio>`, aplica la migración `InicialReservas`, guarda un conductor, dos viajeros ficticios con distinto estado y un trayecto. Una segunda conexión recupera los datos. Al terminar se elimina la base creada por esa ejecución.

## Arrancar la web en desarrollo

Para disponer de una base persistente local se puede aplicar la migración sobre `TajamarDesarrollo`. El entorno `Development` carga la conexión de LocalDB incluida en el proyecto. Para usar otro SQL Server de desarrollo, define `ConnectionStrings__Tajamar` con una cadena que apunte a una base dedicada al piloto. Las credenciales se configuran en el entorno de cada persona.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project src/Tajamar.Web
dotnet run --no-build --project src/Tajamar.Web -- --urls http://localhost:5080
```

Abre `http://localhost:5080/health` para comprobar que la web responde. La prueba de integración verifica por separado la conexión, la migración y la persistencia en SQL Server.

## Retomar T002

La rama del piloto es `feat/001-reserva-plaza` y su PR apunta a `dev`. Sigue las [tareas del piloto](../specs/001-reserva-plaza/tasks.md) y registra ahí la evidencia al terminar cada tarea.
