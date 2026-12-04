using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Reservas;
using Tajamar.Web.Datos;

namespace Tajamar.IntegrationTests;

internal sealed class BaseSqlTemporal : IAsyncDisposable
{
    private readonly string conexionMaster;
    private readonly string nombreBase;
    private readonly DbContextOptions<TajamarDbContext> opciones;

    private BaseSqlTemporal(SqlConnectionStringBuilder conexion)
    {
        conexionMaster = conexion.ConnectionString;
        nombreBase = $"TajamarTests_{Guid.NewGuid():N}";
        conexion.InitialCatalog = nombreBase;
        CadenaConexion = conexion.ConnectionString;
        opciones = new DbContextOptionsBuilder<TajamarDbContext>()
            .UseSqlServer(CadenaConexion)
            .Options;
    }

    public string CadenaConexion { get; }

    public static async Task<BaseSqlTemporal> CrearAsync()
    {
        var cadena = Environment.GetEnvironmentVariable("TAJAMAR_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(cadena))
        {
            if (!OperatingSystem.IsWindows())
                throw new InvalidOperationException("Configura TAJAMAR_TEST_SQLSERVER con una conexión a master en SQL Server.");

            cadena = @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true";
        }

        var conexion = new SqlConnectionStringBuilder(cadena);
        if ((!string.IsNullOrEmpty(conexion.InitialCatalog) &&
             !string.Equals(conexion.InitialCatalog, "master", StringComparison.OrdinalIgnoreCase)) ||
            !string.IsNullOrEmpty(conexion.AttachDBFilename))
        {
            throw new InvalidOperationException("La conexión de pruebas debe apuntar a master y no debe adjuntar archivos.");
        }

        conexion.InitialCatalog = "master";
        conexion.Pooling = false;
        var baseTemporal = new BaseSqlTemporal(conexion);
        // Si el nombre ya existe, CREATE falla y nadie recibe un objeto que pueda borrarlo.
        await baseTemporal.EjecutarEnMasterAsync($"CREATE DATABASE [{baseTemporal.nombreBase}]");
        return baseTemporal;
    }

    public TajamarDbContext AbrirContexto() => new(opciones);

    public async ValueTask DisposeAsync()
    {
        await EjecutarEnMasterAsync($"DROP DATABASE [{nombreBase}]");
    }

    private async Task EjecutarEnMasterAsync(string sentencia)
    {
        await using var conexion = new SqlConnection(conexionMaster);
        await conexion.OpenAsync();
        await using var comando = conexion.CreateCommand();
        comando.CommandText = sentencia;
        await comando.ExecuteNonQueryAsync();
    }
}
