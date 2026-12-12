using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Eventos;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class EventosTests : IAsyncLifetime
{
    private BaseSqlTemporal baseTemporal = null!;
    private int creadorId;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();

        var creador = new UsuarioPrueba { Nombre = "Creadora de eventos", Activo = true };
        db.UsuariosPrueba.Add(creador);
        await db.SaveChangesAsync();
        creadorId = creador.Id;
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(false, "https://ejemplo.test/evento")]
    [InlineData(true, null)]
    public async Task GuardaEventoConWebYHackatonSinWeb(bool esHackaton, string? web)
    {
        var fecha = new DateTimeOffset(2027, 1, 15, 18, 0, 0, TimeSpan.FromHours(1));
        await using (var db = baseTemporal.AbrirContexto())
        {
            db.Eventos.Add(Nuevo(esHackaton, web, fecha));
            await db.SaveChangesAsync();
        }

        await using var lectura = baseTemporal.AbrirContexto();
        var guardado = await lectura.Eventos.SingleAsync();
        Assert.Equal(fecha, guardado.FechaHora);
        Assert.Equal(web, guardado.Web);
        Assert.False(guardado.Cancelado);
        Assert.False(guardado.Finalizado);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RechazaEventoSinWeb(string? web)
    {
        await using var db = baseTemporal.AbrirContexto();
        db.Eventos.Add(Nuevo(false, web, DateTimeOffset.UtcNow.AddDays(1)));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task RechazaEventoDeUnCreadorInexistente()
    {
        await using var db = baseTemporal.AbrirContexto();
        var evento = Nuevo(true, null, DateTimeOffset.UtcNow.AddDays(1));
        evento.CreadorId = creadorId + 1000;
        db.Eventos.Add(evento);

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    private Evento Nuevo(bool esHackaton, string? web, DateTimeOffset fecha) => new()
    {
        CreadorId = creadorId,
        Nombre = "Charla de prueba",
        Direccion = "Dirección de prueba",
        FechaHora = fecha,
        Web = web,
        EsHackaton = esHackaton
    };
}
