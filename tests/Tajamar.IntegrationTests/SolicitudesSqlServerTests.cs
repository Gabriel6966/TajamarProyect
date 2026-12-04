using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Tajamar.Web.Reservas;
using Xunit;
using Xunit.Abstractions;
using Tajamar.Web.Datos;

namespace Tajamar.IntegrationTests;

public sealed partial class SolicitudesSqlServerTests(ITestOutputHelper salidaPrueba) : IAsyncLifetime
{
    private readonly ITestOutputHelper salida = salidaPrueba;
    private BaseSqlTemporal baseTemporal = null!;
    private int conductorId;
    private int viajeroId;
    private int terceroId;
    private int inactivoId;
    private int trayectoId;
    private string RutaSolicitudes => $"/api/trayectos/{trayectoId}/solicitudes";

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();

        var conductor = new UsuarioPrueba { Nombre = "Conductor de prueba", Activo = true };
        var viajero = new UsuarioPrueba { Nombre = "Viajera de prueba", Activo = true };
        var tercero = new UsuarioPrueba { Nombre = "Tercero de prueba", Activo = true };
        var inactivo = new UsuarioPrueba { Nombre = "Viajero inactivo" };
        db.UsuariosPrueba.AddRange(conductor, viajero, tercero, inactivo);
        await db.SaveChangesAsync();

        conductorId = conductor.Id;
        viajeroId = viajero.Id;
        terceroId = tercero.Id;
        inactivoId = inactivo.Id;

        var trayecto = new Trayecto
        {
            ConductorId = conductorId,
            Capacidad = 1,
            Publicado = true,
            Salida = DateTimeOffset.UtcNow.AddDays(1)
        };
        db.Trayectos.Add(trayecto);
        await db.SaveChangesAsync();
        trayectoId = trayecto.Id;
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task CreaSolicitudPendienteYPrivadoParaSusDosParticipantesSinOcuparPlaza()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        using var anonima = await cliente.PostAsync(RutaSolicitudes, content: null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonima.StatusCode);

        await IniciarSesionAsync(cliente, viajeroId);
        using var respuesta = await cliente.PostAsync(RutaSolicitudes, content: null);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var creada = Assert.IsType<RespuestaSolicitud>(await respuesta.Content.ReadFromJsonAsync<RespuestaSolicitud>());
        Assert.Equal(nameof(EstadoSolicitud.Pendiente), creada.Estado);
        var rutaPrivado = $"/api/conversaciones/{creada.ConversacionId}";
        Assert.Equal(rutaPrivado, respuesta.Headers.Location?.OriginalString);

        await using (var db = baseTemporal.AbrirContexto())
        {
            var guardada = await db.Solicitudes.SingleAsync();
            Assert.Equal(creada.SolicitudId, guardada.Id);
            Assert.Equal(viajeroId, guardada.ViajeroId);
            Assert.Equal(EstadoSolicitud.Pendiente, guardada.Estado);
            Assert.Equal(1, await db.Trayectos.Select(t => t.Capacidad).SingleAsync());
            Assert.Equal(0, await db.Solicitudes.CountAsync(s => s.Estado == EstadoSolicitud.Aceptada));

            var privado = await db.Conversaciones.Include(c => c.Miembros).SingleAsync();
            Assert.Equal(creada.ConversacionId, privado.Id);
            Assert.Equal(guardada.Id, privado.SolicitudId);
            Assert.False(privado.EscrituraCerrada);
            Assert.Equal(new[] { conductorId, viajeroId }.Order(), privado.Miembros.Select(m => m.UsuarioId).Order());

            db.Mensajes.Add(new Mensaje
            {
                ConversacionId = privado.Id,
                AutorId = conductorId,
                Texto = "Mensaje de prueba"
            });
            await db.SaveChangesAsync();
        }

        using var conductor = aplicacion.CreateClient();
        await IniciarSesionAsync(conductor, conductorId);
        foreach (var participante in new[] { cliente, conductor })
        {
            var privado = Assert.IsType<RespuestaPrivado>(
                await participante.GetFromJsonAsync<RespuestaPrivado>(rutaPrivado));
            Assert.Equal(creada.SolicitudId, privado.SolicitudId);
            Assert.Equal("Mensaje de prueba", Assert.Single(privado.Mensajes).Texto);
        }

        using var tercero = aplicacion.CreateClient();
        await IniciarSesionAsync(tercero, terceroId);
        using var accesoAjeno = await tercero.GetAsync(rutaPrivado);
        Assert.Equal(HttpStatusCode.NotFound, accesoAjeno.StatusCode);
    }

    [Fact]
    public async Task ImpideQueElConductorSoliciteEnSuPropioTrayecto()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        await IniciarSesionAsync(cliente, conductorId);

        using var respuesta = await cliente.PostAsync(RutaSolicitudes, content: null);
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        await ComprobarSinPrivadosAsync(solicitudesEsperadas: 0);
    }

    [Fact]
    public async Task ImpideSolicitarConUnUsuarioInactivoAunqueConserveSuToken()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        using var sesionInactiva = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = inactivoId });
        Assert.Equal(HttpStatusCode.Forbidden, sesionInactiva.StatusCode);
        await IniciarSesionAsync(cliente, viajeroId);

        await using (var db = baseTemporal.AbrirContexto())
        {
            var viajero = await db.UsuariosPrueba.SingleAsync(u => u.Id == viajeroId);
            viajero.Activo = false;
            await db.SaveChangesAsync();
        }

        using var respuesta = await cliente.PostAsync(RutaSolicitudes, content: null);
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        await ComprobarSinPrivadosAsync(solicitudesEsperadas: 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConservaUnaSolaSolicitudActivaSiElViajeroRepiteLaPeticion(bool simultaneas)
    {
        var barrera = simultaneas ? new BarreraDeTransacciones() : null;
        await using var aplicacion = CrearAplicacion(barrera);
        using var cliente = aplicacion.CreateClient();
        await IniciarSesionAsync(cliente, viajeroId);

        var primeraPeticion = cliente.PostAsync(RutaSolicitudes, content: null);
        if (!simultaneas)
        {
            await primeraPeticion;
        }
        var segundaPeticion = cliente.PostAsync(RutaSolicitudes, content: null);

        await Task.WhenAll(primeraPeticion, segundaPeticion);
        using var primera = await primeraPeticion;
        using var segunda = await segundaPeticion;
        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }.Order(),
            new[] { primera.StatusCode, segunda.StatusCode }.Order());
        if (barrera is not null)
        {
            Assert.Equal(2, barrera.ConexionesDistintas);
        }

        await using var db = baseTemporal.AbrirContexto();
        var solicitud = await db.Solicitudes.SingleAsync();
        Assert.Equal(EstadoSolicitud.Pendiente, solicitud.Estado);
        Assert.Equal(solicitud.Id, await db.Conversaciones.Select(c => c.SolicitudId).SingleAsync());
        Assert.Equal(2, await db.MiembrosConversacion.CountAsync());
    }

    [Theory]
    [InlineData("pasado")]
    [InlineData("sin publicar")]
    [InlineData("lleno")]
    public async Task ImpideSolicitarEnUnTrayectoNoDisponible(string estado)
    {
        await using (var db = baseTemporal.AbrirContexto())
        {
            var trayecto = await db.Trayectos.SingleAsync();
            switch (estado)
            {
                case "pasado":
                    trayecto.Salida = DateTimeOffset.UtcNow.AddDays(-1);
                    break;
                case "sin publicar":
                    trayecto.Publicado = false;
                    break;
                case "lleno":
                    db.Solicitudes.Add(new Solicitud
                    {
                        TrayectoId = trayectoId,
                        ViajeroId = terceroId,
                        Estado = EstadoSolicitud.Aceptada
                    });
                    break;
            }
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        await IniciarSesionAsync(cliente, viajeroId);
        using var respuesta = await cliente.PostAsync(RutaSolicitudes, content: null);
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        await ComprobarSinPrivadosAsync(solicitudesEsperadas: estado == "lleno" ? 1 : 0);
    }

    [Fact]
    public async Task LasRutasParaUsuariosFicticiosSoloExistenEnDesarrollo()
    {
        await using var aplicacion = CrearAplicacion(entorno: "Production");
        using var cliente = aplicacion.CreateClient();

        using var sesion = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = viajeroId });
        using var solicitud = await cliente.PostAsync(RutaSolicitudes, content: null);
        Assert.Equal(HttpStatusCode.NotFound, sesion.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, solicitud.StatusCode);
    }

    private AplicacionPruebas CrearAplicacion(IInterceptor? interceptor = null, string entorno = "Development")
    {
        var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, entorno, interceptor);
        aplicacion.UseKestrel(0);
        return aplicacion;
    }

    private static async Task IniciarSesionAsync(HttpClient cliente, int usuarioId)
    {
        using var respuesta = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = usuarioId });
        respuesta.EnsureSuccessStatusCode();
        var sesion = Assert.IsType<RespuestaSesion>(await respuesta.Content.ReadFromJsonAsync<RespuestaSesion>());
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion.AccessToken);
    }

    private async Task ComprobarSinPrivadosAsync(int solicitudesEsperadas)
    {
        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(solicitudesEsperadas, await db.Solicitudes.CountAsync());
        Assert.False(await db.Conversaciones.AnyAsync());
        Assert.False(await db.MiembrosConversacion.AnyAsync());
    }

    private sealed record RespuestaSesion(string AccessToken);
    private sealed record RespuestaSolicitud(int SolicitudId, int ConversacionId, string Estado);
    private sealed record RespuestaPrivado(int? SolicitudId, bool EscrituraCerrada, IReadOnlyList<RespuestaMensaje> Mensajes);
    private sealed record RespuestaMensaje(string Texto);

    private sealed class AplicacionPruebas(
        string cadenaConexion, string entorno, IInterceptor? interceptor) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(entorno).UseSetting("ConnectionStrings:Tajamar", cadenaConexion);
            if (interceptor is not null)
            {
                builder.ConfigureServices(servicios => servicios
                    .ConfigureDbContext<TajamarDbContext>(opciones => opciones.AddInterceptors(interceptor)));
            }
        }
    }

    private sealed class BarreraDeTransacciones : DbTransactionInterceptor
    {
        private readonly ConcurrentDictionary<Guid, byte> conexiones = new();
        private readonly TaskCompletionSource ambas = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int ConexionesDistintas => conexiones.Count;

        public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default)
        {
            conexiones.TryAdd(((SqlConnection)connection).ClientConnectionId, 0);
            if (conexiones.Count == 2)
            {
                ambas.TrySetResult();
            }

            // Las dos peticiones deben abrir su propia conexión antes de intentar bloquear el trayecto.
            await ambas.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            return result;
        }
    }
}
