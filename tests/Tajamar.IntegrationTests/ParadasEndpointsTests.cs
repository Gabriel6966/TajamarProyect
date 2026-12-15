using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Tajamar.Web.Datos;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class ParadasEndpointsTests : IAsyncLifetime
{
    private const string RespuestaRuta = """
    {
      "type": "FeatureCollection",
      "features": [
        {
          "type": "Feature",
          "properties": { "summary": { "distance": 6420.4, "duration": 730.0 } },
          "geometry": {
            "type": "LineString",
            "coordinates": [[-3.70379, 40.416775], [-3.6908, 40.4065], [-3.655, 40.388]]
          }
        }
      ]
    }
    """;

    private BaseSqlTemporal baseTemporal = null!;
    private int conductorId;
    private int ocupanteId;
    private int solicitanteId;
    private int terceroId;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();

        var conductor = new UsuarioPrueba { Nombre = "Conductor de paradas", Activo = true };
        var ocupante = new UsuarioPrueba { Nombre = "Ocupante de paradas", Activo = true };
        var solicitante = new UsuarioPrueba { Nombre = "Solicitante de parada", Activo = true };
        var tercero = new UsuarioPrueba { Nombre = "Tercero de paradas", Activo = true };
        db.UsuariosPrueba.AddRange(conductor, ocupante, solicitante, tercero);
        await db.SaveChangesAsync();

        conductorId = conductor.Id;
        ocupanteId = ocupante.Id;
        solicitanteId = solicitante.Id;
        terceroId = tercero.Id;
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task ViajeroProponeParadaEnTrayectoAdmitidoYSeLimitaAlSolicitante()
    {
        var (trayectoId, solicitudId) = await CrearTrayectoAsync(admiteParadas: true);
        var manejador = new ManejadorOrs(_ => Task.FromResult(Respuesta(HttpStatusCode.OK, RespuestaRuta)));
        await using var aplicacion = CrearAplicacion(manejador);
        using var solicitante = await ClienteConSesionAsync(aplicacion, solicitanteId);
        using var tercero = await ClienteConSesionAsync(aplicacion, terceroId);

        using var denegada = await tercero.PostAsJsonAsync(
            RutaProponer(trayectoId, solicitudId), NuevaParadaValida());
        Assert.Equal(HttpStatusCode.Forbidden, denegada.StatusCode);

        using var respuesta = await solicitante.PostAsJsonAsync(
            RutaProponer(trayectoId, solicitudId), NuevaParadaValida());
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var propuesta = Assert.IsType<RespuestaParada>(
            await respuesta.Content.ReadFromJsonAsync<RespuestaParada>());
        Assert.Equal(nameof(EstadoParada.Propuesta), propuesta.Estado);
        Assert.Equal(0, manejador.Llamadas);

        await using var db = baseTemporal.AbrirContexto();
        var parada = await db.Paradas.SingleAsync();
        Assert.Equal(trayectoId, parada.TrayectoId);
        Assert.Equal(solicitudId, parada.SolicitudId);
        Assert.Equal(new Coordenada(40.4065m, -3.6908m), new Coordenada(parada.Latitud, parada.Longitud));
        Assert.Equal("Atocha", parada.ZonaAproximada);
        Assert.Equal(EstadoParada.Propuesta, parada.Estado);

        var detalleTercero = Assert.IsType<DetalleConParadas>(
            await tercero.GetFromJsonAsync<DetalleConParadas>($"/api/trayectos/{trayectoId}"));
        Assert.Empty(detalleTercero.Paradas);
        Assert.Null(detalleTercero.MiSolicitud);

        var detalle = Assert.IsType<DetalleConParadas>(await solicitante.GetFromJsonAsync<DetalleConParadas>(
            $"/api/trayectos/{trayectoId}"));
        Assert.NotNull(detalle.MiSolicitud);
        Assert.Equal(solicitudId, detalle.MiSolicitud.Id);
        Assert.Equal("Pendiente", detalle.MiSolicitud.Estado);
        var vistaSolicitante = Assert.Single(detalle.Paradas);
        Assert.Equal("Propuesta", vistaSolicitante.Estado);
        Assert.Equal(40.41m, vistaSolicitante.Latitud);
    }

    [Fact]
    public async Task RechazaPropuestaSiTrayectoNoAdmiteParadasOPuntoQuedaFueraDeMadrid()
    {
        var (trayectoId, solicitudId) = await CrearTrayectoAsync(admiteParadas: false);
        var manejador = new ManejadorOrs(_ => Task.FromResult(Respuesta(HttpStatusCode.OK, RespuestaRuta)));
        await using var aplicacion = CrearAplicacion(manejador);
        using var solicitante = await ClienteConSesionAsync(aplicacion, solicitanteId);

        using var sinParadas = await solicitante.PostAsJsonAsync(
            RutaProponer(trayectoId, solicitudId), NuevaParadaValida());
        Assert.Equal(HttpStatusCode.Conflict, sinParadas.StatusCode);

        using var fueraDeMadrid = await solicitante.PostAsJsonAsync(
            RutaProponer(trayectoId, solicitudId),
            NuevaParadaValida() with { Latitud = 41.3874m, Longitud = 2.1686m });
        Assert.Equal(HttpStatusCode.BadRequest, fueraDeMadrid.StatusCode);

        await using var db = baseTemporal.AbrirContexto();
        Assert.Empty(await db.Paradas.ToListAsync());
        Assert.Equal(0, manejador.Llamadas);
    }

    [Fact]
    public async Task AceptarParadaRecalculaRutaYNotificaSoloAConductorYOcupantes()
    {
        var (trayectoId, solicitudId) = await CrearTrayectoAsync(
            admiteParadas: true,
            rutaExistente: """{"type":"LineString","coordinates":[[-3.70,40.42],[-3.65,40.39]]}""",
            duracionExistente: 20);
        var manejador = new ManejadorOrs(_ => Task.FromResult(Respuesta(HttpStatusCode.OK, RespuestaRuta)));
        await using var aplicacion = CrearAplicacion(manejador);
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var ocupante = await ClienteConSesionAsync(aplicacion, ocupanteId);
        using var solicitante = await ClienteConSesionAsync(aplicacion, solicitanteId);
        using var tercero = await ClienteConSesionAsync(aplicacion, terceroId);

        using var creada = await solicitante.PostAsJsonAsync(
            RutaProponer(trayectoId, solicitudId), NuevaParadaValida());
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        var paradaId = (await creada.Content.ReadFromJsonAsync<RespuestaParada>())!.Id;

        await using var conductorHub = await EscuchaRuta.ConectarAsync(conductor);
        await using var ocupanteHub = await EscuchaRuta.ConectarAsync(ocupante);
        await using var terceroHub = await EscuchaRuta.ConectarAsync(tercero);

        using var denegada = await tercero.PostAsync(RutaDecision(trayectoId, paradaId, "aceptar"), null);
        Assert.Equal(HttpStatusCode.Forbidden, denegada.StatusCode);
        Assert.Equal(0, manejador.Llamadas);

        using var aceptada = await conductor.PostAsync(RutaDecision(trayectoId, paradaId, "aceptar"), null);
        Assert.Equal(HttpStatusCode.OK, aceptada.StatusCode);
        var resultado = Assert.IsType<ResultadoDecisionParada>(
            await aceptada.Content.ReadFromJsonAsync<ResultadoDecisionParada>());
        Assert.Equal(nameof(EstadoParada.Aceptada), resultado.Estado);
        Assert.Equal(nameof(EstadoCalculoRuta.Calculada), resultado.EstadoRuta);
        Assert.Equal(13, resultado.DuracionEstimadaMinutos);

        Assert.Equal(trayectoId, (await SiguienteAsync(conductorHub.Eventos)).TrayectoId);
        Assert.Equal(trayectoId, (await SiguienteAsync(ocupanteHub.Eventos)).TrayectoId);
        Assert.False(terceroHub.Eventos.Reader.TryRead(out _));

        using var cuerpo = JsonDocument.Parse(manejador.CuerpoEnviado!);
        var puntos = cuerpo.RootElement.GetProperty("coordinates");
        Assert.Equal(3, puntos.GetArrayLength());
        Assert.Equal(-3.703790, puntos[0][0].GetDouble(), precision: 5);
        Assert.Equal(-3.690800, puntos[1][0].GetDouble(), precision: 5);
        Assert.Equal(-3.655000, puntos[2][0].GetDouble(), precision: 5);

        await using var db = baseTemporal.AbrirContexto();
        var parada = await db.Paradas.SingleAsync();
        var trayecto = await db.Trayectos.SingleAsync();
        Assert.Equal(EstadoParada.Aceptada, parada.Estado);
        Assert.Equal(1, parada.Orden);
        Assert.Equal(13, trayecto.DuracionEstimadaMinutos);
        Assert.Contains("40.4065", trayecto.RutaGeoJson);

        var detalleOcupante = Assert.IsType<DetalleConParadas>(
            await ocupante.GetFromJsonAsync<DetalleConParadas>($"/api/trayectos/{trayectoId}"));
        var paradaVisible = Assert.Single(detalleOcupante.Paradas);
        Assert.Equal("Aceptada", paradaVisible.Estado);
        Assert.Equal(40.41m, paradaVisible.Latitud);
    }

    [Fact]
    public async Task RechazarParadaNoLlamaAlServicioNiAlteraLaRutaYFalloDeRutaDegradaSinRevertir()
    {
        var (trayectoId, solicitudId) = await CrearTrayectoAsync(
            admiteParadas: true,
            rutaExistente: """{"type":"LineString","coordinates":[[-3.70,40.42],[-3.65,40.39]]}""",
            duracionExistente: 20);
        int paradaId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var parada = new Parada
            {
                TrayectoId = trayectoId,
                SolicitudId = solicitudId,
                Latitud = 40.4065m,
                Longitud = -3.6908m,
                ZonaAproximada = "Atocha"
            };
            db.Paradas.Add(parada);
            await db.SaveChangesAsync();
            paradaId = parada.Id;
        }

        var manejador = new ManejadorOrs(_ => Task.FromResult(Respuesta(HttpStatusCode.ServiceUnavailable)));
        await using var aplicacion = CrearAplicacion(manejador);
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var tercero = await ClienteConSesionAsync(aplicacion, terceroId);

        using var denegada = await tercero.PostAsync(RutaDecision(trayectoId, paradaId, "rechazar"), null);
        Assert.Equal(HttpStatusCode.Forbidden, denegada.StatusCode);

        using var rechazada = await conductor.PostAsync(RutaDecision(trayectoId, paradaId, "rechazar"), null);
        Assert.Equal(HttpStatusCode.OK, rechazada.StatusCode);
        Assert.Equal(0, manejador.Llamadas);
        await using (var db = baseTemporal.AbrirContexto())
        {
            var parada = await db.Paradas.SingleAsync();
            var trayecto = await db.Trayectos.SingleAsync();
            Assert.Equal(EstadoParada.Rechazada, parada.Estado);
            Assert.Equal(20, trayecto.DuracionEstimadaMinutos);
            Assert.Contains("40.42", trayecto.RutaGeoJson);
        }

        var (otroTrayectoId, otraSolicitudId) = await CrearTrayectoAsync(
            admiteParadas: true,
            rutaExistente: """{"type":"LineString","coordinates":[[-3.70,40.42],[-3.65,40.39]]}""",
            duracionExistente: 20);
        using var proponer = await ClienteConSesionAsync(aplicacion, solicitanteId);
        using var creada = await proponer.PostAsJsonAsync(
            RutaProponer(otroTrayectoId, otraSolicitudId), NuevaParadaValida());
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        var nuevoId = (await creada.Content.ReadFromJsonAsync<RespuestaParada>())!.Id;

        using var degradada = await conductor.PostAsync(
            RutaDecision(otroTrayectoId, nuevoId, "aceptar"), null);
        Assert.Equal(HttpStatusCode.OK, degradada.StatusCode);
        var resultado = Assert.IsType<ResultadoDecisionParada>(
            await degradada.Content.ReadFromJsonAsync<ResultadoDecisionParada>());
        Assert.Equal(nameof(EstadoParada.Aceptada), resultado.Estado);
        Assert.Equal(nameof(EstadoCalculoRuta.ServicioNoDisponible), resultado.EstadoRuta);

        await using var contexto = baseTemporal.AbrirContexto();
        Assert.Equal(20, await contexto.Trayectos.Where(t => t.Id == otroTrayectoId)
            .Select(t => t.DuracionEstimadaMinutos).SingleAsync());
        Assert.Equal(EstadoParada.Aceptada, await contexto.Paradas.Where(p => p.Id == nuevoId)
            .Select(p => p.Estado).SingleAsync());
    }

    [Fact]
    public async Task NoMantieneElBloqueoSqlMientrasEsperaOpenRouteService()
    {
        var (trayectoId, solicitudId) = await CrearTrayectoAsync(admiteParadas: true);
        var servicioIniciado = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var liberarServicio = new TaskCompletionSource<HttpResponseMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var manejador = new ManejadorOrs(_ =>
        {
            servicioIniciado.TrySetResult(true);
            return liberarServicio.Task;
        });
        await using var aplicacion = CrearAplicacion(manejador);
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var solicitante = await ClienteConSesionAsync(aplicacion, solicitanteId);
        using var tercero = await ClienteConSesionAsync(aplicacion, terceroId);

        using var creada = await solicitante.PostAsJsonAsync(
            RutaProponer(trayectoId, solicitudId), NuevaParadaValida());
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        var paradaId = (await creada.Content.ReadFromJsonAsync<RespuestaParada>())!.Id;

        var aceptar = conductor.PostAsync(RutaDecision(trayectoId, paradaId, "aceptar"), null);
        try
        {
            await servicioIniciado.Task.WaitAsync(TimeSpan.FromSeconds(10));
            using var nuevaSolicitud = await tercero.PostAsync(
                $"/api/trayectos/{trayectoId}/solicitudes",
                content: null).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(HttpStatusCode.Created, nuevaSolicitud.StatusCode);
        }
        finally
        {
            liberarServicio.TrySetResult(Respuesta(HttpStatusCode.ServiceUnavailable));
        }

        using var respuestaAceptacion = await aceptar;
        Assert.Equal(HttpStatusCode.OK, respuestaAceptacion.StatusCode);
    }

    private AplicacionPruebas CrearAplicacion(ManejadorOrs manejador)
    {
        var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, manejador);
        aplicacion.UseKestrel(0);
        return aplicacion;
    }

    private async Task<(int TrayectoId, int SolicitudId)> CrearTrayectoAsync(
        bool admiteParadas,
        string? rutaExistente = null,
        int? duracionExistente = null)
    {
        await using var db = baseTemporal.AbrirContexto();
        var trayecto = new Trayecto
        {
            ConductorId = conductorId,
            Capacidad = 3,
            Salida = DateTimeOffset.UtcNow.AddDays(1),
            Publicado = true,
            AdmiteParadas = admiteParadas,
            OrigenZona = "Centro",
            OrigenLatitud = 40.416775m,
            OrigenLongitud = -3.703790m,
            DestinoLatitud = 40.388000m,
            DestinoLongitud = -3.655000m,
            RutaGeoJson = rutaExistente,
            DuracionEstimadaMinutos = duracionExistente
        };
        db.Trayectos.Add(trayecto);
        await db.SaveChangesAsync();

        var ocupante = new Solicitud
        {
            TrayectoId = trayecto.Id,
            ViajeroId = ocupanteId,
            Estado = EstadoSolicitud.Aceptada
        };
        var solicitante = new Solicitud
        {
            TrayectoId = trayecto.Id,
            ViajeroId = solicitanteId,
            Estado = EstadoSolicitud.Pendiente
        };
        db.Solicitudes.AddRange(ocupante, solicitante);
        await db.SaveChangesAsync();
        return (trayecto.Id, solicitante.Id);
    }

    private static async Task<HttpClient> ClienteConSesionAsync(
        AplicacionPruebas aplicacion, int usuarioId)
    {
        var cliente = aplicacion.CreateClient();
        try
        {
            using var respuesta = await cliente.PostAsJsonAsync(
                "/api/desarrollo/sesion", new { UsuarioId = usuarioId });
            respuesta.EnsureSuccessStatusCode();
            var sesion = Assert.IsType<RespuestaSesion>(
                await respuesta.Content.ReadFromJsonAsync<RespuestaSesion>());
            cliente.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", sesion.AccessToken);
            return cliente;
        }
        catch
        {
            cliente.Dispose();
            throw;
        }
    }

    private static NuevaParada NuevaParadaValida() =>
        new(40.4065m, -3.6908m, "Atocha");

    private static string RutaProponer(int trayectoId, int solicitudId) =>
        $"/api/trayectos/{trayectoId}/solicitudes/{solicitudId}/paradas";

    private static string RutaDecision(int trayectoId, int paradaId, string decision) =>
        $"/api/trayectos/{trayectoId}/paradas/{paradaId}/{decision}";

    private static HttpResponseMessage Respuesta(HttpStatusCode estado, string? contenido = null) =>
        new(estado)
        {
            Content = contenido is null
                ? new StringContent(string.Empty)
                : new StringContent(contenido, Encoding.UTF8, "application/json")
        };

    private static Task<T> SiguienteAsync<T>(Channel<T> bandeja) =>
        bandeja.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

    private sealed record NuevaParada(decimal Latitud, decimal Longitud, string? ZonaAproximada);
    private sealed record RespuestaSesion(string AccessToken);
    private sealed record RespuestaParada(int Id, string Estado);
    private sealed record ResultadoDecisionParada(
        int Id,
        string Estado,
        string EstadoRuta,
        int? DuracionEstimadaMinutos);
    private sealed record ParadaDetalle(int Id, int SolicitudId, decimal Latitud, decimal Longitud, string Estado);
    private sealed record MiSolicitudDetalle(int Id, string Estado);
    private sealed record DetalleConParadas(ParadaDetalle[] Paradas, MiSolicitudDetalle? MiSolicitud);
    private sealed record RutaActualizada(int TrayectoId);

    private sealed class ManejadorOrs(
        Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        internal int Llamadas { get; private set; }
        internal string? CuerpoEnviado { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Llamadas++;
            CuerpoEnviado = await request.Content!.ReadAsStringAsync(cancellationToken);
            return await responder(request);
        }
    }

    private sealed class EscuchaRuta : IAsyncDisposable
    {
        private readonly HubConnection conexion;
        internal Channel<RutaActualizada> Eventos { get; } = Channel.CreateUnbounded<RutaActualizada>();

        private EscuchaRuta(HttpClient cliente)
        {
            var token = cliente.DefaultRequestHeaders.Authorization?.Parameter
                ?? throw new InvalidOperationException("La sesión de prueba no devolvió un token.");
            var hubUrl = new Uri(
                cliente.BaseAddress!,
                $"/hubs/reservas?access_token={Uri.EscapeDataString(token)}");
            conexion = new HubConnectionBuilder()
                .WithUrl(hubUrl, opciones =>
                {
                    opciones.Transports = HttpTransportType.WebSockets;
                    opciones.SkipNegotiation = true;
                })
                .Build();
            conexion.On<RutaActualizada>(
                "RutaActualizada",
                evento => Eventos.Writer.TryWrite(evento));
        }

        internal static async Task<EscuchaRuta> ConectarAsync(HttpClient cliente)
        {
            var escucha = new EscuchaRuta(cliente);
            try
            {
                using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await escucha.conexion.StartAsync(limite.Token);
                return escucha;
            }
            catch
            {
                await escucha.DisposeAsync();
                throw;
            }
        }

        public ValueTask DisposeAsync() => conexion.DisposeAsync();
    }

    private sealed class AplicacionPruebas(
        string cadenaConexion,
        ManejadorOrs manejador) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development")
                .UseSetting("ConnectionStrings:Tajamar", cadenaConexion);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<RutasServicio>();
                services.AddSingleton(new RutasServicio(
                    new HttpClient(manejador)
                    {
                        BaseAddress = new Uri("https://api.openrouteservice.org/")
                    },
                    new ConfigurationBuilder()
                        .AddInMemoryCollection(new Dictionary<string, string?>
                        {
                            ["OpenRouteService:ApiKey"] = "clave-prueba-ors"
                        })
                        .Build(),
                    NullLogger<RutasServicio>.Instance));
            });
        }
    }
}
