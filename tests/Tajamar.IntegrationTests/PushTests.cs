using System.Net;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Eventos;
using Tajamar.Web.Notificaciones;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

// No llama a ningún servicio de notificaciones: un manejador falso cuenta los envíos.
public sealed class PushTests : IAsyncLifetime
{
    private const string Direccion = "https://fcm.googleapis.com/fcm/send/prueba";
    private readonly string archivoClave = Path.Combine(Path.GetTempPath(), $"push-{Guid.NewGuid():N}.key");
    private BaseSqlTemporal baseTemporal = null!;
    private int usuarioId;
    private int eventoId;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();

        var usuario = new UsuarioPrueba { Nombre = "Asistente", Activo = true };
        db.UsuariosPrueba.Add(usuario);
        await db.SaveChangesAsync();
        usuarioId = usuario.Id;

        var evento = new Evento
        {
            CreadorId = usuarioId,
            Nombre = "Charla",
            Direccion = "Tajamar",
            FechaHora = DateTimeOffset.UtcNow.AddDays(3),
            EsHackaton = true
        };
        db.Eventos.Add(evento);
        await db.SaveChangesAsync();
        eventoId = evento.Id;
    }

    public async Task DisposeAsync()
    {
        File.Delete(archivoClave);
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task EnviaUnaSolaNotificacionYBorraLasSuscripcionesCaducadas()
    {
        var envios = new Envios();
        var push = new PushServicio(new HttpClient(envios), new ClavesPush(null, archivoClave));

        await using var db = baseTemporal.AbrirContexto();
        db.SuscripcionesPush.Add(new SuscripcionPush { UsuarioId = usuarioId, Direccion = Direccion });
        await db.SaveChangesAsync();
        db.AvisosEvento.AddRange(Aviso(TipoAvisoEvento.CambioHora), Aviso(TipoAvisoEvento.Cancelacion));
        await db.SaveChangesAsync();

        await push.EnviarPendientesAsync(db, default);
        await push.EnviarPendientesAsync(db, default);
        Assert.Equal(1, envios.Total);
        Assert.StartsWith("vapid t=", envios.Autorizacion);

        envios.Respuesta = HttpStatusCode.Gone;
        db.AvisosEvento.Add(Aviso(TipoAvisoEvento.CambioHora));
        await db.SaveChangesAsync();
        await push.EnviarPendientesAsync(db, default);

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Empty(await lectura.SuscripcionesPush.ToListAsync());
    }

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://localhost/abc", false)]
    [InlineData("https://fcm.googleapis.com.ejemplo.com/abc", false)]
    [InlineData(null, false)]
    public void SoloAceptaServiciosDeNotificacionesConocidos(string? direccion, bool valida) =>
        Assert.Equal(valida, PushServicio.DireccionValida(direccion));

    [Fact]
    public async Task UnDestinoGuardadoFueraDeLosServiciosConocidosNoGeneraUnaPeticion()
    {
        var envios = new Envios();
        var push = new PushServicio(new HttpClient(envios), new ClavesPush(null, archivoClave));

        var estado = await push.EnviarAsync("https://example.com/notificaciones", default);

        Assert.Equal(HttpStatusCode.Gone, estado);
        Assert.Equal(0, envios.Total);
        Assert.False(File.Exists(archivoClave));
    }

    private AvisoEvento Aviso(TipoAvisoEvento tipo) =>
        new() { EventoId = eventoId, DestinatarioId = usuarioId, Tipo = tipo };

    private sealed class Envios : HttpMessageHandler
    {
        public int Total { get; private set; }
        public string Autorizacion { get; private set; } = "";
        public HttpStatusCode Respuesta { get; set; } = HttpStatusCode.Created;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Total++;
            Autorizacion = request.Headers.TryGetValues("Authorization", out var v) ? v.Single() : "";
            return Task.FromResult(new HttpResponseMessage(Respuesta));
        }
    }
}
