using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class RutasServicioTests
{
    private static readonly Coordenada MadridCentro = new(40.416775m, -3.703790m);
    private static readonly Coordenada Tajamar = new(40.388000m, -3.655000m);
    private static readonly Coordenada ParadaAtocha = new(40.406500m, -3.690800m);
    private static readonly Coordenada Guadalajara = new(40.6333m, -3.1667m);

    [Fact]
    public async Task CalculaRutaYDuracionEnviandoCoordenadasEnOrdenLongitudLatitud()
    {
        string? autorizacionRecibida = null;
        string? cuerpoRecibido = null;
        Uri? uriRecibida = null;

        const string respuestaOrs = """
        {
          "type": "FeatureCollection",
          "features": [
            {
              "type": "Feature",
              "properties": {
                "summary": {
                  "distance": 6420.4,
                  "duration": 730.0
                }
              },
              "geometry": {
                "type": "LineString",
                "coordinates": [[-3.70379, 40.416775], [-3.6908, 40.4065], [-3.655, 40.388]]
              }
            }
          ]
        }
        """;

        var handler = new HandlerSimulado(async (peticion, _) =>
        {
            uriRecibida = peticion.RequestUri;
            autorizacionRecibida = peticion.Headers.TryGetValues("Authorization", out var valores)
                ? valores.SingleOrDefault()
                : null;
            cuerpoRecibido = await peticion.Content!.ReadAsStringAsync();

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(respuestaOrs, Encoding.UTF8, "application/json")
            };
        });

        var servicio = CrearServicio(handler, apiKey: "clave-prueba-ors");
        var resultado = await servicio.CalcularRutaAsync([MadridCentro, ParadaAtocha, Tajamar]);

        Assert.Equal(EstadoCalculoRuta.Calculada, resultado.Estado);
        Assert.Equal(13, resultado.DuracionEstimadaMinutos);
        Assert.Equal(6420, resultado.DistanciaMetros);
        Assert.NotNull(resultado.RutaGeoJson);
        Assert.Contains("\"LineString\"", resultado.RutaGeoJson);

        Assert.Equal("clave-prueba-ors", autorizacionRecibida);
        Assert.EndsWith("v2/directions/driving-car/geojson", uriRecibida?.ToString());

        using var enviado = JsonDocument.Parse(cuerpoRecibido!);
        var coords = enviado.RootElement.GetProperty("coordinates");
        Assert.Equal(3, coords.GetArrayLength());
        Assert.Equal(-3.703790, coords[0][0].GetDouble(), precision: 5);
        Assert.Equal(40.416775, coords[0][1].GetDouble(), precision: 5);
    }

    [Fact]
    public async Task RechazaCoordenadasFueraDeLaComunidadDeMadridSinLlamarAlServicio()
    {
        var llamadas = 0;
        var handler = new HandlerSimulado((_, _) =>
        {
            llamadas++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var servicio = CrearServicio(handler, apiKey: "clave-prueba-ors");
        var barcelona = new Coordenada(41.3874m, 2.1686m);
        var resultado = await servicio.CalcularRutaAsync([MadridCentro, barcelona]);

        Assert.Equal(EstadoCalculoRuta.FueraDeAmbito, resultado.Estado);
        Assert.Null(resultado.RutaGeoJson);
        Assert.Equal(0, llamadas);
    }

    [Fact]
    public async Task RechazaPuntoFueraDeMadridAunqueEsteDentroDeLaCajaGeografica()
    {
        var llamadas = 0;
        var handler = new HandlerSimulado((_, _) =>
        {
            llamadas++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var servicio = CrearServicio(handler, apiKey: "clave-prueba-ors");
        var resultado = await servicio.CalcularRutaAsync([MadridCentro, Guadalajara]);

        Assert.Equal(EstadoCalculoRuta.FueraDeAmbito, resultado.Estado);
        Assert.Null(resultado.RutaGeoJson);
        Assert.Equal(0, llamadas);
    }

    [Fact]
    public void AceptaUnaCoordenadaSobreElLimiteOficial()
    {
        var limiteMunicipal = new Coordenada(40.3675m, -4.3047m);

        Assert.True(LimitesComunidadMadrid.Contiene(limiteMunicipal));
    }

    [Fact]
    public async Task RechazaMenosDeDosPuntosSinLlamarAlServicio()
    {
        var llamadas = 0;
        var handler = new HandlerSimulado((_, _) =>
        {
            llamadas++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var servicio = CrearServicio(handler, apiKey: "clave-prueba-ors");
        var resultado = await servicio.CalcularRutaAsync([Tajamar]);

        Assert.Equal(EstadoCalculoRuta.DatosInvalidos, resultado.Estado);
        Assert.Equal(0, llamadas);
    }

    [Fact]
    public async Task DegradaSinExcepcionCuandoFaltaLaClaveDeOpenRouteService()
    {
        var llamadas = 0;
        var handler = new HandlerSimulado((_, _) =>
        {
            llamadas++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var servicio = CrearServicio(handler, apiKey: null);
        var resultado = await servicio.CalcularRutaAsync([MadridCentro, Tajamar]);

        Assert.Equal(EstadoCalculoRuta.ServicioNoConfigurado, resultado.Estado);
        Assert.Null(resultado.RutaGeoJson);
        Assert.Equal(0, llamadas);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task DegradaDeFormaControladaSiOpenRouteServiceDevuelveErrorHttp(HttpStatusCode codigo)
    {
        var handler = new HandlerSimulado((_, _) =>
            Task.FromResult(new HttpResponseMessage(codigo)));

        var servicio = CrearServicio(handler, apiKey: "clave-secreta-123");
        var resultado = await servicio.CalcularRutaAsync([MadridCentro, Tajamar]);

        Assert.Equal(EstadoCalculoRuta.ServicioNoDisponible, resultado.Estado);
        Assert.Null(resultado.RutaGeoJson);
        Assert.DoesNotContain("clave-secreta-123", resultado.Mensaje ?? string.Empty);
    }

    [Fact]
    public async Task DegradaDeFormaControladaCuandoSeAgotaElTiempoLimite()
    {
        var handler = new HandlerSimulado(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var servicio = CrearServicio(handler, apiKey: "clave-prueba-ors", timeoutSegundos: 1);
        var resultado = await servicio.CalcularRutaAsync([MadridCentro, Tajamar]);

        Assert.Equal(EstadoCalculoRuta.ServicioNoDisponible, resultado.Estado);
        Assert.Null(resultado.RutaGeoJson);
    }

    [Fact]
    public async Task RespetaCancelacionExplicitaDelLlamante()
    {
        var handler = new HandlerSimulado(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var servicio = CrearServicio(handler, apiKey: "clave-prueba-ors", timeoutSegundos: 10);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => servicio.CalcularRutaAsync([MadridCentro, Tajamar], cts.Token));
    }

    private static RutasServicio CrearServicio(
        HttpMessageHandler handler,
        string? apiKey,
        int timeoutSegundos = 5)
    {
        var ajustes = new Dictionary<string, string?>
        {
            ["OpenRouteService:TimeoutSegundos"] = timeoutSegundos.ToString()
        };
        if (apiKey is not null)
        {
            ajustes["OpenRouteService:ApiKey"] = apiKey;
        }

        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(ajustes)
            .Build();

        var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.openrouteservice.org/")
        };

        return new RutasServicio(http, configuracion, NullLogger<RutasServicio>.Instance);
    }

    private sealed class HandlerSimulado(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            responder(request, cancellationToken);
    }
}
