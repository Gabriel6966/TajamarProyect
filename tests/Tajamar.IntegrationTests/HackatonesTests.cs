using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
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

    private AplicacionPruebas CrearAplicacion()
    {
        var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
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

    private sealed class AplicacionPruebas(string cadenaConexion) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development").UseSetting("ConnectionStrings:Tajamar", cadenaConexion);
        }
    }

    private sealed record Escenario(
        int HackatonId, int OrganizadorId, int CapitanId, int ParticipanteId, int AspiranteId);

    private sealed record Sesion(string AccessToken);

    private sealed record FichaLeida(int Id, string Nombre, bool EsHackaton);

    private sealed record DetalleHackaton(
        string Estado, int? AforoTotalParticipantes, int? PlazasLibres, FichaLeida Ficha, EquipoLeido[] Equipos);

    private sealed record EquipoLeido(int Id, string Nombre, int CapacidadMaxima, int PlazasLibres, string[] Habilidades);

    private sealed record EquipoCreado(
        int Id, string Nombre, string Estado, int CapacidadMaxima, int PlazasLibres, string[] Habilidades);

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
