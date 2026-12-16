using System.IO.Compression;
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
    private const string NombreRecurso = "Tajamar.Web.Reservas.limites-comunidad-madrid.geojson.gz";
    private static readonly IReadOnlyList<Poligono> Poligonos = CargarPoligonos();

    public static bool Contiene(Coordenada punto) =>
        Poligonos.Any(poligono => poligono.Contiene(punto));

    private static IReadOnlyList<Poligono> CargarPoligonos()
    {
        var recurso = typeof(LimitesComunidadMadrid).Assembly.GetManifestResourceStream(NombreRecurso)
            ?? throw new InvalidOperationException($"No se encontró el recurso geográfico {NombreRecurso}.");

        using (recurso)
        using (var gzip = new GZipStream(recurso, CompressionMode.Decompress))
        using (var documento = JsonDocument.Parse(gzip))
        {
            if (!documento.RootElement.TryGetProperty("features", out var features) ||
                features.ValueKind != JsonValueKind.Array ||
                features.GetArrayLength() == 0)
            {
                throw new InvalidDataException("El recurso geográfico no contiene polígonos.");
            }

            var poligonos = new List<Poligono>(features.GetArrayLength());
            foreach (var feature in features.EnumerateArray())
            {
                if (!feature.TryGetProperty("geometry", out var geometria) ||
                    !geometria.TryGetProperty("type", out var tipo) ||
                    tipo.GetString() != "Polygon" ||
                    !geometria.TryGetProperty("coordinates", out var anillosJson) ||
                    anillosJson.ValueKind != JsonValueKind.Array)
                {
                    throw new InvalidDataException("El recurso geográfico contiene una geometría no válida.");
                }

                var anillos = new List<Coordenada[]>();
                foreach (var anilloJson in anillosJson.EnumerateArray())
                {
                    var puntos = anilloJson.EnumerateArray()
                        .Select(LeerCoordenada)
                        .ToArray();

                    if (puntos.Length < 4 || puntos[0] != puntos[^1])
                    {
                        throw new InvalidDataException("El recurso geográfico contiene un anillo no cerrado.");
                    }

                    anillos.Add(puntos);
                }

                if (anillos.Count == 0)
                {
                    throw new InvalidDataException("El recurso geográfico contiene un polígono vacío.");
                }

                poligonos.Add(new Poligono(anillos));
            }

            return poligonos.AsReadOnly();
        }
    }

    private static Coordenada LeerCoordenada(JsonElement coordenada)
    {
        if (coordenada.ValueKind != JsonValueKind.Array ||
            coordenada.GetArrayLength() != 2)
        {
            throw new InvalidDataException("El recurso geográfico contiene una coordenada no válida.");
        }

        var longitud = coordenada[0].GetDecimal();
        var latitud = coordenada[1].GetDecimal();
        return new Coordenada(latitud, longitud);
    }

    private sealed class Poligono
    {
        private readonly IReadOnlyList<Coordenada[]> anillos;
        private readonly decimal latitudMinima;
        private readonly decimal latitudMaxima;
        private readonly decimal longitudMinima;
        private readonly decimal longitudMaxima;

        public Poligono(IReadOnlyList<Coordenada[]> anillos)
        {
            this.anillos = anillos;
            latitudMinima = anillos[0].Min(punto => punto.Latitud);
            latitudMaxima = anillos[0].Max(punto => punto.Latitud);
            longitudMinima = anillos[0].Min(punto => punto.Longitud);
            longitudMaxima = anillos[0].Max(punto => punto.Longitud);
        }

        public bool Contiene(Coordenada punto)
        {
            if (punto.Latitud < latitudMinima ||
                punto.Latitud > latitudMaxima ||
                punto.Longitud < longitudMinima ||
                punto.Longitud > longitudMaxima)
            {
                return false;
            }

            var posicionExterior = Clasificar(punto, anillos[0]);
            if (posicionExterior == PosicionPunto.Exterior)
            {
                return false;
            }

            if (posicionExterior == PosicionPunto.Borde)
            {
                return true;
            }

            for (var indice = 1; indice < anillos.Count; indice++)
            {
                var posicionHueco = Clasificar(punto, anillos[indice]);
                if (posicionHueco == PosicionPunto.Borde)
                {
                    return true;
                }

                if (posicionHueco == PosicionPunto.Interior)
                {
                    return false;
                }
            }

            return true;
        }

        private static PosicionPunto Clasificar(Coordenada punto, IReadOnlyList<Coordenada> anillo)
        {
            var dentro = false;
            for (var indice = 0; indice < anillo.Count - 1; indice++)
            {
                var actual = anillo[indice];
                var siguiente = anillo[indice + 1];

                if (EstaSobreSegmento(punto, actual, siguiente))
                {
                    return PosicionPunto.Borde;
                }

                if ((actual.Latitud > punto.Latitud) != (siguiente.Latitud > punto.Latitud))
                {
                    var longitudInterseccion =
                        (siguiente.Longitud - actual.Longitud) *
                        (punto.Latitud - actual.Latitud) /
                        (siguiente.Latitud - actual.Latitud) +
                        actual.Longitud;

                    if (punto.Longitud < longitudInterseccion)
                    {
                        dentro = !dentro;
                    }
                }
            }

            return dentro ? PosicionPunto.Interior : PosicionPunto.Exterior;
        }

        private static bool EstaSobreSegmento(
            Coordenada punto,
            Coordenada inicio,
            Coordenada fin)
        {
            var productoCruzado =
                (punto.Longitud - inicio.Longitud) * (fin.Latitud - inicio.Latitud) -
                (punto.Latitud - inicio.Latitud) * (fin.Longitud - inicio.Longitud);

            return productoCruzado == 0 &&
                punto.Longitud >= Math.Min(inicio.Longitud, fin.Longitud) &&
                punto.Longitud <= Math.Max(inicio.Longitud, fin.Longitud) &&
                punto.Latitud >= Math.Min(inicio.Latitud, fin.Latitud) &&
                punto.Latitud <= Math.Max(inicio.Latitud, fin.Latitud);
        }
    }

    private enum PosicionPunto
    {
        Exterior,
        Interior,
        Borde
    }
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
            baseUrl = "https://api.heigit.org/openrouteservice/";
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
