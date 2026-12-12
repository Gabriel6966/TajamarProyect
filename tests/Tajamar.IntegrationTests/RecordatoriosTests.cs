using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Eventos;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class RecordatoriosTests : IAsyncLifetime
{
    private BaseSqlTemporal baseTemporal = null!;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task AvisaUnaVezEnLas24HorasAnterioresYDeNuevoSiSeAplaza()
    {
        var ahora = DateTimeOffset.UtcNow;
        await using var db = baseTemporal.AbrirContexto();
        var usuario = new UsuarioPrueba { Nombre = "Asistente", Activo = true };
        db.UsuariosPrueba.Add(usuario);
        await db.SaveChangesAsync();

        var cercano = Nuevo(usuario.Id, "Cercano", ahora.AddHours(23));
        var lejano = Nuevo(usuario.Id, "Lejano", ahora.AddHours(30));
        var cancelado = Nuevo(usuario.Id, "Cancelado", ahora.AddHours(2));
        cancelado.Cancelado = true;
        db.Eventos.AddRange(cercano, lejano, cancelado);
        await db.SaveChangesAsync();
        db.Asistencias.AddRange(
            new Asistencia { EventoId = cercano.Id, UsuarioId = usuario.Id },
            new Asistencia { EventoId = lejano.Id, UsuarioId = usuario.Id },
            new Asistencia { EventoId = cancelado.Id, UsuarioId = usuario.Id });
        await db.SaveChangesAsync();

        await RecordatoriosEvento.CrearAsync(db, ahora, default);
        await RecordatoriosEvento.CrearAsync(db, ahora.AddMinutes(1), default);

        var aviso = Assert.Single(await db.AvisosEvento.AsNoTracking().ToListAsync());
        Assert.Equal(cercano.Id, aviso.EventoId);
        Assert.Equal(TipoAvisoEvento.Recordatorio, aviso.Tipo);

        // Se aplaza tres días: al acercarse la nueva fecha se recuerda otra vez.
        cercano.FechaHora = ahora.AddDays(3);
        await db.SaveChangesAsync();
        await RecordatoriosEvento.CrearAsync(db, ahora.AddDays(2).AddHours(1), default);

        Assert.Equal(2, await db.AvisosEvento.CountAsync(a => a.EventoId == cercano.Id));
    }

    private static Evento Nuevo(int creadorId, string nombre, DateTimeOffset fechaHora) => new()
    {
        CreadorId = creadorId,
        Nombre = nombre,
        Direccion = "Tajamar",
        FechaHora = fechaHora,
        EsHackaton = true
    };
}
