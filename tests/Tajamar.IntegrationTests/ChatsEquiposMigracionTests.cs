using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class ChatsEquiposMigracionTests
{
    [Fact]
    public async Task CreaElChatDeLosEquiposQueYaExistianSoloConSusMiembrosActivos()
    {
        await using var baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.GetService<IMigrator>().MigrateAsync("20261214200141_AnadirConversacionEquipo");

        var capitan = new UsuarioPrueba { Nombre = "Capitana ficticia", Activo = true };
        var antiguo = new UsuarioPrueba { Nombre = "Antiguo miembro", Activo = true };
        db.UsuariosPrueba.AddRange(capitan, antiguo);
        await db.SaveChangesAsync();
        var evento = new Evento
        {
            CreadorId = capitan.Id,
            Nombre = "Hackatón anterior",
            Direccion = "Campus Tajamar, Madrid",
            FechaHora = new DateTimeOffset(2027, 3, 6, 9, 0, 0, TimeSpan.FromHours(1)),
            EsHackaton = true
        };
        db.Eventos.Add(evento);
        await db.SaveChangesAsync();
        var hackaton = new Hackaton
        {
            EventoId = evento.Id,
            OrganizadorId = capitan.Id,
            MinMiembrosEquipo = 1,
            MaxMiembrosEquipo = 5,
            FechaLimiteInscripcion = evento.FechaHora,
            Estado = EstadoHackaton.Abierto
        };
        db.Hackatones.Add(hackaton);
        await db.SaveChangesAsync();
        var equipo = new Equipo { HackatonId = hackaton.Id, Nombre = "Equipo anterior", CapacidadMaxima = 4 };
        var disuelto = new Equipo
        {
            HackatonId = hackaton.Id,
            Nombre = "Equipo disuelto",
            CapacidadMaxima = 4,
            Estado = EstadoEquipo.Disuelto
        };
        db.Equipos.AddRange(equipo, disuelto);
        await db.SaveChangesAsync();
        db.MiembrosEquipo.AddRange(
            new MiembroEquipo { EquipoId = equipo.Id, HackatonId = hackaton.Id, UsuarioId = capitan.Id },
            new MiembroEquipo
            {
                EquipoId = equipo.Id,
                HackatonId = hackaton.Id,
                UsuarioId = antiguo.Id,
                Estado = EstadoMiembroEquipo.Baja
            });
        await db.SaveChangesAsync();

        await db.Database.MigrateAsync();

        var chat = await db.Conversaciones.AsNoTracking().Include(c => c.Miembros).SingleAsync();
        Assert.Equal(equipo.Id, chat.EquipoId);
        Assert.False(chat.EscrituraCerrada);
        Assert.Equal(capitan.Id, Assert.Single(chat.Miembros).UsuarioId);
    }
}
