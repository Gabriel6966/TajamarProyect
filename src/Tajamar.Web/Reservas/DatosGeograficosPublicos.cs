using System.Text.Json.Nodes;

namespace Tajamar.Web.Reservas;

internal static class DatosGeograficosPublicos
{
    public const double RecorteExtremoMetros = 500.0;
    private const int DecimalesMarcador = 2;
    private const int DecimalesCalle = 5;

    public static decimal? AproximarCoordenada(decimal? coordenada) =>
        coordenada.HasValue
            ? Math.Round(coordenada.Value, DecimalesMarcador, MidpointRounding.AwayFromZero)
            : null;

    public static string? AproximarGeoJson(string? geoJson)
    {
        if (geoJson is null)
        {
            return null;
        }

        var geometria = JsonNode.Parse(geoJson)
            ?? throw new InvalidDataException("La geometría de ruta no puede estar vacía.");
        if (geometria is JsonObject objeto &&
            objeto.TryGetPropertyValue("coordinates", out var coordenadas) &&
            coordenadas is not null)
        {
            var tipo = objeto["type"]?.GetValue<string>();
            if (string.Equals(tipo, "LineString", StringComparison.Ordinal) &&
                coordenadas is JsonArray linea)
            {
                objeto["coordinates"] = RecortarYRedondearLineString(linea);
            }
            else
            {
                RedondearCoordenadas(coordenadas, DecimalesMarcador);
            }
        }

        return geometria.ToJsonString();
    }

    private static JsonArray RecortarYRedondearLineString(JsonArray arreglo)
    {
        var puntos = new List<(double Lon, double Lat)>(arreglo.Count);
        foreach (var nodo in arreglo)
        {
            if (nodo is JsonArray par &&
                par.Count >= 2 &&
                TryObtenerDecimal(par[0], out var lon) &&
                TryObtenerDecimal(par[1], out var lat))
            {
                puntos.Add(((double)lon, (double)lat));
            }
        }

        if (puntos.Count == 0)
        {
            return [];
        }

        if (puntos.Count == 1)
        {
            return [CrearPar(puntos[0], DecimalesMarcador)];
        }

        var distancias = new double[puntos.Count];
        for (var i = 1; i < puntos.Count; i++)
        {
            distancias[i] = distancias[i - 1] + DistanciaMetros(puntos[i - 1], puntos[i]);
        }

        var longitudTotal = distancias[^1];
        if (longitudTotal <= RecorteExtremoMetros * 2.0)
        {
            return
            [
                CrearPar(puntos[0], DecimalesMarcador),
                CrearPar(puntos[^1], DecimalesMarcador)
            ];
        }

        var inicioCorte = RecorteExtremoMetros;
        var finCorte = longitudTotal - RecorteExtremoMetros;

        var recortados = new List<(decimal Lon, decimal Lat)>
        {
            RedondearPunto(InterpolarEnDistancia(puntos, distancias, inicioCorte), DecimalesCalle)
        };

        for (var i = 1; i < puntos.Count - 1; i++)
        {
            if (distancias[i] > inicioCorte && distancias[i] < finCorte)
            {
                var candidato = RedondearPunto(puntos[i], DecimalesCalle);
                if (candidato != recortados[^1])
                {
                    recortados.Add(candidato);
                }
            }
        }

        var ultimo = RedondearPunto(InterpolarEnDistancia(puntos, distancias, finCorte), DecimalesCalle);
        if (ultimo != recortados[^1] || recortados.Count == 1)
        {
            recortados.Add(ultimo);
        }

        var resultado = new JsonArray();
        foreach (var (lon, lat) in recortados)
        {
            resultado.Add(new JsonArray(JsonValue.Create(lon), JsonValue.Create(lat)));
        }

        return resultado;
    }

    private static (double Lon, double Lat) InterpolarEnDistancia(
        IReadOnlyList<(double Lon, double Lat)> puntos,
        IReadOnlyList<double> distancias,
        double objetivo)
    {
        for (var i = 0; i < puntos.Count - 1; i++)
        {
            var d0 = distancias[i];
            var d1 = distancias[i + 1];
            if (objetivo <= d1 || i == puntos.Count - 2)
            {
                var tramo = d1 - d0;
                if (tramo <= 0.0)
                {
                    return puntos[i];
                }

                var t = Math.Clamp((objetivo - d0) / tramo, 0.0, 1.0);
                return (
                    puntos[i].Lon + (puntos[i + 1].Lon - puntos[i].Lon) * t,
                    puntos[i].Lat + (puntos[i + 1].Lat - puntos[i].Lat) * t);
            }
        }

        return puntos[^1];
    }

    private static double DistanciaMetros((double Lon, double Lat) a, (double Lon, double Lat) b)
    {
        const double radioTierraMetros = 6_371_000.0;
        var dLat = GradosARadianes(b.Lat - a.Lat);
        var dLon = GradosARadianes(b.Lon - a.Lon);
        var lat1 = GradosARadianes(a.Lat);
        var lat2 = GradosARadianes(b.Lat);

        var sinLat = Math.Sin(dLat / 2.0);
        var sinLon = Math.Sin(dLon / 2.0);
        var h = sinLat * sinLat + Math.Cos(lat1) * Math.Cos(lat2) * sinLon * sinLon;
        return 2.0 * radioTierraMetros * Math.Asin(Math.Min(1.0, Math.Sqrt(h)));
    }

    private static double GradosARadianes(double grados) => grados * (Math.PI / 180.0);

    private static (decimal Lon, decimal Lat) RedondearPunto((double Lon, double Lat) punto, int decimales) =>
        (
            Math.Round((decimal)punto.Lon, decimales, MidpointRounding.AwayFromZero),
            Math.Round((decimal)punto.Lat, decimales, MidpointRounding.AwayFromZero)
        );

    private static JsonArray CrearPar((double Lon, double Lat) punto, int decimales)
    {
        var (lon, lat) = RedondearPunto(punto, decimales);
        return new JsonArray(JsonValue.Create(lon), JsonValue.Create(lat));
    }

    private static void RedondearCoordenadas(JsonNode nodo, int decimales)
    {
        if (nodo is not JsonArray arreglo)
        {
            return;
        }

        if (arreglo.Count >= 2 &&
            TryObtenerDecimal(arreglo[0], out var longitud) &&
            TryObtenerDecimal(arreglo[1], out var latitud))
        {
            arreglo[0] = Math.Round(longitud, decimales, MidpointRounding.AwayFromZero);
            arreglo[1] = Math.Round(latitud, decimales, MidpointRounding.AwayFromZero);
            return;
        }

        foreach (var elemento in arreglo)
        {
            if (elemento is not null)
            {
                RedondearCoordenadas(elemento, decimales);
            }
        }
    }

    private static bool TryObtenerDecimal(JsonNode? nodo, out decimal valor)
    {
        if (nodo is JsonValue jsonValue)
        {
            return jsonValue.TryGetValue(out valor);
        }

        valor = default;
        return false;
    }
}
