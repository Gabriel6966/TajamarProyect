using System.Globalization;
using System.Text;

namespace Tajamar.Web.Asistente;

public sealed record FragmentoNorma(string Documento, string Apartado, string Texto, double Puntuacion);

// Base de conocimiento de TajaBot (la parte "R" del RAG). Los documentos son archivos .md incrustados en
// Asistente/Conocimiento. Se trocean por apartados (##) y se buscan por palabras con BM25: no hace falta
// otro servicio ni otra clave, y es determinista, así que se puede probar.
public static class BaseConocimiento
{
    private const string Prefijo = "Tajamar.Web.Conocimiento.";
    private const double K1 = 1.5;
    private const double B = 0.75;
    private const double PuntuacionMinima = 4.0;
    private const double ProporcionMinima = 0.5;
    private const int PesoDelApartado = 3;
    private const int LetrasPorPalabra = 5;
    private const int LargoMaximoConsulta = 300;

    private static readonly Lazy<Indice> Datos = new(Indice.Cargar);

    private static readonly HashSet<string> Vacias = new(StringComparer.Ordinal)
    {
        "de", "la", "que", "el", "en", "los", "se", "del", "las", "un", "por", "con", "no", "una", "su", "para",
        "es", "al", "lo", "como", "mas", "pero", "sus", "le", "ya", "este", "si", "porque", "esta", "entre", "cuando",
        "muy", "sin", "sobre", "tambien", "me", "hasta", "hay", "donde", "quien", "desde", "todo", "nos", "durante",
        "todos", "uno", "les", "ni", "contra", "otros", "ese", "eso", "ante", "ellos", "esto", "antes", "algunos",
        "unos", "yo", "otro", "otras", "otra", "tanto", "esa", "estos", "mucho", "nada", "muchos", "cual", "poco",
        "ella", "estar", "estas", "algunas", "algo", "mi", "mis", "tu", "te", "ti", "tus", "ser", "son", "puede",
        "pueden", "puedo", "cuales", "cuanto", "cuanta", "cuantos", "cuantas", "quiero", "quieres", "sabes", "dime",
        "dices", "vez", "cada", "solo", "sola"
    };

    public static int NumeroDeFragmentos => Datos.Value.Entradas.Count;

    public static IReadOnlyList<FragmentoNorma> Buscar(string? consulta, int maximo = 3)
    {
        if (string.IsNullOrWhiteSpace(consulta) || maximo < 1)
        {
            return [];
        }

        var indice = Datos.Value;
        var terminos = Palabras(consulta.Length > LargoMaximoConsulta ? consulta[..LargoMaximoConsulta] : consulta)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var resultados = new List<(double Puntuacion, Entrada Entrada)>();
        foreach (var entrada in indice.Entradas)
        {
            var puntuacion = 0.0;
            foreach (var termino in terminos)
            {
                if (!entrada.Frecuencias.TryGetValue(termino, out var frecuencia))
                {
                    continue;
                }

                var documentos = indice.Apariciones[termino];
                var idf = Math.Log(1 + (indice.Entradas.Count - documentos + 0.5) / (documentos + 0.5));
                puntuacion += idf * frecuencia * (K1 + 1) /
                    (frecuencia + K1 * (1 - B + B * entrada.Longitud / indice.LongitudMedia));
            }

            if (puntuacion > 0)
            {
                resultados.Add((puntuacion, entrada));
            }
        }

        if (resultados.Count == 0)
        {
            return [];
        }

        resultados.Sort((a, b) => b.Puntuacion.CompareTo(a.Puntuacion));
        var mejor = resultados[0].Puntuacion;
        if (mejor < PuntuacionMinima)
        {
            return [];
        }

        return resultados
            .Take(maximo)
            .Where(r => r.Puntuacion >= ProporcionMinima * mejor)
            .Select(r => new FragmentoNorma(r.Entrada.Documento, r.Entrada.Apartado, r.Entrada.Texto, r.Puntuacion))
            .ToList();
    }

    // Sin acentos, en minúsculas, sin palabras vacías y recortadas a las primeras letras: así
    // "solicitudes", "solicitud" y "solicitar" se buscan como la misma palabra.
    private static IEnumerable<string> Palabras(string texto)
    {
        var limpio = new StringBuilder(texto.Length);
        foreach (var caracter in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(caracter) != UnicodeCategory.NonSpacingMark)
            {
                limpio.Append(char.ToLowerInvariant(caracter));
            }
        }

        var palabra = new StringBuilder();
        for (var i = 0; i <= limpio.Length; i++)
        {
            var c = i < limpio.Length ? limpio[i] : ' ';
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                palabra.Append(c);
                continue;
            }

            if (palabra.Length >= 2)
            {
                var entera = palabra.ToString();
                if (!Vacias.Contains(entera))
                {
                    yield return entera.Length > LetrasPorPalabra ? entera[..LetrasPorPalabra] : entera;
                }
            }

            palabra.Clear();
        }
    }

    private sealed record Entrada(
        string Documento, string Apartado, string Texto, Dictionary<string, int> Frecuencias, int Longitud);

    private sealed class Indice
    {
        public required List<Entrada> Entradas { get; init; }
        public required Dictionary<string, int> Apariciones { get; init; }
        public required double LongitudMedia { get; init; }

        public static Indice Cargar()
        {
            var ensamblado = typeof(BaseConocimiento).Assembly;
            var entradas = new List<Entrada>();
            var nombres = ensamblado.GetManifestResourceNames()
                .Where(n => n.StartsWith(Prefijo, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal);
            foreach (var nombre in nombres)
            {
                using var flujo = ensamblado.GetManifestResourceStream(nombre)!;
                using var lector = new StreamReader(flujo, Encoding.UTF8);
                Trocear(lector.ReadToEnd(), entradas);
            }

            var apariciones = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var entrada in entradas)
            {
                foreach (var termino in entrada.Frecuencias.Keys)
                {
                    apariciones[termino] = apariciones.GetValueOrDefault(termino) + 1;
                }
            }

            return new Indice
            {
                Entradas = entradas,
                Apariciones = apariciones,
                LongitudMedia = entradas.Count == 0 ? 1 : entradas.Average(e => (double)e.Longitud)
            };
        }

        private static void Trocear(string contenido, List<Entrada> entradas)
        {
            string? documento = null;
            string? apartado = null;
            var cuerpo = new List<string>();

            void Cerrar()
            {
                var texto = string.Join('\n', cuerpo).Trim();
                if (documento is not null && apartado is not null && texto.Length > 0)
                {
                    entradas.Add(Crear(documento, apartado, texto));
                }
            }

            foreach (var linea in contenido.Replace("\r\n", "\n").Split('\n'))
            {
                if (linea.StartsWith("## ", StringComparison.Ordinal))
                {
                    Cerrar();
                    apartado = linea[3..].Trim();
                    cuerpo = [];
                }
                else if (linea.StartsWith("# ", StringComparison.Ordinal))
                {
                    documento = linea[2..].Trim();
                }
                else
                {
                    cuerpo.Add(linea);
                }
            }

            Cerrar();
        }

        private static Entrada Crear(string documento, string apartado, string texto)
        {
            // El título del apartado pesa más que el cuerpo.
            var palabras = new List<string>(Palabras(documento));
            for (var i = 0; i < PesoDelApartado; i++)
            {
                palabras.AddRange(Palabras(apartado));
            }

            palabras.AddRange(Palabras(texto));
            var frecuencias = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var palabra in palabras)
            {
                frecuencias[palabra] = frecuencias.GetValueOrDefault(palabra) + 1;
            }

            return new Entrada(documento, apartado, texto, frecuencias, palabras.Count);
        }
    }
}
