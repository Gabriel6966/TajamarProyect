using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Eventos;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class HackatonesTests : IAsyncLifetime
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
    public async Task CreaYRecuperaUnHackatonVinculadoAUnaFichaDeEvento()
    {
        int eventoId;
        int hackatonId;

        await using (var db = baseTemporal.AbrirContexto())
        {
            var organizador = NuevoUsuario("Organizadora ficticia");
            var capitan = NuevoUsuario("Capitán ficticio");
            var participante = NuevoUsuario("Participante ficticia");
            var inactivo = NuevoUsuario("Usuario inactivo", activo: false);
            db.UsuariosPrueba.AddRange(organizador, capitan, participante, inactivo);
            await db.SaveChangesAsync();

            var evento = new Evento
            {
                CreadorId = organizador.Id,
                Nombre = "Hackatón de ejemplo",
                Direccion = "Campus Tajamar, Madrid",
                FechaHora = new DateTimeOffset(2027, 3, 6, 9, 0, 0, TimeSpan.FromHours(1)),
                EsHackaton = true
            };
            db.Eventos.Add(evento);
            await db.SaveChangesAsync();
            eventoId = evento.Id;

            var hackaton = new Hackaton
            {
                EventoId = eventoId,
                OrganizadorId = organizador.Id,
                MinMiembrosEquipo = 2,
                MaxMiembrosEquipo = 5,
                AforoTotalParticipantes = 40,
                FechaLimiteInscripcion = new DateTimeOffset(2027, 3, 5, 23, 59, 0, TimeSpan.FromHours(1)),
                Estado = EstadoHackaton.Abierto
            };
            db.Hackatones.Add(hackaton);
            await db.SaveChangesAsync();
            hackatonId = hackaton.Id;

            var equipo = new Equipo { HackatonId = hackatonId, Nombre = "Equipo Alfa", CapacidadMaxima = 4 };
            db.Equipos.Add(equipo);
            await db.SaveChangesAsync();

            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipo.Id,
                HackatonId = hackatonId,
                UsuarioId = capitan.Id,
                Rol = RolMiembroEquipo.Capitan
            });
            db.EquipoHabilidades.AddRange(
                new EquipoHabilidad { EquipoId = equipo.Id, Habilidad = "Backend" },
                new EquipoHabilidad { EquipoId = equipo.Id, Habilidad = "Datos" });
            await db.SaveChangesAsync();
        }

        await using var lectura = baseTemporal.AbrirContexto();
        var guardado = await lectura.Hackatones.SingleAsync();
        Assert.Equal(hackatonId, guardado.Id);
        Assert.Equal(eventoId, guardado.EventoId);
        Assert.Equal(EstadoHackaton.Abierto, guardado.Estado);
        Assert.Equal(5, guardado.MaxMiembrosEquipo);

        var ficha = await lectura.Eventos.SingleAsync(e => e.Id == guardado.EventoId);
        Assert.True(ficha.EsHackaton);
        Assert.Equal("Hackatón de ejemplo", ficha.Nombre);

        var equipoGuardado = await lectura.Equipos.SingleAsync();
        Assert.Equal(hackatonId, equipoGuardado.HackatonId);
        Assert.Equal(
            new[] { "Backend", "Datos" },
            await lectura.EquipoHabilidades.OrderBy(h => h.Habilidad).Select(h => h.Habilidad).ToArrayAsync());
    }

    [Fact]
    public async Task ImpideDosMembresiasActivasDelMismoUsuarioEnElHackaton()
    {
        var hackatonId = await SembrarHackatonAsync();
        int participanteId;
        int equipoId;

        await using (var db = baseTemporal.AbrirContexto())
        {
            var participante = NuevoUsuario("Participante duplicado");
            db.UsuariosPrueba.Add(participante);
            await db.SaveChangesAsync();
            participanteId = participante.Id;

            var equipo = new Equipo { HackatonId = hackatonId, Nombre = "Equipo Beta", CapacidadMaxima = 3 };
            db.Equipos.Add(equipo);
            await db.SaveChangesAsync();
            equipoId = equipo.Id;
        }

        // Primera membresía activa: correcta.
        await using (var db = baseTemporal.AbrirContexto())
        {
            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipoId,
                HackatonId = hackatonId,
                UsuarioId = participanteId
            });
            await db.SaveChangesAsync();
        }

        // Un segundo equipo del mismo hackatón debe chocar con el índice único filtrado.
        await using (var db = baseTemporal.AbrirContexto())
        {
            var otroEquipo = new Equipo { HackatonId = hackatonId, Nombre = "Equipo Gamma", CapacidadMaxima = 3 };
            db.Equipos.Add(otroEquipo);
            await db.SaveChangesAsync();

            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = otroEquipo.Id,
                HackatonId = hackatonId,
                UsuarioId = participanteId
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task ImpideSolicitudesPendientesDuplicadasAlMismoEquipo()
    {
        var hackatonId = await SembrarHackatonAsync();
        int equipoId;
        int aspiranteId;

        await using (var db = baseTemporal.AbrirContexto())
        {
            var aspirante = NuevoUsuario("Aspirante repetido");
            db.UsuariosPrueba.Add(aspirante);
            var equipo = new Equipo { HackatonId = hackatonId, Nombre = "Equipo Delta", CapacidadMaxima = 3 };
            db.Equipos.Add(equipo);
            await db.SaveChangesAsync();
            equipoId = equipo.Id;
            aspiranteId = aspirante.Id;
        }

        await using (var db = baseTemporal.AbrirContexto())
        {
            db.SolicitudesEquipo.Add(new SolicitudEquipo { EquipoId = equipoId, UsuarioId = aspiranteId });
            await db.SaveChangesAsync();
        }

        await using (var db = baseTemporal.AbrirContexto())
        {
            db.SolicitudesEquipo.Add(new SolicitudEquipo { EquipoId = equipoId, UsuarioId = aspiranteId });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    private static UsuarioPrueba NuevoUsuario(string nombre, bool activo = true) =>
        new() { Nombre = nombre, Activo = activo };

    private async Task<int> SembrarHackatonAsync()
    {
        await using var db = baseTemporal.AbrirContexto();
        var organizador = NuevoUsuario("Organizadora ficticia");
        db.UsuariosPrueba.Add(organizador);
        await db.SaveChangesAsync();

        var evento = new Evento
        {
            CreadorId = organizador.Id,
            Nombre = "Hackatón de ejemplo",
            Direccion = "Campus Tajamar, Madrid",
            FechaHora = new DateTimeOffset(2027, 3, 6, 9, 0, 0, TimeSpan.FromHours(1)),
            EsHackaton = true
        };
        db.Eventos.Add(evento);
        await db.SaveChangesAsync();

        var hackaton = new Hackaton
        {
            EventoId = evento.Id,
            OrganizadorId = organizador.Id,
            MinMiembrosEquipo = 2,
            MaxMiembrosEquipo = 5,
            FechaLimiteInscripcion = new DateTimeOffset(2027, 3, 5, 23, 59, 0, TimeSpan.FromHours(1)),
            Estado = EstadoHackaton.Abierto
        };
        db.Hackatones.Add(hackaton);
        await db.SaveChangesAsync();
        return hackaton.Id;
    }
}
