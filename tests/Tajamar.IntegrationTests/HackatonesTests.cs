using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Threading.Channels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Tajamar.Web.Datos;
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

    [Fact]
    public async Task ConsultaElDetalleDelHackatonConSuFichaYEquipos()
    {
        var escenario = await SembrarEscenarioAsync();
        await using (var db = baseTemporal.AbrirContexto())
        {
            var equipo = new Equipo { HackatonId = escenario.HackatonId, Nombre = "Equipo Alfa", CapacidadMaxima = 4 };
            db.Equipos.Add(equipo);
            await db.SaveChangesAsync();

            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipo.Id,
                HackatonId = escenario.HackatonId,
                UsuarioId = escenario.CapitanId,
                Rol = RolMiembroEquipo.Capitan
            });
            db.EquipoHabilidades.AddRange(
                new EquipoHabilidad { EquipoId = equipo.Id, Habilidad = "Backend" },
                new EquipoHabilidad { EquipoId = equipo.Id, Habilidad = "Datos" });
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);

        using var respuesta = await cliente.GetAsync($"/api/hackatones/{escenario.HackatonId}");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var detalle = await respuesta.Content.ReadFromJsonAsync<DetalleHackaton>();
        Assert.NotNull(detalle);
        Assert.Equal("Abierto", detalle.Estado);
        Assert.Equal(40, detalle.AforoTotalParticipantes);
        // 40 plazas de aforo menos el capitán ya inscrito.
        Assert.Equal(39, detalle.PlazasLibres);
        Assert.Equal("Hackatón de ejemplo", detalle.Ficha.Nombre);
        Assert.True(detalle.Ficha.EsHackaton);

        var equipoLeido = Assert.Single(detalle.Equipos);
        Assert.Equal("Equipo Alfa", equipoLeido.Nombre);
        Assert.Equal(3, equipoLeido.PlazasLibres);
        Assert.Equal(new[] { "Backend", "Datos" }, equipoLeido.Habilidades);

        using var inexistente = await cliente.GetAsync($"/api/hackatones/{escenario.HackatonId + 1000}");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    [Fact]
    public async Task CreaUnEquipoConCapitanYOcupaUnaPlaza()
    {
        var escenario = await SembrarEscenarioAsync();
        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);

        using var respuesta = await cliente.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos",
            new { Nombre = "Equipo Nueva", Descripcion = "Buscamos backend", CapacidadMaxima = 4, Habilidades = new[] { "Backend", "Datos" } });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var creado = await respuesta.Content.ReadFromJsonAsync<EquipoCreado>();
        Assert.NotNull(creado);
        Assert.Equal("Abierto", creado.Estado);
        Assert.Equal(4, creado.CapacidadMaxima);
        Assert.Equal(3, creado.PlazasLibres);
        Assert.Equal(new[] { "Backend", "Datos" }, creado.Habilidades);

        await using var db = baseTemporal.AbrirContexto();
        var miembro = await db.MiembrosEquipo.SingleAsync();
        Assert.Equal(escenario.ParticipanteId, miembro.UsuarioId);
        Assert.Equal(RolMiembroEquipo.Capitan, miembro.Rol);
        Assert.Equal(EstadoMiembroEquipo.Activo, miembro.Estado);
        Assert.Equal(1, await db.Equipos.CountAsync());
        Assert.Equal(2, await db.EquipoHabilidades.CountAsync());
    }

    [Fact]
    public async Task RechazaCrearEquipoAUsuarioInactivoOYaInscrito()
    {
        var escenario = await SembrarEscenarioAsync();
        await using (var db = baseTemporal.AbrirContexto())
        {
            var equipo = new Equipo { HackatonId = escenario.HackatonId, Nombre = "Equipo Existente", CapacidadMaxima = 3 };
            db.Equipos.Add(equipo);
            await db.SaveChangesAsync();
            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipo.Id,
                HackatonId = escenario.HackatonId,
                UsuarioId = escenario.ParticipanteId,
                Rol = RolMiembroEquipo.Capitan
            });
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();

        // Un usuario que ya pertenece a un equipo del hackatón no puede crear otro.
        using var inscrito = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);
        using var rechazoInscrito = await inscrito.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos", new { Nombre = "Equipo Duplicado" });
        Assert.Equal(HttpStatusCode.Conflict, rechazoInscrito.StatusCode);

        // Un usuario activo que se desactiva tras iniciar sesión es rechazado en el servidor.
        using var inactivo = await ClienteConSesionAsync(aplicacion, escenario.AspiranteId);
        await using (var db = baseTemporal.AbrirContexto())
        {
            var usuario = await db.UsuariosPrueba.SingleAsync(u => u.Id == escenario.AspiranteId);
            usuario.Activo = false;
            await db.SaveChangesAsync();
        }

        using var rechazoInactivo = await inactivo.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos", new { Nombre = "Equipo Inactivo" });
        Assert.Equal(HttpStatusCode.Forbidden, rechazoInactivo.StatusCode);

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(1, await lectura.Equipos.CountAsync());
    }

    [Fact]
    public async Task RechazaCrearEquipoTrasLaFechaLimiteDeInscripcion()
    {
        var escenario = await SembrarEscenarioAsync();
        await using (var db = baseTemporal.AbrirContexto())
        {
            var hackaton = await db.Hackatones.SingleAsync(h => h.Id == escenario.HackatonId);
            hackaton.FechaLimiteInscripcion = DateTimeOffset.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);
        using var respuesta = await cliente.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos", new { Nombre = "Equipo fuera de plazo" });
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.False(await lectura.Equipos.AnyAsync());
    }

    [Fact]
    public async Task RechazaCrearEquipoCuandoElHackatonHaCubiertoSuAforo()
    {
        var escenario = await SembrarEscenarioAsync();
        await using (var db = baseTemporal.AbrirContexto())
        {
            var hackaton = await db.Hackatones.SingleAsync(h => h.Id == escenario.HackatonId);
            hackaton.AforoTotalParticipantes = 1;
            var equipo = new Equipo { HackatonId = escenario.HackatonId, Nombre = "Equipo existente", CapacidadMaxima = 3 };
            db.Equipos.Add(equipo);
            await db.SaveChangesAsync();
            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipo.Id,
                HackatonId = escenario.HackatonId,
                UsuarioId = escenario.CapitanId,
                Rol = RolMiembroEquipo.Capitan
            });
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);
        using var respuesta = await cliente.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos", new { Nombre = "Equipo sin aforo" });
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(1, await lectura.Equipos.CountAsync());
    }

    [Fact]
    public async Task RechazaCrearEquipoSiElEventoVinculadoEstaFinalizadoOCancelado()
    {
        var escenario = await SembrarEscenarioAsync();
        var ruta = $"/api/hackatones/{escenario.HackatonId}/equipos";

        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);

        await MarcarEventoAsync(escenario.HackatonId, finalizado: true);
        using var finalizado = await cliente.PostAsJsonAsync(ruta, new { Nombre = "Equipo con evento finalizado" });
        Assert.Equal(HttpStatusCode.Conflict, finalizado.StatusCode);

        await MarcarEventoAsync(escenario.HackatonId, cancelado: true);
        using var cancelado = await cliente.PostAsJsonAsync(ruta, new { Nombre = "Equipo con evento cancelado" });
        Assert.Equal(HttpStatusCode.Conflict, cancelado.StatusCode);

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.False(await lectura.Equipos.AnyAsync());
    }

    [Fact]
    public async Task FiltraEquiposAbiertosPorHabilidadExcluyendoCompletosYCerrados()
    {
        var escenario = await SembrarEscenarioAsync();
        int hackatonCerradoId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            // Abierto con plazas que busca Backend y Datos.
            var abiertoBackend = new Equipo { HackatonId = escenario.HackatonId, Nombre = "Abierto Backend", CapacidadMaxima = 4 };
            // Abierto con plazas que busca Frontend.
            var abiertoFrontend = new Equipo { HackatonId = escenario.HackatonId, Nombre = "Abierto Frontend", CapacidadMaxima = 4 };
            // Abierto pero sin plazas libres: queda fuera de la búsqueda de vacantes.
            var lleno = new Equipo { HackatonId = escenario.HackatonId, Nombre = "Abierto Lleno", CapacidadMaxima = 2 };
            // Completo: excluido por su estado.
            var completo = new Equipo
            {
                HackatonId = escenario.HackatonId,
                Nombre = "Equipo Completo",
                CapacidadMaxima = 2,
                Estado = EstadoEquipo.Completo
            };
            db.Equipos.AddRange(abiertoBackend, abiertoFrontend, lleno, completo);
            await db.SaveChangesAsync();

            db.MiembrosEquipo.AddRange(
                new MiembroEquipo { EquipoId = lleno.Id, HackatonId = escenario.HackatonId, UsuarioId = escenario.CapitanId },
                new MiembroEquipo { EquipoId = lleno.Id, HackatonId = escenario.HackatonId, UsuarioId = escenario.AspiranteId });
            db.EquipoHabilidades.AddRange(
                new EquipoHabilidad { EquipoId = abiertoBackend.Id, Habilidad = "Backend" },
                new EquipoHabilidad { EquipoId = abiertoBackend.Id, Habilidad = "Datos" },
                new EquipoHabilidad { EquipoId = abiertoFrontend.Id, Habilidad = "Frontend" },
                new EquipoHabilidad { EquipoId = lleno.Id, Habilidad = "Backend" },
                new EquipoHabilidad { EquipoId = completo.Id, Habilidad = "Backend" });
            await db.SaveChangesAsync();

            // Un hackatón finalizado con un equipo que busca Backend no aparece en la búsqueda de vacantes.
            var evento2 = new Evento
            {
                CreadorId = escenario.OrganizadorId,
                Nombre = "Hackatón finalizado",
                Direccion = "Campus Tajamar, Madrid",
                FechaHora = new DateTimeOffset(2027, 1, 9, 9, 0, 0, TimeSpan.FromHours(1)),
                EsHackaton = true
            };
            db.Eventos.Add(evento2);
            await db.SaveChangesAsync();

            var cerrado = new Hackaton
            {
                EventoId = evento2.Id,
                OrganizadorId = escenario.OrganizadorId,
                MaxMiembrosEquipo = 5,
                FechaLimiteInscripcion = new DateTimeOffset(2027, 1, 8, 23, 59, 0, TimeSpan.FromHours(1)),
                Estado = EstadoHackaton.Finalizado
            };
            db.Hackatones.Add(cerrado);
            await db.SaveChangesAsync();
            hackatonCerradoId = cerrado.Id;

            var equipoCerrado = new Equipo { HackatonId = cerrado.Id, Nombre = "Cerrado Backend", CapacidadMaxima = 4 };
            db.Equipos.Add(equipoCerrado);
            await db.SaveChangesAsync();
            db.EquipoHabilidades.Add(new EquipoHabilidad { EquipoId = equipoCerrado.Id, Habilidad = "Backend" });
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);

        var porBackend = await cliente.GetFromJsonAsync<EquipoLeido[]>(
            $"/api/hackatones/{escenario.HackatonId}/equipos?habilidad=Backend");
        Assert.Equal("Abierto Backend", Assert.Single(porBackend!).Nombre);

        var porBackendYDatos = await cliente.GetFromJsonAsync<EquipoLeido[]>(
            $"/api/hackatones/{escenario.HackatonId}/equipos?habilidad=Backend&habilidad=Datos");
        Assert.Equal("Abierto Backend", Assert.Single(porBackendYDatos!).Nombre);

        var porFrontend = await cliente.GetFromJsonAsync<EquipoLeido[]>(
            $"/api/hackatones/{escenario.HackatonId}/equipos?habilidad=Frontend");
        Assert.Equal("Abierto Frontend", Assert.Single(porFrontend!).Nombre);

        var sinFiltro = await cliente.GetFromJsonAsync<EquipoLeido[]>(
            $"/api/hackatones/{escenario.HackatonId}/equipos");
        Assert.Equal(2, sinFiltro!.Length);

        var cerradoLeido = await cliente.GetFromJsonAsync<EquipoLeido[]>(
            $"/api/hackatones/{hackatonCerradoId}/equipos?habilidad=Backend");
        Assert.Empty(cerradoLeido!);
    }

    [Fact]
    public async Task SolicitarUnionEsIdempotenteAnteDoblesEnvios()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId);

        await using var aplicacion = CrearAplicacion();
        using var candidato = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);
        var ruta = $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId}/solicitudes";

        using var primera = await candidato.PostAsync(ruta, null);
        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);

        // El reintento consecutivo no duplica la solicitud.
        using var repetida = await candidato.PostAsync(ruta, null);
        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);

        // Dos envíos simultáneos de otro usuario dejan una única solicitud pendiente.
        using var aspiranteA = await ClienteConSesionAsync(aplicacion, escenario.AspiranteId);
        using var aspiranteB = await ClienteConSesionAsync(aplicacion, escenario.AspiranteId);
        var simultaneas = await Task.WhenAll(
            aspiranteA.PostAsync(ruta, null),
            aspiranteB.PostAsync(ruta, null));
        using (simultaneas[0])
        using (simultaneas[1])
        {
            Assert.Equal(1, simultaneas.Count(r => r.StatusCode == HttpStatusCode.Created));
            Assert.Equal(1, simultaneas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        }

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(1, await db.SolicitudesEquipo.CountAsync(
            s => s.EquipoId == equipoId && s.UsuarioId == escenario.ParticipanteId));
        Assert.Equal(1, await db.SolicitudesEquipo.CountAsync(
            s => s.EquipoId == equipoId && s.UsuarioId == escenario.AspiranteId));
        Assert.Equal(2, await db.SolicitudesEquipo.CountAsync(
            s => s.EquipoId == equipoId && s.Estado == EstadoSolicitudEquipo.Pendiente));
        // Ninguna plaza se ha consumido: solo el capitán sigue activo.
        Assert.Equal(1, await db.MiembrosEquipo.CountAsync(
            m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo));
    }

    [Fact]
    public async Task AceptarSolicitudOcupaUnaPlazaSoloConElCapitan()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId);
        var solicitudId = await SembrarSolicitudAsync(equipoId, escenario.ParticipanteId);
        var ruta = $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId}/solicitudes/{solicitudId}/aceptar";

        await using var aplicacion = CrearAplicacion();

        // Un usuario que no es capitán no puede aceptar.
        using var ajeno = await ClienteConSesionAsync(aplicacion, escenario.AspiranteId);
        using var prohibido = await ajeno.PostAsync(ruta, null);
        Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);

        // El capitán acepta: entra el miembro y se descuenta una plaza.
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var aceptada = await capitan.PostAsync(ruta, null);
        Assert.Equal(HttpStatusCode.OK, aceptada.StatusCode);

        await using (var db = baseTemporal.AbrirContexto())
        {
            var solicitud = await db.SolicitudesEquipo.SingleAsync(s => s.Id == solicitudId);
            Assert.Equal(EstadoSolicitudEquipo.Aceptada, solicitud.Estado);
            Assert.NotNull(solicitud.ResueltaEn);
            var miembro = await db.MiembrosEquipo.SingleAsync(
                m => m.EquipoId == equipoId && m.UsuarioId == escenario.ParticipanteId);
            Assert.Equal(RolMiembroEquipo.Miembro, miembro.Rol);
            Assert.Equal(EstadoMiembroEquipo.Activo, miembro.Estado);
            Assert.Equal(2, await db.MiembrosEquipo.CountAsync(
                m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo));
        }

        // El reintento sobre la solicitud ya resuelta no vuelve a ocupar plaza.
        using var reintento = await capitan.PostAsync(ruta, null);
        Assert.Equal(HttpStatusCode.Conflict, reintento.StatusCode);
        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(2, await lectura.MiembrosEquipo.CountAsync(
            m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo));
    }

    [Fact]
    public async Task RechazaAceptacionSiElCandidatoYaEstaEnOtroEquipo()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoA = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId);
        var equipoB = await SembrarEquipoAsync(escenario.HackatonId, escenario.AspiranteId);
        var solicitudId = await SembrarSolicitudAsync(equipoA, escenario.ParticipanteId);
        await using (var db = baseTemporal.AbrirContexto())
        {
            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipoB,
                HackatonId = escenario.HackatonId,
                UsuarioId = escenario.ParticipanteId
            });
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var respuesta = await capitan.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoA}/solicitudes/{solicitudId}/aceptar", null);
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);

        await using var lectura = baseTemporal.AbrirContexto();
        // No se altera la solicitud ni se consume plaza en el equipo A.
        Assert.Equal(EstadoSolicitudEquipo.Pendiente,
            (await lectura.SolicitudesEquipo.SingleAsync(s => s.Id == solicitudId)).Estado);
        Assert.Equal(1, await lectura.MiembrosEquipo.CountAsync(
            m => m.EquipoId == equipoA && m.Estado == EstadoMiembroEquipo.Activo));
    }

    [Fact]
    public async Task DosAceptacionesSimultaneasEnEquiposDistintosNoSuperanElAforo()
    {
        var escenario = await SembrarEscenarioAsync();
        var otroCandidatoId = await CrearUsuarioAsync("Candidata sin plaza");
        var equipoA = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId);
        var equipoB = await SembrarEquipoAsync(escenario.HackatonId, escenario.AspiranteId);
        var solicitudA = await SembrarSolicitudAsync(equipoA, escenario.ParticipanteId);
        var solicitudB = await SembrarSolicitudAsync(equipoB, otroCandidatoId);
        await using (var db = baseTemporal.AbrirContexto())
        {
            var hackaton = await db.Hackatones.SingleAsync(h => h.Id == escenario.HackatonId);
            hackaton.AforoTotalParticipantes = 3; // Dos capitanes y una sola plaza libre.
            await db.SaveChangesAsync();
        }

        var barrera = new BarreraDeTransacciones();
        await using var aplicacion = CrearAplicacion(barrera);
        using var capitanA = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var capitanB = await ClienteConSesionAsync(aplicacion, escenario.AspiranteId);

        var respuestas = await Task.WhenAll(
            capitanA.PostAsync(RutaSolicitud(escenario.HackatonId, equipoA, solicitudA, "aceptar"), null),
            capitanB.PostAsync(RutaSolicitud(escenario.HackatonId, equipoB, solicitudB, "aceptar"), null));
        using (respuestas[0])
        using (respuestas[1])
        {
            Assert.Equal(1, respuestas.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, respuestas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        }

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(3, await lectura.MiembrosEquipo.CountAsync(
            m => m.HackatonId == escenario.HackatonId && m.Estado == EstadoMiembroEquipo.Activo));
    }

    [Fact]
    public async Task RechazaAceptarSolicitudCuandoElHackatonHaCubiertoSuAforo()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId);
        var solicitudId = await SembrarSolicitudAsync(equipoId, escenario.ParticipanteId);
        await using (var db = baseTemporal.AbrirContexto())
        {
            var hackaton = await db.Hackatones.SingleAsync(h => h.Id == escenario.HackatonId);
            hackaton.AforoTotalParticipantes = 1;
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var respuesta = await capitan.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId}/solicitudes/{solicitudId}/aceptar", null);
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(EstadoSolicitudEquipo.Pendiente,
            (await lectura.SolicitudesEquipo.SingleAsync(s => s.Id == solicitudId)).Estado);
        Assert.Equal(1, await lectura.MiembrosEquipo.CountAsync(
            m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo));
    }

    [Fact]
    public async Task RechazarORetirarNoConsumePlazaYElUsuarioSigueLibre()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipo = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId);
        var otroEquipo = await SembrarEquipoAsync(escenario.HackatonId, escenario.AspiranteId);
        var rechazable = await SembrarSolicitudAsync(equipo, escenario.ParticipanteId);
        var retirable = await SembrarSolicitudAsync(otroEquipo, escenario.ParticipanteId);

        await using var aplicacion = CrearAplicacion();

        // El capitán rechaza una solicitud pendiente.
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var rechazo = await capitan.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipo}/solicitudes/{rechazable}/rechazar", null);
        Assert.Equal(HttpStatusCode.OK, rechazo.StatusCode);

        // El solicitante retira la otra.
        using var solicitante = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);
        using var retirada = await solicitante.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{otroEquipo}/solicitudes/{retirable}/retirar", null);
        Assert.Equal(HttpStatusCode.OK, retirada.StatusCode);

        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.Equal(EstadoSolicitudEquipo.Rechazada,
                (await db.SolicitudesEquipo.SingleAsync(s => s.Id == rechazable)).Estado);
            Assert.Equal(EstadoSolicitudEquipo.Retirada,
                (await db.SolicitudesEquipo.SingleAsync(s => s.Id == retirable)).Estado);
            // Ninguno de los dos equipos consume plazas.
            Assert.Equal(1, await db.MiembrosEquipo.CountAsync(
                m => m.EquipoId == equipo && m.Estado == EstadoMiembroEquipo.Activo));
            Assert.Equal(1, await db.MiembrosEquipo.CountAsync(
                m => m.EquipoId == otroEquipo && m.Estado == EstadoMiembroEquipo.Activo));
        }

        // Tras retirar, sigue libre para volver a postularse.
        using var nuevoIntento = await solicitante.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipo}/solicitudes", null);
        Assert.Equal(HttpStatusCode.Created, nuevoIntento.StatusCode);
    }

    [Fact]
    public async Task ConcurrenciaEnLaUltimaPlazaSoloAdmiteUnaAceptacionYCierraElResto()
    {
        var escenario = await SembrarEscenarioAsync();
        var segundoMiembroId = await CrearUsuarioAsync("Miembro fijo");
        var segundoCandidatoId = await CrearUsuarioAsync("Candidata B");
        var tercerCandidatoId = await CrearUsuarioAsync("Candidato C");

        int equipoId;
        int solicitudA;
        int solicitudB;
        int solicitudC;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var equipo = new Equipo
            {
                HackatonId = escenario.HackatonId,
                Nombre = "Equipo última plaza",
                CapacidadMaxima = 3
            };
            db.Equipos.Add(equipo);
            await db.SaveChangesAsync();
            equipoId = equipo.Id;

            db.MiembrosEquipo.AddRange(
                new MiembroEquipo
                {
                    EquipoId = equipoId,
                    HackatonId = escenario.HackatonId,
                    UsuarioId = escenario.CapitanId,
                    Rol = RolMiembroEquipo.Capitan
                },
                new MiembroEquipo
                {
                    EquipoId = equipoId,
                    HackatonId = escenario.HackatonId,
                    UsuarioId = segundoMiembroId
                });

            var a = new SolicitudEquipo { EquipoId = equipoId, UsuarioId = escenario.ParticipanteId };
            var b = new SolicitudEquipo { EquipoId = equipoId, UsuarioId = segundoCandidatoId };
            var c = new SolicitudEquipo { EquipoId = equipoId, UsuarioId = tercerCandidatoId };
            db.SolicitudesEquipo.AddRange(a, b, c);
            await db.SaveChangesAsync();
            solicitudA = a.Id;
            solicitudB = b.Id;
            solicitudC = c.Id;
        }

        var barrera = new BarreraDeTransacciones();
        await using var aplicacion = CrearAplicacion(barrera);
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);

        // Dos aceptaciones simultáneas sobre la última plaza compiten por el bloqueo del equipo.
        var respuestas = await Task.WhenAll(
            capitan.PostAsync(RutaSolicitud(escenario.HackatonId, equipoId, solicitudA, "aceptar"), null),
            capitan.PostAsync(RutaSolicitud(escenario.HackatonId, equipoId, solicitudB, "aceptar"), null));
        using (respuestas[0])
        using (respuestas[1])
        {
            Assert.Equal(2, barrera.ConexionesDistintas);
            Assert.Equal(1, respuestas.Count(respuesta => respuesta.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, respuestas.Count(respuesta => respuesta.StatusCode == HttpStatusCode.Conflict));
        }

        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.Equal(EstadoEquipo.Completo, (await db.Equipos.SingleAsync(e => e.Id == equipoId)).Estado);
            Assert.Equal(3, await db.MiembrosEquipo.CountAsync(
                m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo));

            var estados = await db.SolicitudesEquipo.Where(s => s.EquipoId == equipoId)
                .ToDictionaryAsync(s => s.Id, s => s.Estado);
            Assert.Equal(1, estados.Values.Count(estado => estado == EstadoSolicitudEquipo.Aceptada));
            Assert.Equal(2, estados.Values.Count(estado => estado == EstadoSolicitudEquipo.Cerrada));

            var avisos = await db.AvisosEquipo.ToListAsync();
            Assert.Equal(2, avisos.Count);
            foreach (var cerrada in new[] { solicitudA, solicitudB, solicitudC }
                .Where(id => estados[id] == EstadoSolicitudEquipo.Cerrada))
            {
                Assert.Single(avisos, aviso => aviso.SolicitudId == cerrada);
            }
        }

        // Repetir las aceptaciones devuelve el estado ya confirmado sin duplicar avisos ni plazas.
        using var repetidaA = await capitan.PostAsync(
            RutaSolicitud(escenario.HackatonId, equipoId, solicitudA, "aceptar"), null);
        using var repetidaB = await capitan.PostAsync(
            RutaSolicitud(escenario.HackatonId, equipoId, solicitudB, "aceptar"), null);
        Assert.Equal(HttpStatusCode.Conflict, repetidaA.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, repetidaB.StatusCode);

        // Un equipo completo no admite nuevas solicitudes.
        using var aspirante = await ClienteConSesionAsync(aplicacion, tercerCandidatoId);
        using var nueva = await aspirante.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId}/solicitudes", null);
        Assert.Equal(HttpStatusCode.Conflict, nueva.StatusCode);

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(3, await lectura.MiembrosEquipo.CountAsync(
            m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo));
        Assert.Equal(2, await lectura.AvisosEquipo.CountAsync());
    }

    [Fact]
    public async Task FalloAntesDelCommitRevierteLaUltimaPlazaYSusAvisos()
    {
        var escenario = await SembrarEscenarioAsync();
        var segundoCandidatoId = await CrearUsuarioAsync("Candidata revertida");
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 2);
        var solicitudGanadora = await SembrarSolicitudAsync(equipoId, escenario.ParticipanteId);
        await SembrarSolicitudAsync(equipoId, segundoCandidatoId);

        var fallo = new FallarAntesDelCommit();
        await using var aplicacion = CrearAplicacion(fallo);
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);

        using var respuesta = await capitan.PostAsync(
            RutaSolicitud(escenario.HackatonId, equipoId, solicitudGanadora, "aceptar"), null);
        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.Equal(1, fallo.Intentos);

        // La transacción revertida deja equipo, membresías, solicitudes y avisos como estaban.
        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(EstadoEquipo.Abierto, (await db.Equipos.SingleAsync(e => e.Id == equipoId)).Estado);
        Assert.Equal(1, await db.MiembrosEquipo.CountAsync(
            m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo));
        Assert.All(await db.SolicitudesEquipo.Where(s => s.EquipoId == equipoId).ToListAsync(),
            solicitud => Assert.Equal(EstadoSolicitudEquipo.Pendiente, solicitud.Estado));
        Assert.False(await db.AvisosEquipo.AnyAsync());
    }

    [Fact]
    public async Task AceptarLaUltimaPlazaNotificaAceptacionYCierresPorSignalR()
    {
        var escenario = await SembrarEscenarioAsync();
        var segundoCandidatoId = await CrearUsuarioAsync("Candidata notificada");
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 2);
        var solicitudGanadora = await SembrarSolicitudAsync(equipoId, escenario.ParticipanteId);
        var solicitudCerrada = await SembrarSolicitudAsync(equipoId, segundoCandidatoId);

        await using var aplicacion = CrearAplicacion();
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var ganador = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);
        using var descartado = await ClienteConSesionAsync(aplicacion, segundoCandidatoId);
        await using var ganadorSignalR = await EscuchaHackatones.ConectarAsync(ganador);
        await using var descartadoSignalR = await EscuchaHackatones.ConectarAsync(descartado);

        using var respuesta = await capitan.PostAsync(
            RutaSolicitud(escenario.HackatonId, equipoId, solicitudGanadora, "aceptar"), null);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        Assert.Equal(
            new EscuchaHackatones.AceptacionRecibida(solicitudGanadora, equipoId),
            await SiguienteAsync(ganadorSignalR.Aceptaciones));
        var aviso = await SiguienteAsync(descartadoSignalR.Cierres);
        Assert.Equal(solicitudCerrada, aviso.SolicitudId);
        Assert.Equal(equipoId, aviso.EquipoId);
        Assert.Equal(segundoCandidatoId, aviso.DestinatarioId);
        Assert.NotEqual(default, aviso.CreadoEn);
    }

    [Fact]
    public async Task AbandonarUnEquipoCompletoLiberaUnaPlazaYLoReabre()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 2);
        await using (var db = baseTemporal.AbrirContexto())
        {
            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipoId,
                HackatonId = escenario.HackatonId,
                UsuarioId = escenario.ParticipanteId,
                Rol = RolMiembroEquipo.Miembro
            });
            (await db.Equipos.SingleAsync(e => e.Id == equipoId)).Estado = EstadoEquipo.Completo;
            db.EquipoHabilidades.Add(new EquipoHabilidad { EquipoId = equipoId, Habilidad = "Backend" });
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var miembro = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);
        using var respuesta = await miembro.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId}/baja", null);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.Equal(EstadoEquipo.Abierto, (await db.Equipos.SingleAsync(e => e.Id == equipoId)).Estado);
            Assert.Equal(1, await db.MiembrosEquipo.CountAsync(
                m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo));
            // El historial se conserva: la membresía pasa a Baja en lugar de borrarse.
            Assert.Equal(2, await db.MiembrosEquipo.CountAsync(m => m.EquipoId == equipoId));
            Assert.Equal(EstadoMiembroEquipo.Baja, (await db.MiembrosEquipo.SingleAsync(
                m => m.EquipoId == equipoId && m.UsuarioId == escenario.ParticipanteId)).Estado);
        }

        // El equipo reabierto reaparece en los filtros con una plaza libre.
        using var observador = await ClienteConSesionAsync(aplicacion, escenario.AspiranteId);
        var abiertos = await observador.GetFromJsonAsync<EquipoLeido[]>(
            $"/api/hackatones/{escenario.HackatonId}/equipos?habilidad=Backend");
        var visto = Assert.Single(abiertos!);
        Assert.Equal(equipoId, visto.Id);
        Assert.Equal(1, visto.PlazasLibres);
    }

    [Fact]
    public async Task ElCapitanQueAbandonaTransfiereElRolAlMiembroMasAntiguo()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 3);
        await using (var db = baseTemporal.AbrirContexto())
        {
            db.MiembrosEquipo.AddRange(
                new MiembroEquipo
                {
                    EquipoId = equipoId,
                    HackatonId = escenario.HackatonId,
                    UsuarioId = escenario.ParticipanteId,
                    Rol = RolMiembroEquipo.Miembro,
                    FechaAlta = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)
                },
                new MiembroEquipo
                {
                    EquipoId = equipoId,
                    HackatonId = escenario.HackatonId,
                    UsuarioId = escenario.AspiranteId,
                    Rol = RolMiembroEquipo.Miembro,
                    FechaAlta = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero)
                });
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var respuesta = await capitan.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId}/baja", null);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(EstadoMiembroEquipo.Baja, (await lectura.MiembrosEquipo.SingleAsync(
            m => m.EquipoId == equipoId && m.UsuarioId == escenario.CapitanId)).Estado);
        // El miembro activo más antiguo asume la capitanía.
        Assert.Equal(RolMiembroEquipo.Capitan, (await lectura.MiembrosEquipo.SingleAsync(
            m => m.EquipoId == equipoId && m.UsuarioId == escenario.ParticipanteId)).Rol);
        Assert.Equal(RolMiembroEquipo.Miembro, (await lectura.MiembrosEquipo.SingleAsync(
            m => m.EquipoId == equipoId && m.UsuarioId == escenario.AspiranteId)).Rol);
    }

    [Fact]
    public async Task ElEquipoSeDisuelveCuandoAbandonaSuUltimoIntegrante()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 2);

        await using var aplicacion = CrearAplicacion();
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var respuesta = await capitan.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId}/baja", null);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(EstadoEquipo.Disuelto, (await lectura.Equipos.SingleAsync(e => e.Id == equipoId)).Estado);
        Assert.Equal(0, await lectura.MiembrosEquipo.CountAsync(
            m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo));
    }

    [Fact]
    public async Task PublicarResultadosCierraElHackatonYBloqueaCambios()
    {
        var escenario = await SembrarEscenarioAsync();
        var candidatoId = await CrearUsuarioAsync("Candidato reservado");
        var companeraId = await CrearUsuarioAsync("Compañera del segundo equipo");
        var equipoA = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 3);
        var equipoB = await SembrarEquipoAsync(escenario.HackatonId, escenario.ParticipanteId, capacidad: 2);
        int solicitudPendiente;
        await using (var db = baseTemporal.AbrirContexto())
        {
            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipoA,
                HackatonId = escenario.HackatonId,
                UsuarioId = escenario.AspiranteId
            });
            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipoB,
                HackatonId = escenario.HackatonId,
                UsuarioId = companeraId
            });
            var solicitud = new SolicitudEquipo { EquipoId = equipoA, UsuarioId = candidatoId };
            db.SolicitudesEquipo.Add(solicitud);
            await db.SaveChangesAsync();
            solicitudPendiente = solicitud.Id;
        }

        await using var aplicacion = CrearAplicacion();
        using var organizador = await ClienteConSesionAsync(aplicacion, escenario.OrganizadorId);
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);

        // Solo el organizador publica resultados.
        using var prohibido = await capitan.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/resultados",
            new { Resultados = new[] { new { EquipoId = equipoA, Posicion = 1 } } });
        Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);

        using var publicacion = await organizador.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/resultados",
            new
            {
                Resultados = new[]
                {
                    new { EquipoId = equipoA, Posicion = 1, Puntuacion = 95.5m, Mencion = (string?)"Primer puesto" },
                    new { EquipoId = equipoB, Posicion = 2, Puntuacion = 80m, Mencion = (string?)null }
                }
            });
        Assert.Equal(HttpStatusCode.OK, publicacion.StatusCode);
        var tabla = Assert.IsType<ResultadoLeido[]>(await publicacion.Content.ReadFromJsonAsync<ResultadoLeido[]>());
        Assert.Equal(new[] { 1, 2 }, tabla.Select(fila => fila.Posicion));
        Assert.Equal(new[] { equipoA, equipoB }, tabla.Select(fila => fila.EquipoId));
        Assert.Equal(2, tabla[0].Integrantes.Length);
        Assert.Contains(tabla[0].Integrantes, integrante =>
            integrante.UsuarioId == escenario.CapitanId && integrante.Rol == nameof(RolMiembroEquipo.Capitan));
        Assert.Contains(tabla[0].Integrantes, integrante => integrante.UsuarioId == escenario.AspiranteId);

        // Cualquier usuario con acceso consulta la tabla ordenada por posición.
        var consulta = await capitan.GetFromJsonAsync<ResultadoLeido[]>(
            $"/api/hackatones/{escenario.HackatonId}/resultados");
        Assert.Equal(new[] { 1, 2 }, consulta!.Select(fila => fila.Posicion));
        var detalle = await capitan.GetFromJsonAsync<DetalleHackaton>($"/api/hackatones/{escenario.HackatonId}");
        Assert.Equal(nameof(EstadoHackaton.Finalizado), detalle!.Estado);
        Assert.Equal(2, detalle.Resultados.Length);

        // Con el hackatón finalizado se bloquean creación, solicitudes, aceptaciones y bajas.
        using var creacion = await capitan.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos", new { Nombre = "Equipo tardío" });
        Assert.Equal(HttpStatusCode.Conflict, creacion.StatusCode);
        using var aspirante = await ClienteConSesionAsync(aplicacion, candidatoId);
        using var solicitudBloqueada = await aspirante.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoA}/solicitudes", null);
        Assert.Equal(HttpStatusCode.Conflict, solicitudBloqueada.StatusCode);
        using var aceptacion = await capitan.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoA}/solicitudes/{solicitudPendiente}/aceptar", null);
        Assert.Equal(HttpStatusCode.Conflict, aceptacion.StatusCode);
        using var baja = await capitan.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoA}/baja", null);
        Assert.Equal(HttpStatusCode.Conflict, baja.StatusCode);

        // Repetir la publicación no altera los resultados.
        using var rePublicacion = await organizador.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/resultados",
            new { Resultados = new[] { new { EquipoId = equipoA, Posicion = 1 } } });
        Assert.Equal(HttpStatusCode.Conflict, rePublicacion.StatusCode);
    }

    [Fact]
    public async Task ListaHackatonesYFiltraPorEventoVinculado()
    {
        var escenario = await SembrarEscenarioAsync();
        await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 4);
        int eventoAId;
        int segundoHackatonId;
        int segundoEventoId;

        await using (var db = baseTemporal.AbrirContexto())
        {
            eventoAId = await db.Hackatones
                .Where(h => h.Id == escenario.HackatonId)
                .Select(h => h.EventoId)
                .SingleAsync();

            var eventoB = new Evento
            {
                CreadorId = escenario.OrganizadorId,
                Nombre = "Segundo hackatón",
                Direccion = "Campus Tajamar, Madrid",
                FechaHora = new DateTimeOffset(2027, 4, 10, 9, 0, 0, TimeSpan.FromHours(2)),
                EsHackaton = true
            };
            db.Eventos.Add(eventoB);
            await db.SaveChangesAsync();
            segundoEventoId = eventoB.Id;

            var hackatonB = new Hackaton
            {
                EventoId = segundoEventoId,
                OrganizadorId = escenario.OrganizadorId,
                MinMiembrosEquipo = 2,
                MaxMiembrosEquipo = 4,
                FechaLimiteInscripcion = new DateTimeOffset(2027, 4, 9, 23, 59, 0, TimeSpan.FromHours(2)),
                Estado = EstadoHackaton.Abierto
            };
            db.Hackatones.Add(hackatonB);
            await db.SaveChangesAsync();
            segundoHackatonId = hackatonB.Id;
        }

        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);

        var todos = await cliente.GetFromJsonAsync<ResumenHackaton[]>("/api/hackatones");
        Assert.NotNull(todos);
        Assert.Equal(2, todos.Length);
        Assert.Equal(escenario.HackatonId, todos[0].Id);
        Assert.Equal(1, todos[0].Equipos);
        Assert.Equal(39, todos[0].PlazasLibres);
        Assert.Equal(segundoHackatonId, todos[1].Id);

        var filtrado = await cliente.GetFromJsonAsync<ResumenHackaton[]>(
            $"/api/hackatones?eventoId={eventoAId}");
        var unico = Assert.Single(filtrado!);
        Assert.Equal(escenario.HackatonId, unico.Id);
        Assert.Equal(eventoAId, unico.EventoId);

        var sinHackaton = await cliente.GetFromJsonAsync<ResumenHackaton[]>(
            $"/api/hackatones?eventoId={segundoEventoId + 999}");
        Assert.Empty(sinHackaton!);
    }

    [Fact]
    public async Task ConsultaMiParticipacionConOrganizadorEquipoYSolicitudes()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 3);
        var solicitudId = await SembrarSolicitudAsync(equipoId, escenario.ParticipanteId);

        await using var aplicacion = CrearAplicacion();
        using var organizador = await ClienteConSesionAsync(aplicacion, escenario.OrganizadorId);
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var aspirante = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);

        var vistaOrganizador = await organizador.GetFromJsonAsync<ParticipacionLeida>(
            $"/api/hackatones/{escenario.HackatonId}/mi-participacion");
        Assert.True(vistaOrganizador!.EsOrganizador);
        Assert.Null(vistaOrganizador.Equipo);
        Assert.Empty(vistaOrganizador.Solicitudes);

        var vistaCapitan = await capitan.GetFromJsonAsync<ParticipacionLeida>(
            $"/api/hackatones/{escenario.HackatonId}/mi-participacion");
        Assert.False(vistaCapitan!.EsOrganizador);
        Assert.NotNull(vistaCapitan.Equipo);
        Assert.Equal(equipoId, vistaCapitan.Equipo.EquipoId);
        Assert.True(vistaCapitan.Equipo.EsCapitan);

        var vistaAspirante = await aspirante.GetFromJsonAsync<ParticipacionLeida>(
            $"/api/hackatones/{escenario.HackatonId}/mi-participacion");
        Assert.Null(vistaAspirante!.Equipo);
        var solicitudLeida = Assert.Single(vistaAspirante.Solicitudes);
        Assert.Equal(solicitudId, solicitudLeida.Id);
        Assert.Equal(equipoId, solicitudLeida.EquipoId);

        using var inexistente = await aspirante.GetAsync(
            $"/api/hackatones/{escenario.HackatonId + 999}/mi-participacion");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    [Fact]
    public async Task SoloElCapitanListaLasSolicitudesPendientesDelEquipo()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 3);
        var solicitudId = await SembrarSolicitudAsync(equipoId, escenario.ParticipanteId);

        await using var aplicacion = CrearAplicacion();
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var tercero = await ClienteConSesionAsync(aplicacion, escenario.AspiranteId);

        using var prohibido = await tercero.GetAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId}/solicitudes");
        Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);

        using var inexistente = await capitan.GetAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId + 999}/solicitudes");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);

        var pendientes = await capitan.GetFromJsonAsync<SolicitudCandidatoLeida[]>(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId}/solicitudes");
        var unica = Assert.Single(pendientes!);
        Assert.Equal(solicitudId, unica.Id);
        Assert.Equal(escenario.ParticipanteId, unica.UsuarioId);
        Assert.Equal("Participante ficticia", unica.Nombre);
    }

    [Fact]
    public async Task CreadorConfiguraFichaDeHackatonDesdeUnEvento()
    {
        var creadorId = await CrearUsuarioAsync("Creador hackatón");
        var otroId = await CrearUsuarioAsync("Otro usuario");
        int eventoHackatonId;
        int eventoGeneralId;
        int eventoCanceladoId;

        await using (var db = baseTemporal.AbrirContexto())
        {
            var fecha = new DateTimeOffset(2027, 5, 15, 9, 0, 0, TimeSpan.FromHours(2));
            var eventoHackaton = new Evento
            {
                CreadorId = creadorId,
                Nombre = "Hackatón configurable",
                Direccion = "Campus Tajamar, Madrid",
                FechaHora = fecha,
                EsHackaton = true
            };
            var eventoGeneral = new Evento
            {
                CreadorId = creadorId,
                Nombre = "Charla general",
                Direccion = "Campus Tajamar, Madrid",
                FechaHora = fecha,
                Web = "https://example.com/charla",
                EsHackaton = false
            };
            var eventoCancelado = new Evento
            {
                CreadorId = creadorId,
                Nombre = "Hackatón cancelado",
                Direccion = "Campus Tajamar, Madrid",
                FechaHora = fecha,
                EsHackaton = true,
                Cancelado = true
            };
            db.Eventos.AddRange(eventoHackaton, eventoGeneral, eventoCancelado);
            await db.SaveChangesAsync();
            eventoHackatonId = eventoHackaton.Id;
            eventoGeneralId = eventoGeneral.Id;
            eventoCanceladoId = eventoCancelado.Id;
        }

        await using var aplicacion = CrearAplicacion();
        using var creador = await ClienteConSesionAsync(aplicacion, creadorId);
        using var otro = await ClienteConSesionAsync(aplicacion, otroId);

        var cuerpo = new
        {
            Descripcion = "Reto de desarrollo web",
            MinMiembrosEquipo = 2,
            MaxMiembrosEquipo = 4,
            AforoTotalParticipantes = 24,
            FechaLimiteInscripcion = new DateTimeOffset(2027, 5, 14, 23, 59, 0, TimeSpan.FromHours(2))
        };

        using var prohibido = await otro.PostAsJsonAsync($"/api/eventos/{eventoHackatonId}/hackaton", cuerpo);
        Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);

        using var noHackaton = await creador.PostAsJsonAsync($"/api/eventos/{eventoGeneralId}/hackaton", cuerpo);
        Assert.Equal(HttpStatusCode.BadRequest, noHackaton.StatusCode);

        using var cancelado = await creador.PostAsJsonAsync($"/api/eventos/{eventoCanceladoId}/hackaton", cuerpo);
        Assert.Equal(HttpStatusCode.Conflict, cancelado.StatusCode);

        using var creado = await creador.PostAsJsonAsync($"/api/eventos/{eventoHackatonId}/hackaton", cuerpo);
        Assert.Equal(HttpStatusCode.Created, creado.StatusCode);
        var detalle = await creado.Content.ReadFromJsonAsync<DetalleHackaton>();
        Assert.NotNull(detalle);
        Assert.Equal("Abierto", detalle.Estado);
        Assert.Equal(24, detalle.AforoTotalParticipantes);
        Assert.Equal("Hackatón configurable", detalle.Ficha.Nombre);

        using var duplicado = await creador.PostAsJsonAsync($"/api/eventos/{eventoHackatonId}/hackaton", cuerpo);
        Assert.Equal(HttpStatusCode.Conflict, duplicado.StatusCode);
    }

    [Fact]
    public async Task RechazaAbandonarEquipoSiElEventoVinculadoEstaFinalizadoOCancelado()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 3);
        await using (var db = baseTemporal.AbrirContexto())
        {
            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipoId,
                HackatonId = escenario.HackatonId,
                UsuarioId = escenario.ParticipanteId
            });
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var participante = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);

        await MarcarEventoAsync(escenario.HackatonId, finalizado: true);
        using var finalizado = await participante.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId}/baja", null);
        Assert.Equal(HttpStatusCode.Conflict, finalizado.StatusCode);

        await MarcarEventoAsync(escenario.HackatonId, cancelado: true);
        using var cancelado = await participante.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoId}/baja", null);
        Assert.Equal(HttpStatusCode.Conflict, cancelado.StatusCode);
    }

    private static string RutaSolicitud(int hackatonId, int equipoId, int solicitudId, string accion) =>
        $"/api/hackatones/{hackatonId}/equipos/{equipoId}/solicitudes/{solicitudId}/{accion}";

    private static Task<T> SiguienteAsync<T>(Channel<T> bandeja) =>
        bandeja.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

    [Fact]
    public async Task RechazaPublicarUnEquipoQueNoLlegaAlMinimoDeMiembros()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId);
        await using var aplicacion = CrearAplicacion();
        using var organizador = await ClienteConSesionAsync(aplicacion, escenario.OrganizadorId);

        using var publicacion = await organizador.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/resultados",
            new { Resultados = new[] { new { EquipoId = equipoId, Posicion = 1 } } });

        Assert.Equal(HttpStatusCode.BadRequest, publicacion.StatusCode);
        await using var db = baseTemporal.AbrirContexto();
        Assert.Empty(await db.ResultadosHackaton.ToListAsync());
        Assert.Equal(EstadoHackaton.Abierto,
            (await db.Hackatones.SingleAsync(h => h.Id == escenario.HackatonId)).Estado);
    }

    [Fact]
    public async Task AceptarSolicitudEnEquipoConPlazasLibresCierraLasOtrasPendientesDelCandidato()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoA = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 4);
        var equipoB = await SembrarEquipoAsync(escenario.HackatonId, escenario.AspiranteId, capacidad: 4);
        var solicitudA = await SembrarSolicitudAsync(equipoA, escenario.ParticipanteId);
        var solicitudB = await SembrarSolicitudAsync(equipoB, escenario.ParticipanteId);

        await using var aplicacion = CrearAplicacion();
        using var capitanA = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var capitanB = await ClienteConSesionAsync(aplicacion, escenario.AspiranteId);

        using var aceptacion = await capitanA.PostAsync(
            RutaSolicitud(escenario.HackatonId, equipoA, solicitudA, "aceptar"), null);
        Assert.Equal(HttpStatusCode.OK, aceptacion.StatusCode);

        // El equipo A sigue abierto (2/4), pero la solicitud pendiente en el equipo B se cerró (D-03).
        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.Equal(EstadoEquipo.Abierto, (await db.Equipos.SingleAsync(e => e.Id == equipoA)).Estado);
            Assert.Equal(EstadoSolicitudEquipo.Cerrada, (await db.SolicitudesEquipo.SingleAsync(s => s.Id == solicitudB)).Estado);
            Assert.Single(await db.AvisosEquipo.Where(a => a.SolicitudId == solicitudB).ToListAsync());
        }

        Assert.Empty((await capitanB.GetFromJsonAsync<SolicitudCandidatoLeida[]>(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipoB}/solicitudes"))!);
    }

    [Fact]
    public async Task EstadoHackatonTransicionaAEnCursoYFinalizadoSegunPlazoYFecha()
    {
        var escenario = await SembrarEscenarioAsync();
        await using (var db = baseTemporal.AbrirContexto())
        {
            var hackaton = await db.Hackatones.SingleAsync(h => h.Id == escenario.HackatonId);
            hackaton.FechaLimiteInscripcion = DateTimeOffset.UtcNow.AddHours(-1);
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);

        var detalleEnCurso = await cliente.GetFromJsonAsync<DetalleHackaton>($"/api/hackatones/{escenario.HackatonId}");
        Assert.Equal(nameof(EstadoHackaton.EnCurso), detalleEnCurso!.Estado);
        var resumenEnCurso = Assert.Single((await cliente.GetFromJsonAsync<ResumenHackaton[]>("/api/hackatones"))!);
        Assert.Equal(nameof(EstadoHackaton.EnCurso), resumenEnCurso.Estado);

        await using (var db = baseTemporal.AbrirContexto())
        {
            var hackaton = await db.Hackatones.SingleAsync(h => h.Id == escenario.HackatonId);
            var evento = await db.Eventos.SingleAsync(e => e.Id == hackaton.EventoId);
            evento.FechaHora = DateTimeOffset.UtcNow.AddDays(-2);
            await db.SaveChangesAsync();
        }

        var detalleFinalizado = await cliente.GetFromJsonAsync<DetalleHackaton>($"/api/hackatones/{escenario.HackatonId}");
        Assert.Equal(nameof(EstadoHackaton.Finalizado), detalleFinalizado!.Estado);
    }

    [Fact]
    public async Task ChatInternoDeEquipoFuncionaParaMiembrosYSeCierraAlFinalizar()
    {
        var escenario = await SembrarEscenarioAsync();
        await using var aplicacion = CrearAplicacion();
        using var organizador = await ClienteConSesionAsync(aplicacion, escenario.OrganizadorId);
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var miembro = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);
        using var ajeno = await ClienteConSesionAsync(aplicacion, escenario.AspiranteId);

        using var crearEquipo = await capitan.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos",
            new { Nombre = "Equipo Chat", CapacidadMaxima = 3 });
        Assert.Equal(HttpStatusCode.Created, crearEquipo.StatusCode);
        var equipo = await crearEquipo.Content.ReadFromJsonAsync<EquipoCreado>();

        var participacionCapitan = await capitan.GetFromJsonAsync<ParticipacionLeida>(
            $"/api/hackatones/{escenario.HackatonId}/mi-participacion");
        Assert.NotNull(participacionCapitan?.Equipo?.ConversacionId);
        var conversacionId = participacionCapitan!.Equipo!.ConversacionId!.Value;

        // Un usuario fuera del equipo no puede leer ni enviar en el chat del equipo.
        Assert.Equal(HttpStatusCode.NotFound, (await ajeno.GetAsync($"/api/conversaciones/{conversacionId}")).StatusCode);

        // El nuevo miembro entra por solicitud aceptada y accede al chat interno.
        using var solicitud = await miembro.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/equipos/{equipo!.Id}/solicitudes", null);
        Assert.Equal(HttpStatusCode.Created, solicitud.StatusCode);
        var creada = await solicitud.Content.ReadFromJsonAsync<SolicitudLeidaMin>();
        using var aceptar = await capitan.PostAsync(
            RutaSolicitud(escenario.HackatonId, equipo.Id, creada!.Id, "aceptar"), null);
        Assert.Equal(HttpStatusCode.OK, aceptar.StatusCode);

        var participacionMiembro = await miembro.GetFromJsonAsync<ParticipacionLeida>(
            $"/api/hackatones/{escenario.HackatonId}/mi-participacion");
        Assert.Equal(conversacionId, participacionMiembro?.Equipo?.ConversacionId);

        using var envioCapitan = await capitan.PostAsJsonAsync(
            $"/api/conversaciones/{conversacionId}/mensajes", new { Texto = "Hola equipo" });
        using var envioMiembro = await miembro.PostAsJsonAsync(
            $"/api/conversaciones/{conversacionId}/mensajes", new { Texto = "Listo para empezar" });
        Assert.Equal(HttpStatusCode.Created, envioCapitan.StatusCode);
        Assert.Equal(HttpStatusCode.Created, envioMiembro.StatusCode);

        var chat = await miembro.GetFromJsonAsync<ChatEquipoLeido>($"/api/conversaciones/{conversacionId}");
        Assert.NotNull(chat);
        Assert.False(chat!.EscrituraCerrada);
        Assert.Equal(new[] { "Hola equipo", "Listo para empezar" }, chat.Mensajes.Select(m => m.Texto));

        // Al publicar resultados el chat queda en modo solo lectura.
        using var publicar = await organizador.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/resultados",
            new { Resultados = new[] { new { EquipoId = equipo.Id, Posicion = 1 } } });
        Assert.Equal(HttpStatusCode.OK, publicar.StatusCode);

        var chatCerrado = await capitan.GetFromJsonAsync<ChatEquipoLeido>($"/api/conversaciones/{conversacionId}");
        Assert.True(chatCerrado!.EscrituraCerrada);
        using var intentoTardio = await capitan.PostAsJsonAsync(
            $"/api/conversaciones/{conversacionId}/mensajes", new { Texto = "Mensaje tardío" });
        Assert.Equal(HttpStatusCode.Conflict, intentoTardio.StatusCode);
    }

    [Fact]
    public async Task OrganizadorEditaFichaYReglasDelHackatonRespetandoPermisosYLimites()
    {
        var escenario = await SembrarEscenarioAsync();
        await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 4);

        using var aplicacion = CrearAplicacion();
        using var organizador = await ClienteConSesionAsync(aplicacion, escenario.OrganizadorId);
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);

        // Solo el organizador puede editar la ficha del hackatón.
        using var prohibido = await capitan.PutAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}",
            new { Descripcion = "Intento ajeno" });
        Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);

        // Fecha límite posterior al evento -> 400.
        using var fechaInvalida = await organizador.PutAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}",
            new
            {
                Descripcion = "Actualizada",
                MinMiembrosEquipo = 2,
                MaxMiembrosEquipo = 5,
                AforoTotalParticipantes = 40,
                FechaLimiteInscripcion = new DateTimeOffset(2027, 3, 7, 10, 0, 0, TimeSpan.FromHours(1))
            });
        Assert.Equal(HttpStatusCode.BadRequest, fechaInvalida.StatusCode);

        // Máximo por debajo de la capacidad de un equipo ya existente (4) -> 409.
        using var conflictoCapacidad = await organizador.PutAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}",
            new
            {
                Descripcion = "Actualizada",
                MinMiembrosEquipo = 2,
                MaxMiembrosEquipo = 3,
                AforoTotalParticipantes = 40,
                FechaLimiteInscripcion = new DateTimeOffset(2027, 3, 5, 20, 0, 0, TimeSpan.FromHours(1))
            });
        Assert.Equal(HttpStatusCode.Conflict, conflictoCapacidad.StatusCode);

        // Edición válida completa: reglas, descripción, resumen de resultados y galería.
        using var edicionOk = await organizador.PutAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}",
            new
            {
                Descripcion = "Edición de primavera actualizada",
                MinMiembrosEquipo = 1,
                MaxMiembrosEquipo = 6,
                AforoTotalParticipantes = 50,
                FechaLimiteInscripcion = new DateTimeOffset(2027, 3, 5, 18, 0, 0, TimeSpan.FromHours(1)),
                Resultados = "Ganadores anunciados en el salón de actos.",
                Galeria = new[]
                {
                    new { Url = "https://ejemplo.tajamar.es/hackaton/foto1.jpg", Pie = "Apertura" }
                }
            });
        Assert.Equal(HttpStatusCode.OK, edicionOk.StatusCode);

        var detalle = await capitan.GetFromJsonAsync<DetalleHackatonEdicion>(
            $"/api/hackatones/{escenario.HackatonId}");
        Assert.NotNull(detalle);
        Assert.Equal("Edición de primavera actualizada", detalle!.Descripcion);
        Assert.Equal(1, detalle.MinMiembrosEquipo);
        Assert.Equal(6, detalle.MaxMiembrosEquipo);
        Assert.Equal(50, detalle.AforoTotalParticipantes);
        Assert.Equal("Ganadores anunciados en el salón de actos.", detalle.ResumenResultados);
        Assert.Single(detalle.Galeria);
        Assert.Equal("https://ejemplo.tajamar.es/hackaton/foto1.jpg", detalle.Galeria[0].Url);

        // Tras finalizar, se bloquean cambios de reglas pero sigue editable la descripción y el resumen.
        await MarcarEventoAsync(escenario.HackatonId, finalizado: true);
        using var intentoReglasFinalizado = await organizador.PutAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}",
            new
            {
                Descripcion = "Cambio",
                MinMiembrosEquipo = 2,
                MaxMiembrosEquipo = 6,
                AforoTotalParticipantes = 50,
                FechaLimiteInscripcion = new DateTimeOffset(2027, 3, 5, 18, 0, 0, TimeSpan.FromHours(1))
            });
        Assert.Equal(HttpStatusCode.Conflict, intentoReglasFinalizado.StatusCode);

        using var edicionPostFinalizado = await organizador.PutAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}",
            new
            {
                Descripcion = "Edición de primavera — crónica final",
                Resultados = "Resumen final cerrado con menciones."
            });
        Assert.Equal(HttpStatusCode.OK, edicionPostFinalizado.StatusCode);

        var trasCierre = await capitan.GetFromJsonAsync<DetalleHackatonEdicion>(
            $"/api/hackatones/{escenario.HackatonId}");
        Assert.Equal("Edición de primavera — crónica final", trasCierre!.Descripcion);
        Assert.Equal("Resumen final cerrado con menciones.", trasCierre.ResumenResultados);
        Assert.Equal(50, trasCierre.AforoTotalParticipantes);
    }

    [Fact]
    public async Task GaleriaDeFotosPermiteSubirUrlsYArchivosValidadosYControlaBorrado()
    {
        var escenario = await SembrarEscenarioAsync();
        await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 4);

        using var aplicacion = CrearAplicacion();
        using var organizador = await ClienteConSesionAsync(aplicacion, escenario.OrganizadorId);
        using var capitan = await ClienteConSesionAsync(aplicacion, escenario.CapitanId);
        using var ajeno = await ClienteConSesionAsync(aplicacion, escenario.AspiranteId);

        // Usuario sin equipo ni rol de organizador no puede publicar en la galería.
        using var ajenoSubida = await ajeno.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/galeria",
            new { Url = "https://ejemplo.tajamar.es/ajeno.png", Pie = "No participo" });
        Assert.Equal(HttpStatusCode.Forbidden, ajenoSubida.StatusCode);

        // URL peligrosa rechazada.
        using var urlPeligrosa = await organizador.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/galeria",
            new { Url = "javascript:alert(1)", Pie = "Invalida" });
        Assert.Equal(HttpStatusCode.BadRequest, urlPeligrosa.StatusCode);

        // Organizador añade foto por URL.
        using var fotoUrl = await organizador.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/galeria",
            new { Url = "https://ejemplo.tajamar.es/escenario.jpg", Pie = "Escenario" });
        Assert.Equal(HttpStatusCode.Created, fotoUrl.StatusCode);
        var vistaUrl = await fotoUrl.Content.ReadFromJsonAsync<FotoGaleriaLeida>();
        Assert.NotNull(vistaUrl);
        Assert.Equal(escenario.OrganizadorId, vistaUrl!.AutorId);

        // Subida de SVG falsificado -> 400.
        using (var formSvg = new MultipartFormDataContent())
        {
            var contenidoSvg = new ByteArrayContent("<svg xmlns='http://www.w3.org/2000/svg'></svg>"u8.ToArray());
            contenidoSvg.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
            formSvg.Add(contenidoSvg, "archivo", "falsa.png");
            using var rechazoSvg = await capitan.PostAsync(
                $"/api/hackatones/{escenario.HackatonId}/galeria/archivo", formSvg);
            Assert.Equal(HttpStatusCode.BadRequest, rechazoSvg.StatusCode);
        }

        // Subida de PNG válido por parte de un participante activo -> 201 y descarga verificable.
        byte[] pngMinimo = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
        using var formPng = new MultipartFormDataContent();
        var contenidoPng = new ByteArrayContent(pngMinimo);
        contenidoPng.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        formPng.Add(contenidoPng, "archivo", "equipo.png");
        formPng.Add(new StringContent("Foto del equipo"), "pie");

        using var fotoArchivo = await capitan.PostAsync(
            $"/api/hackatones/{escenario.HackatonId}/galeria/archivo", formPng);
        Assert.Equal(HttpStatusCode.Created, fotoArchivo.StatusCode);
        var vistaArchivo = await fotoArchivo.Content.ReadFromJsonAsync<FotoGaleriaLeida>();
        Assert.NotNull(vistaArchivo);
        Assert.StartsWith($"/api/hackatones/{escenario.HackatonId}/galeria/{vistaArchivo!.Id}/archivo", vistaArchivo.Url);
        Assert.Equal("Foto del equipo", vistaArchivo.Pie);

        using var descarga = await ajeno.GetAsync(vistaArchivo.Url);
        Assert.Equal(HttpStatusCode.OK, descarga.StatusCode);
        Assert.Equal("image/png", descarga.Content.Headers.ContentType?.MediaType);
        Assert.Equal(pngMinimo, await descarga.Content.ReadAsByteArrayAsync());

        // Otro participante que no es autor ni organizador no puede borrarla.
        using var borradoProhibido = await ajeno.DeleteAsync(
            $"/api/hackatones/{escenario.HackatonId}/galeria/{vistaArchivo.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, borradoProhibido.StatusCode);

        // El autor borra su foto y el archivo asociado desaparece.
        using var borradoAutor = await capitan.DeleteAsync(
            $"/api/hackatones/{escenario.HackatonId}/galeria/{vistaArchivo.Id}");
        Assert.Equal(HttpStatusCode.NoContent, borradoAutor.StatusCode);
        using var descargaEliminada = await organizador.GetAsync(vistaArchivo.Url);
        Assert.Equal(HttpStatusCode.NotFound, descargaEliminada.StatusCode);

        // El organizador borra la foto restante.
        using var borradoOrg = await organizador.DeleteAsync(
            $"/api/hackatones/{escenario.HackatonId}/galeria/{vistaUrl.Id}");
        Assert.Equal(HttpStatusCode.NoContent, borradoOrg.StatusCode);

        var galeriaFinal = await organizador.GetFromJsonAsync<FotoGaleriaLeida[]>(
            $"/api/hackatones/{escenario.HackatonId}/galeria");
        Assert.Empty(galeriaFinal!);
    }

    [Fact]
    public async Task EventoCanceladoMuestraHackatonComoCanceladoYBloqueaResultados()
    {
        var escenario = await SembrarEscenarioAsync();
        var equipoId = await SembrarEquipoAsync(escenario.HackatonId, escenario.CapitanId, capacidad: 4);
        await using (var db = baseTemporal.AbrirContexto())
        {
            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipoId,
                HackatonId = escenario.HackatonId,
                UsuarioId = escenario.ParticipanteId,
                Rol = RolMiembroEquipo.Miembro
            });
            await db.SaveChangesAsync();
        }

        await MarcarEventoAsync(escenario.HackatonId, cancelado: true);

        await using var aplicacion = CrearAplicacion();
        using var organizador = await ClienteConSesionAsync(aplicacion, escenario.OrganizadorId);
        using var participante = await ClienteConSesionAsync(aplicacion, escenario.ParticipanteId);

        var resumen = Assert.Single(
            (await participante.GetFromJsonAsync<ResumenHackaton[]>("/api/hackatones"))!);
        Assert.Equal("Cancelado", resumen.Estado);
        Assert.True(resumen.Cancelado);

        var detalle = await participante.GetFromJsonAsync<DetalleHackaton>(
            $"/api/hackatones/{escenario.HackatonId}");
        Assert.Equal("Cancelado", detalle!.Estado);

        var agenda = Assert.Single(
            (await participante.GetFromJsonAsync<AgendaHackatonLeida[]>("/api/agenda/hackatones"))!);
        Assert.Equal("Cancelado", agenda.HackatonEstado);
        Assert.True(agenda.Cancelado);

        using var publicar = await organizador.PostAsJsonAsync(
            $"/api/hackatones/{escenario.HackatonId}/resultados",
            new { Resultados = new[] { new { EquipoId = equipoId, Posicion = 1 } } });
        Assert.Equal(HttpStatusCode.Conflict, publicar.StatusCode);
    }

    private async Task<int> CrearUsuarioAsync(string nombre)
    {
        await using var db = baseTemporal.AbrirContexto();
        var usuario = NuevoUsuario(nombre);
        db.UsuariosPrueba.Add(usuario);
        await db.SaveChangesAsync();
        return usuario.Id;
    }

    private async Task<int> SembrarEquipoAsync(int hackatonId, int capitanId, int capacidad = 4)
    {
        await using var db = baseTemporal.AbrirContexto();
        var equipo = new Equipo
        {
            HackatonId = hackatonId,
            Nombre = $"Equipo {Guid.NewGuid():N}",
            CapacidadMaxima = capacidad
        };
        db.Equipos.Add(equipo);
        await db.SaveChangesAsync();
        db.MiembrosEquipo.Add(new MiembroEquipo
        {
            EquipoId = equipo.Id,
            HackatonId = hackatonId,
            UsuarioId = capitanId,
            Rol = RolMiembroEquipo.Capitan
        });
        await db.SaveChangesAsync();
        return equipo.Id;
    }

    private async Task<int> SembrarSolicitudAsync(int equipoId, int usuarioId)
    {
        await using var db = baseTemporal.AbrirContexto();
        var solicitud = new SolicitudEquipo { EquipoId = equipoId, UsuarioId = usuarioId };
        db.SolicitudesEquipo.Add(solicitud);
        await db.SaveChangesAsync();
        return solicitud.Id;
    }

    // Marca el evento vinculado al hackatón como finalizado y/o cancelado para probar el bloqueo.
    private async Task MarcarEventoAsync(int hackatonId, bool finalizado = false, bool cancelado = false)
    {
        await using var db = baseTemporal.AbrirContexto();
        var hackaton = await db.Hackatones.SingleAsync(h => h.Id == hackatonId);
        var evento = await db.Eventos.SingleAsync(e => e.Id == hackaton.EventoId);
        evento.Finalizado = finalizado;
        evento.Cancelado = cancelado;
        await db.SaveChangesAsync();
    }

    private async Task<Escenario> SembrarEscenarioAsync()
    {
        await using var db = baseTemporal.AbrirContexto();
        var organizador = NuevoUsuario("Organizadora ficticia");
        var capitan = NuevoUsuario("Capitán ficticio");
        var participante = NuevoUsuario("Participante ficticia");
        var aspirante = NuevoUsuario("Aspirante ficticia");
        db.UsuariosPrueba.AddRange(organizador, capitan, participante, aspirante);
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
            AforoTotalParticipantes = 40,
            FechaLimiteInscripcion = new DateTimeOffset(2027, 3, 5, 23, 59, 0, TimeSpan.FromHours(1)),
            Estado = EstadoHackaton.Abierto
        };
        db.Hackatones.Add(hackaton);
        await db.SaveChangesAsync();

        return new Escenario(hackaton.Id, organizador.Id, capitan.Id, participante.Id, aspirante.Id);
    }

    private AplicacionPruebas CrearAplicacion(IInterceptor? interceptor = null)
    {
        var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, interceptor);
        aplicacion.UseKestrel(0);
        return aplicacion;
    }

    private static async Task<HttpClient> ClienteConSesionAsync(AplicacionPruebas aplicacion, int usuarioId)
    {
        var cliente = aplicacion.CreateClient();
        using var respuesta = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = usuarioId });
        respuesta.EnsureSuccessStatusCode();
        var sesion = await respuesta.Content.ReadFromJsonAsync<Sesion>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion!.AccessToken);
        return cliente;
    }

    private sealed class AplicacionPruebas(
        string cadenaConexion, IInterceptor? interceptor) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development").UseSetting("ConnectionStrings:Tajamar", cadenaConexion);
            if (interceptor is not null)
            {
                builder.ConfigureServices(servicios => servicios
                    .ConfigureDbContext<TajamarDbContext>(opciones => opciones.AddInterceptors(interceptor)));
            }
        }
    }

    private sealed record Escenario(
        int HackatonId, int OrganizadorId, int CapitanId, int ParticipanteId, int AspiranteId);

    private sealed record Sesion(string AccessToken);

    private sealed record FichaLeida(int Id, string Nombre, bool EsHackaton);

    private sealed record DetalleHackaton(
        string Estado, int? AforoTotalParticipantes, int? PlazasLibres, FichaLeida Ficha, EquipoLeido[] Equipos,
        ResultadoLeido[] Resultados);

    private sealed record FotoGaleriaLeida(
        int Id, int HackatonId, int AutorId, string AutorNombre, string Url, string? Pie, DateTimeOffset SubidaEn);

    private sealed record DetalleHackatonEdicion(
        string? Descripcion, int MinMiembrosEquipo, int MaxMiembrosEquipo, int? AforoTotalParticipantes,
        string Estado, string? ResumenResultados, FotoGaleriaLeida[] Galeria);

    private sealed record EquipoLeido(int Id, string Nombre, int CapacidadMaxima, int PlazasLibres, string[] Habilidades);

    private sealed record ResultadoLeido(
        int Posicion, int EquipoId, string EquipoNombre, decimal? Puntuacion, string? Mencion,
        IntegranteLeido[] Integrantes);

    private sealed record IntegranteLeido(int UsuarioId, string Nombre, string Rol);

    private sealed record EquipoCreado(
        int Id, string Nombre, string Estado, int CapacidadMaxima, int PlazasLibres, string[] Habilidades);

    private sealed record ResumenHackaton(
        int Id, int EventoId, string Nombre, string Estado, int? PlazasLibres, int Equipos, bool Cancelado = false);

    private sealed record AgendaHackatonLeida(
        int EventoId, int? HackatonId, string? HackatonEstado, bool Cancelado);

    private sealed record EquipoPropioLeido(int EquipoId, string Nombre, bool EsCapitan, int? ConversacionId);

    private sealed record SolicitudLeidaMin(int Id);

    private sealed record MensajeEquipoLeido(int Id, int AutorId, string Texto);

    private sealed record ChatEquipoLeido(int Id, int? EquipoId, bool EscrituraCerrada, MensajeEquipoLeido[] Mensajes);

    private sealed record SolicitudPropiaLeida(int Id, int EquipoId, string EquipoNombre);

    private sealed record ParticipacionLeida(
        bool EsOrganizador, EquipoPropioLeido? Equipo, SolicitudPropiaLeida[] Solicitudes);

    private sealed record SolicitudCandidatoLeida(int Id, int EquipoId, int UsuarioId, string Nombre);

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

    private sealed class EscuchaHackatones : IAsyncDisposable
    {
        private readonly HubConnection conexion;
        public Channel<AceptacionRecibida> Aceptaciones { get; } = Channel.CreateUnbounded<AceptacionRecibida>();
        public Channel<AvisoRecibido> Cierres { get; } = Channel.CreateUnbounded<AvisoRecibido>();

        private EscuchaHackatones(HttpClient cliente)
        {
            var token = cliente.DefaultRequestHeaders.Authorization?.Parameter
                ?? throw new InvalidOperationException("La sesión de prueba no devolvió un token.");
            var hubUrl = new Uri(
                cliente.BaseAddress!,
                $"/hubs/hackatones?access_token={Uri.EscapeDataString(token)}");
            conexion = new HubConnectionBuilder()
                .WithUrl(hubUrl, opciones =>
                {
                    opciones.Transports = HttpTransportType.WebSockets;
                    opciones.SkipNegotiation = true;
                })
                .Build();
            conexion.On<AceptacionRecibida>("SolicitudEquipoAceptada", confirmacion =>
            {
                Aceptaciones.Writer.TryWrite(confirmacion);
            });
            conexion.On<AvisoRecibido>("SolicitudEquipoCerrada", aviso => { Cierres.Writer.TryWrite(aviso); });
        }

        public static async Task<EscuchaHackatones> ConectarAsync(HttpClient cliente)
        {
            var escucha = new EscuchaHackatones(cliente);
            try
            {
                using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await escucha.conexion.StartAsync(limite.Token);
                return escucha;
            }
            catch
            {
                await escucha.DisposeAsync();
                throw;
            }
        }

        public ValueTask DisposeAsync() => conexion.DisposeAsync();

        public sealed record AceptacionRecibida(int SolicitudId, int EquipoId);
        public sealed record AvisoRecibido(
            int Id, int SolicitudId, int EquipoId, int DestinatarioId, DateTimeOffset CreadoEn);
    }

    private sealed class BarreraDeTransacciones : DbTransactionInterceptor
    {
        private readonly ConcurrentDictionary<Guid, byte> conexiones = new();
        private readonly TaskCompletionSource ambas = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int ConexionesDistintas => conexiones.Count;

        public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default)
        {
            conexiones.TryAdd(((SqlConnection)connection).ClientConnectionId, 0);
            if (conexiones.Count == 2)
            {
                ambas.TrySetResult();
            }

            // Las dos peticiones deben abrir su propia conexión antes de intentar bloquear el equipo.
            await ambas.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            return result;
        }
    }

    private sealed class FallarAntesDelCommit : DbTransactionInterceptor
    {
        public int Intentos { get; private set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            Intentos++;
            throw new InvalidOperationException("Fallo de prueba antes del commit");
        }
    }
}
