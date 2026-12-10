using System.Text.Json.Nodes;

namespace Tajamar.Web.Reservas;

internal static class DatosGeograficosPublicos
{
    public static decimal? AproximarCoordenada(decimal? coordenada) =>
        coordenada.HasValue
            ? Math.Round(coordenada.Value, 2, MidpointRounding.AwayFromZero)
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
            RedondearCoordenadas(coordenadas);
        }

        return geometria.ToJsonString();
    }

    private static void RedondearCoordenadas(JsonNode nodo)
    {
        if (nodo is not JsonArray arreglo)
        {
            return;
        }

        if (arreglo.Count >= 2 &&
            TryObtenerDecimal(arreglo[0], out var longitud) &&
            TryObtenerDecimal(arreglo[1], out var latitud))
        {
            arreglo[0] = Math.Round(longitud, 2, MidpointRounding.AwayFromZero);
            arreglo[1] = Math.Round(latitud, 2, MidpointRounding.AwayFromZero);
            return;
        }

        foreach (var elemento in arreglo)
        {
            if (elemento is not null)
            {
                RedondearCoordenadas(elemento);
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
