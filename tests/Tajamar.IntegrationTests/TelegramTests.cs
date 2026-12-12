using System.Net;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Eventos;
using Tajamar.Web.Notificaciones;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

// No llama a Telegram: un manejador falso cuenta los envíos.
public sealed class TelegramTests : IAsyncLifetime
{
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
            FechaHora = DateTimeOffset.UtcNow.AddDays(1),
            EsHackaton = true
        };
        db.Eventos.Add(evento);
        await db.SaveChangesAsync();
        eventoId = evento.Id;
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task ConectaConElCodigoEnviaUnaVezYSeDesconecta()
    {
        var envios = new Envios();
        var telegram = Servicio(envios);
        await GuardarCodigoAsync("ABC123", DateTimeOffset.UtcNow.AddMinutes(5));

        await using var db = baseTemporal.AbrirContexto();
        await telegram.ProcesarAsync(db, 111, "/start ABC123", default);
        db.AvisosEvento.Add(new AvisoEvento
        {
            EventoId = eventoId,
            DestinatarioId = usuarioId,
            Tipo = TipoAvisoEvento.Cancelacion
        });
        await db.SaveChangesAsync();

        await telegram.EnviarPendientesAsync(db, default);
        await telegram.EnviarPendientesAsync(db, default);
        Assert.Equal(2, envios.Total); // La bienvenida y un solo aviso.

        await telegram.ProcesarAsync(db, 111, "/parar", default);
        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Empty(await lectura.VinculosTelegram.ToListAsync());
    }

    [Fact]
    public async Task UnCodigoCaducadoNoConecta()
    {
        var telegram = Servicio(new Envios());
        await GuardarCodigoAsync("VIEJO", DateTimeOffset.UtcNow.AddMinutes(-1));

        await using var db = baseTemporal.AbrirContexto();
        await telegram.ProcesarAsync(db, 111, "/start VIEJO", default);

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Null((await lectura.VinculosTelegram.SingleAsync()).ChatId);
    }

    private async Task GuardarCodigoAsync(string codigo, DateTimeOffset caduca)
    {
        await using var db = baseTemporal.AbrirContexto();
        db.VinculosTelegram.Add(new VinculoTelegram { UsuarioId = usuarioId, Codigo = codigo, CodigoCaduca = caduca });
        await db.SaveChangesAsync();
    }

    private static TelegramServicio Servicio(Envios envios) =>
        new(new HttpClient(envios), new TelegramOpciones("token-falso", "bot_falso"));

    private sealed class Envios : HttpMessageHandler
    {
        public int Total { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Total++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
