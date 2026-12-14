using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed partial class BloqueosTests
{
    [Fact]
    public async Task EnviaUnaVezPorDispositivoTrasConfirmarYConservaLaPlazaSiFallaPush()
    {
        await using var contexto = baseTemporal.AbrirContexto();
        // La aceptación usa el piloto de movilidad y los dispositivos usan sesiones reales con Tajamar simulado.
        await contexto.UsuariosPrueba.Where(cuenta => cuenta.Id == datos.LuisId || cuenta.Id == datos.OtraId)
            .ExecuteUpdateAsync(cambios => cambios.SetProperty(cuenta => cuenta.IdUsuarioTajamar, (int?)null));

        const string rutaPush = "/api/push";
        const string aceptado = "https://fcm.googleapis.com/fcm/send/entrega-local-uno";
        const string conFallo = "https://fcm.googleapis.com/fcm/send/entrega-local-dos";
        using var dispositivoUno = new DispositivoPushPrueba(aceptado);
        using var dispositivoDos = new DispositivoPushPrueba(conFallo);
        using var transporte = new ProveedorPushSimulado(conFallo);
        await using var web = CrearAplicacion(real: true);
        using var anaUno = ClienteReal(web);
        using var anaDos = ClienteReal(web);
        await EntrarRealAsync(anaUno, CuentaAna);
        await EntrarRealAsync(anaDos, CuentaAna);

        using var bloquear = await EnviarRealAsync(anaUno, HttpMethod.Put, RutaBloqueo);
        Assert.Equal(HttpStatusCode.NoContent, bloquear.StatusCode);
        using var optInUno = await EnviarRealAsync(anaUno, HttpMethod.Post, rutaPush, dispositivoUno.Datos);
        using var optInDos = await EnviarRealAsync(anaDos, HttpMethod.Post, rutaPush, dispositivoDos.Datos);
        Assert.Equal(HttpStatusCode.NoContent, optInUno.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, optInDos.StatusCode);

        await using var piloto = CrearAplicacion(real: false, enviosPush: transporte);
        using var luis = piloto.CreateClient();
        using var conductor = piloto.CreateClient();
        await EntrarPilotoAsync(luis, datos.LuisId);
        await EntrarPilotoAsync(conductor, datos.OtraId);
        var ruta = $"/api/trayectos/{datos.ConsentirId}/solicitudes";
        using var crear = await luis.PostAsync(ruta, content: null);
        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        var alta = await crear.Content.ReadFromJsonAsync<JsonElement>();
        var id = alta.GetProperty("solicitudId").GetInt32();
        Assert.Equal("Pendiente", alta.GetProperty("estado").GetString());
        Assert.Empty(transporte.Intentos);

        var aceptar = $"{ruta}/{id}/aceptar";
        using var decision = await conductor.PostAsync(aceptar, content: null);
        Assert.Equal(HttpStatusCode.OK, decision.StatusCode);
        Assert.Equal(EstadoSolicitud.Aceptada, await LeerEstadoAsync(id));
        var aviso = Assert.Single(await AvisosPropiosAsync(anaUno));
        Assert.False(aviso.GetProperty("leido").GetBoolean());

        var intentoUno = Assert.Single(transporte.Intentos, intento => intento.Direccion == aceptado);
        var intentoDos = Assert.Single(transporte.Intentos, intento => intento.Direccion == conFallo);
        var ticketUno = dispositivoUno.LeerTicket(intentoUno.Cuerpo);
        var ticketDos = dispositivoDos.LeerTicket(intentoDos.Cuerpo);
        Assert.NotEqual(ticketUno, ticketDos);
        using var confirmarEntrega = await AutorizarPushAsync(anaUno, ticketUno);
        using var otraSesion = await AutorizarPushAsync(anaDos, ticketUno);
        Assert.Equal(HttpStatusCode.NoContent, confirmarEntrega.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otraSesion.StatusCode);

        using var repetida = await conductor.PostAsync(aceptar, content: null);
        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);
        Assert.Equal(2, transporte.Intentos.Count);

        using var salir = await EnviarRealAsync(anaUno, HttpMethod.Delete, "/api/acceso/sesion");
        Assert.Equal(HttpStatusCode.NoContent, salir.StatusCode);
        using var yaNoPuede = await AutorizarPushAsync(anaUno, ticketUno);
        using var otroSigueVinculado = await AutorizarPushAsync(anaDos, ticketDos);
        Assert.Equal(HttpStatusCode.Unauthorized, yaNoPuede.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, otroSigueVinculado.StatusCode);
        Assert.Single(await AvisosPropiosAsync(anaDos));
    }

    private static async Task<HttpResponseMessage> AutorizarPushAsync(HttpClient cliente, string ticket)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/push/trayectos/entrega");
        peticion.Headers.Add("X-Tajamar-Push", ticket);
        return await cliente.SendAsync(peticion);
    }

    private sealed class DispositivoPushPrueba(string direccion) : IDisposable
    {
        private readonly ECDiffieHellman clave = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        private readonly byte[] autenticacion = RandomNumberGenerator.GetBytes(16);

        public object Datos => new
        {
            direccion,
            claves = new
            {
                p256dh = WebEncoders.Base64UrlEncode(ClavePublica()),
                auth = WebEncoders.Base64UrlEncode(autenticacion)
            }
        };

        // El receptor verifica el registro según RFC 8291 usando su propia clave privada.
        public string LeerTicket(byte[] cuerpo)
        {
            var tamanoRegistro = BinaryPrimitives.ReadUInt32BigEndian(cuerpo.AsSpan(16, 4));
            var longitudClaveEmisor = cuerpo[20];
            Assert.Equal(4096u, tamanoRegistro);
            Assert.Equal(65, longitudClaveEmisor);
            var claveEmisor = cuerpo[21..(21 + longitudClaveEmisor)];
            using var emisor = ECDiffieHellman.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = claveEmisor[1..33], Y = claveEmisor[33..] }
            });
            using var publicaEmisor = emisor.PublicKey;
            var secreto = clave.DeriveRawSecretAgreement(publicaEmisor);
            byte[] contexto = [.. "WebPush: info\0"u8, .. ClavePublica(), .. claveEmisor];
            var ikm = Expandir(secreto, autenticacion, contexto, 32);
            var claveContenido = Expandir(ikm, cuerpo[..16], "Content-Encoding: aes128gcm\0"u8.ToArray(), 16);
            var nonce = Expandir(ikm, cuerpo[..16], "Content-Encoding: nonce\0"u8.ToArray(), 12);
            var registro = new byte[cuerpo.Length - 21 - longitudClaveEmisor - 16];
            using var cifrado = new AesGcm(claveContenido, 16);
            cifrado.Decrypt(nonce, cuerpo.AsSpan(21 + longitudClaveEmisor, registro.Length), cuerpo.AsSpan(^16), registro);
            Assert.Equal(2, registro[^1]);

            using var documento = JsonDocument.Parse(registro.AsMemory(0, registro.Length - 1));
            Assert.Equal("novedad-trayecto", documento.RootElement.GetProperty("tipo").GetString());
            Assert.Equal(2, documento.RootElement.EnumerateObject().Count());
            return Assert.IsType<string>(documento.RootElement.GetProperty("ticket").GetString());
        }

        private byte[] ClavePublica()
        {
            var punto = clave.ExportParameters(false).Q;
            return [4, .. punto.X!, .. punto.Y!];
        }

        private static byte[] Expandir(byte[] secreto, byte[] sal, byte[] contexto, int longitud)
        {
            byte[] bloque = [.. contexto, 1];
            return HMACSHA256.HashData(HMACSHA256.HashData(sal, secreto), bloque)[..longitud];
        }

        public void Dispose() => clave.Dispose();
    }

    private sealed class ProveedorPushSimulado(string conFallo) : HttpMessageHandler
    {
        public ConcurrentQueue<(string Direccion, byte[] Cuerpo)> Intentos { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("600", Assert.Single(request.Headers.GetValues("TTL")));
            var cuerpo = Assert.IsAssignableFrom<HttpContent>(request.Content);
            Assert.Equal("aes128gcm", Assert.Single(cuerpo.Headers.ContentEncoding));
            Assert.Equal("application/octet-stream", cuerpo.Headers.ContentType?.MediaType);
            var direccion = Assert.IsType<Uri>(request.RequestUri).AbsoluteUri;
            Intentos.Enqueue((direccion, await cuerpo.ReadAsByteArrayAsync(cancellationToken)));

            if (direccion == conFallo)
            {
                throw new HttpRequestException("Fallo simulado del proveedor push.");
            }
            return new HttpResponseMessage(HttpStatusCode.Created);
        }
    }
}
