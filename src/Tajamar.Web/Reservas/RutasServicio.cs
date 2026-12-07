using System.Net.Http.Json;
using System.Text.Json;

namespace Tajamar.Web.Reservas;

/// <summary>
/// Coordenada geográfica expresada en grados decimales (WGS84).
/// </summary>
public readonly record struct Coordenada(decimal Latitud, decimal Longitud);

public enum EstadoCalculoRuta : byte
{
    Calculada = 0,
    DatosInvalidos = 1,
    FueraDeAmbito = 2,
    ServicioNoConfigurado = 3,
    ServicioNoDisponible = 4
}

public sealed record ResultadoRuta(
    EstadoCalculoRuta Estado,
    string? RutaGeoJson = null,
    int? DuracionEstimadaMinutos = null,
    int? DistanciaMetros = null,
    string? Mensaje = null);

/// <summary>
/// Acota el ámbito geográfico del servicio a la Comunidad de Madrid.
/// </summary>
public static class LimitesComunidadMadrid
{
    public const decimal LatitudMinima = 39.85m;
    public const decimal LatitudMaxima = 41.20m;
    public const decimal LongitudMinima = -4.60m;
    public const decimal LongitudMaxima = -3.00m;

    public static bool Contiene(Coordenada punto) =>
        punto.Latitud >= LatitudMinima &&
        punto.Latitud <= LatitudMaxima &&
        punto.Longitud >= LongitudMinima &&
        punto.Longitud <= LongitudMaxima;
}

/// <summary>
/// Calcula rutas aproximadas y duración estimada mediante OpenRouteService
/// con tiempo límite y degradación controlada si el proveedor falla.
/// </summary>
public sealed class RutasServicio(
    HttpClient httpClient,
    IConfiguration configuracion,
    ILogger<RutasServicio> logger)
{
    private const string RutaDirectionsGeoJson = "v2/directions/driving-car/geojson";
    private const int TimeoutPorDefectoSegundos = 5;

    public async Task<ResultadoRuta> CalcularRutaAsync(
        IReadOnlyList<Coordenada> puntos,
        CancellationToken cancellationToken = default)
    {
        if (puntos is null || puntos.Count < 2)
        {
            return new ResultadoRuta(
                EstadoCalculoRuta.DatosInvalidos,
                Mensaje: "Se necesitan al menos origen y destino para calcular la ruta.");
        }

        if (puntos.Any(punto => !LimitesComunidadMadrid.Contiene(punto)))
        {
            return new ResultadoRuta(
                EstadoCalculoRuta.FueraDeAmbito,
                Mensaje: "Todas las coordenadas deben pertenecer a la Comunidad de Madrid.");
        }

        var apiKey = configuracion["OpenRouteService:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new ResultadoRuta(
                EstadoCalculoRuta.ServicioNoConfigurado,
                Mensaje: "El servicio de rutas no está configurado en el servidor.");
        }

        var timeout = ObtenerTimeout();
        using var plazo = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        plazo.CancelAfter(timeout);

        try
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Post, RutaDirectionsGeoJson);
            peticion.Headers.TryAddWithoutValidation("Authorization", apiKey);

            // OpenRouteService espera pares [longitud, latitud].
            var coordenadas = puntos
                .Select(p => new[] { (double)p.Longitud, (double)p.Latitud })
                .ToArray();
            peticion.Content = JsonContent.Create(new { coordinates = coordenadas });

            using var respuesta = await httpClient.SendAsync(
                peticion,
                HttpCompletionOption.ResponseHeadersRead,
                plazo.Token);

            if (!respuesta.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "OpenRouteService devolvió estado HTTP {StatusCode} al calcular una ruta.",
                    (int)respuesta.StatusCode);
                return NoDisponible();
            }

            await using var flujo = await respuesta.Content.ReadAsStreamAsync(plazo.Token);
            using var documento = await JsonDocument.ParseAsync(flujo, cancellationToken: plazo.Token);

            return ExtraerRuta(documento.RootElement);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning(
                "Tiempo límite agotado ({TimeoutSegundos}s) al consultar OpenRouteService.",
                timeout.TotalSeconds);
            return NoDisponible();
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Error de red al consultar OpenRouteService.");
            return NoDisponible();
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Respuesta JSON inesperada de OpenRouteService.");
            return NoDisponible();
        }
    }

    internal static IServiceCollection Registrar(IServiceCollection servicios, IConfiguration configuracion)
    {
        var baseUrl = configuracion["OpenRouteService:BaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            baseUrl = "https://api.openrouteservice.org/";
        }
        else if (!baseUrl.EndsWith('/'))
        {
            baseUrl += "/";
        }

        servicios.AddHttpClient<RutasServicio>(cliente =>
        {
            cliente.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
        });

        return servicios;
    }

    private TimeSpan ObtenerTimeout()
    {
        var configurado = configuracion["OpenRouteService:TimeoutSegundos"];
        return int.TryParse(configurado, out var segundos) && segundos >= 1
            ? TimeSpan.FromSeconds(segundos)
            : TimeSpan.FromSeconds(TimeoutPorDefectoSegundos);
    }

    private ResultadoRuta ExtraerRuta(JsonElement raiz)
    {
        if (!raiz.TryGetProperty("features", out var features) ||
            features.ValueKind != JsonValueKind.Array ||
            features.GetArrayLength() == 0)
        {
            logger.LogWarning("OpenRouteService devolvió una respuesta sin tramos de ruta.");
            return NoDisponible();
        }

        var primero = features[0];
        if (!primero.TryGetProperty("geometry", out var geometria) ||
            !primero.TryGetProperty("properties", out var propiedades) ||
            !propiedades.TryGetProperty("summary", out var resumen) ||
            !resumen.TryGetProperty("duration", out var duracionJson) ||
            !duracionJson.TryGetDouble(out var duracionSegundos))
        {
            logger.LogWarning("La respuesta de OpenRouteService no contiene geometría o duración válida.");
            return NoDisponible();
        }

        int? distanciaMetros = resumen.TryGetProperty("distance", out var distanciaJson) &&
            distanciaJson.TryGetDouble(out var distanciaValor)
            ? (int)Math.Round(distanciaValor, MidpointRounding.AwayFromZero)
            : null;

        var minutos = duracionSegundos > 0
            ? Math.Max(1, (int)Math.Ceiling(duracionSegundos / 60.0))
            : 0;

        return new ResultadoRuta(
            EstadoCalculoRuta.Calculada,
            RutaGeoJson: geometria.GetRawText(),
            DuracionEstimadaMinutos: minutos,
            DistanciaMetros: distanciaMetros);
    }

    private static ResultadoRuta NoDisponible() =>
        new(EstadoCalculoRuta.ServicioNoDisponible,
            Mensaje: "No se pudo calcular la ruta en este momento.");
}
