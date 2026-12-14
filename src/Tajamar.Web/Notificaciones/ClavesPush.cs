using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Tajamar.Web.Notificaciones;

// Claves VAPID: identifican a este servidor ante los servicios de notificaciones de los navegadores.
// La privada llega por configuración o se crea la primera vez en un archivo fuera del repositorio.
public sealed class ClavesPush(string? clavePrivada, string archivo)
{
    private const string Contacto = "https://github.com/Gabriel6966/TajamarProyect";
    private readonly Lazy<ECDsa> clave = new(() => Cargar(clavePrivada, archivo));

    // Punto público sin comprimir, como lo pide el navegador.
    public string Publica
    {
        get
        {
            lock (clave)
            {
                var punto = clave.Value.ExportParameters(false).Q;
                byte[] bytes = [4, .. punto.X!, .. punto.Y!];
                return Base64Url(bytes);
            }
        }
    }

    // Cabecera Authorization para enviar a esa dirección (RFC 8292).
    public string Autorizacion(Uri destino, DateTimeOffset ahora)
    {
        var cabecera = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { typ = "JWT", alg = "ES256" }));
        var datos = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
        {
            aud = destino.GetLeftPart(UriPartial.Authority),
            exp = ahora.AddHours(12).ToUnixTimeSeconds(),
            sub = Contacto
        }));
        byte[] firma;
        lock (clave)
        {
            firma = clave.Value.SignData(Encoding.ASCII.GetBytes($"{cabecera}.{datos}"), HashAlgorithmName.SHA256);
        }
        return $"vapid t={cabecera}.{datos}.{Base64Url(firma)}, k={Publica}";
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static ECDsa Cargar(string? clavePrivada, string archivo)
    {
        var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (string.IsNullOrWhiteSpace(clavePrivada))
        {
            if (!File.Exists(archivo))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(archivo)!);
                File.WriteAllText(archivo, Convert.ToBase64String(ecdsa.ExportPkcs8PrivateKey()));
            }

            clavePrivada = File.ReadAllText(archivo);
        }

        ecdsa.ImportPkcs8PrivateKey(Convert.FromBase64String(clavePrivada.Trim()), out _);
        return ecdsa;
    }
}
