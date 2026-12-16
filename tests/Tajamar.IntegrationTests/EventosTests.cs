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

    [Fact]
    public async Task PublicaListaYConsultaUnEvento()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);

        using var respuesta = await cliente.PostAsJsonAsync("/api/eventos", Peticion("2027-03-10T18:00:00+01:00"));

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var creado = await respuesta.Content.ReadFromJsonAsync<Creado>();
        Assert.NotNull(creado);
        Assert.False(creado.PosibleDuplicado);
        Assert.Equal(creadorId, creado.Evento.CreadorId);

        var lista = await cliente.GetFromJsonAsync<EventoLeido[]>(
            "/api/eventos?desde=2027-03-01T00:00:00Z&hasta=2027-04-01T00:00:00Z");
        Assert.Equal(creado.Evento.Id, Assert.Single(lista!).Id);
        Assert.Empty((await cliente.GetFromJsonAsync<EventoLeido[]>("/api/eventos?desde=2027-04-01T00:00:00Z"))!);

        var detalle = await cliente.GetFromJsonAsync<EventoLeido>($"/api/eventos/{creado.Evento.Id}");
        Assert.Equal("Charla de prueba", detalle!.Nombre);
        using var inexistente = await cliente.GetAsync($"/api/eventos/{creado.Evento.Id + 1000}");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    [Fact]
    public async Task AvisaDeDuplicadoSegunElDiaDeMadridYPermitePublicar()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);

        Assert.False(await PublicarAsync(cliente, "2027-01-15T10:00:00+01:00"));
        // 22:30 UTC sigue siendo día 15 en Madrid; 23:30 UTC ya es día 16.
        Assert.True(await PublicarAsync(cliente, "2027-01-15T22:30:00Z"));
        Assert.False(await PublicarAsync(cliente, "2027-01-15T23:30:00Z"));

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(3, await db.Eventos.CountAsync());
    }

    [Fact]
    public async Task RechazaDatosInvalidosSinGuardarEventos()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);
        var valida = Peticion("2027-03-10T18:00:00+01:00");
        var invalidas = new[]
        {
            valida with { Nombre = "  " },
            valida with { Direccion = new string('x', 301) },
            valida with { FechaHora = null },
            valida with { Web = null },
            valida with { Web = "javascript:alert(1)" },
            valida with { Latitud = 40.4m }
        };

        foreach (var invalida in invalidas)
        {
            using var respuesta = await cliente.PostAsJsonAsync("/api/eventos", invalida);
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }

        await using var db = baseTemporal.AbrirContexto();
        Assert.Empty(await db.Eventos.ToListAsync());
    }

    [Fact]
    public async Task ExigeSesion()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();

        using var respuesta = await cliente.GetAsync("/api/eventos");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task AsistirDosVecesCuentaUnaYPermiteBorrarse()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);
        var eventoId = await CrearEventoAsync(cancelado: false);
        var ruta = $"/api/eventos/{eventoId}/asistencia";

        for (var intento = 0; intento < 2; intento++)
        {
            using var alta = await cliente.PutAsync(ruta, content: null);
            Assert.Equal(HttpStatusCode.OK, alta.StatusCode);
            Assert.Equal(new Resumen(1, true), await alta.Content.ReadFromJsonAsync<Resumen>());
        }

        Assert.Equal(new Resumen(1, true), await cliente.GetFromJsonAsync<Resumen>($"/api/eventos/{eventoId}"));
        var lista = await cliente.GetFromJsonAsync<Resumen[]>("/api/eventos");
        Assert.Equal(new Resumen(1, true), Assert.Single(lista!));

        using var baja = await cliente.DeleteAsync(ruta);
        Assert.Equal(new Resumen(0, false), await baja.Content.ReadFromJsonAsync<Resumen>());
    }

    [Fact]
    public async Task CadaUsuarioCuentaUnaVezAunqueEnvieALaVez()
    {
        int otroId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var otro = new UsuarioPrueba { Nombre = "Otra asistente", Activo = true };
            db.UsuariosPrueba.Add(otro);
            await db.SaveChangesAsync();
            otroId = otro.Id;
        }

        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);
        using var otroCliente = await ClienteConSesionAsync(aplicacion, otroId);
        var eventoId = await CrearEventoAsync(cancelado: false);
        var ruta = $"/api/eventos/{eventoId}/asistencia";

        var envios = await Task.WhenAll(
            cliente.PutAsync(ruta, null), cliente.PutAsync(ruta, null), otroCliente.PutAsync(ruta, null));

        Assert.All(envios, respuesta => Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode));
        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(2, await lectura.Asistencias.CountAsync());
    }

    [Fact]
    public async Task NoPermiteAsistirAUnEventoCanceladoOInexistente()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);
        var eventoId = await CrearEventoAsync(cancelado: true);

        using var cancelado = await cliente.PutAsync($"/api/eventos/{eventoId}/asistencia", null);
        using var inexistente = await cliente.PutAsync($"/api/eventos/{eventoId + 1000}/asistencia", null);

        Assert.Equal(HttpStatusCode.Conflict, cancelado.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        await using var db = baseTemporal.AbrirContexto();
        Assert.Empty(await db.Asistencias.ToListAsync());
    }

    [Fact]
    public async Task UnEventoDeUnDiaAnteriorEstaFinalizadoYNoAdmiteAsistencia()
    {
        int pasadoId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var pasado = Nuevo(true, null, DateTimeOffset.UtcNow.AddDays(-2));
            db.Eventos.Add(pasado);
            await db.SaveChangesAsync();
            pasadoId = pasado.Id;
        }

        var futuroId = await CrearEventoAsync(cancelado: false);
        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);

        Assert.True((await cliente.GetFromJsonAsync<Estado>($"/api/eventos/{pasadoId}"))!.Finalizado);
        Assert.False((await cliente.GetFromJsonAsync<Estado>($"/api/eventos/{futuroId}"))!.Finalizado);
        using var alta = await cliente.PutAsync($"/api/eventos/{pasadoId}/asistencia", null);
        Assert.Equal(HttpStatusCode.Conflict, alta.StatusCode);
    }

    [Fact]
    public async Task AvisaALosAsistentesAlCambiarLaHoraYAlCancelar()
    {
        int asistenteId;
        int conductorId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var asistente = new UsuarioPrueba { Nombre = "Asistente", Activo = true };
            db.UsuariosPrueba.Add(asistente);
            await db.SaveChangesAsync();
            asistenteId = asistente.Id;
            var conductor = new UsuarioPrueba { Nombre = "Conductor", Activo = true };
            db.UsuariosPrueba.Add(conductor);
            await db.SaveChangesAsync();
            conductorId = conductor.Id;
        }

        await using var aplicacion = CrearAplicacion();
        using var creadora = await ClienteConSesionAsync(aplicacion);
        using var conductorCliente = await ClienteConSesionAsync(aplicacion, conductorId);
        using var asistenteCliente = await ClienteConSesionAsync(aplicacion, asistenteId);
        var eventoId = await CrearEventoAsync(cancelado: false);
        var ruta = $"/api/eventos/{eventoId}";
        (await creadora.PutAsync($"{ruta}/asistencia", null)).EnsureSuccessStatusCode();
        (await asistenteCliente.PutAsync($"{ruta}/asistencia", null)).EnsureSuccessStatusCode();
        await using (var db = baseTemporal.AbrirContexto())
        {
            db.Trayectos.Add(new Trayecto
            {
                ConductorId = conductorId,
                Capacidad = 3,
                Salida = DateTimeOffset.UtcNow.AddDays(1),
                Publicado = true,
                EventoId = eventoId
            });
            await db.SaveChangesAsync();
        }

        var cambios = Peticion("2027-05-20T19:00:00+02:00");
        (await creadora.PutAsJsonAsync(ruta, cambios)).EnsureSuccessStatusCode();
        // Cambiar solo el nombre no avisa.
        (await creadora.PutAsJsonAsync(ruta, cambios with { Nombre = "Otro nombre" })).EnsureSuccessStatusCode();
        (await creadora.PostAsync($"{ruta}/cancelar", null)).EnsureSuccessStatusCode();

        var avisos = await asistenteCliente.GetFromJsonAsync<Aviso[]>("/api/eventos/avisos");
        Assert.Equal(new[] { "Cancelacion", "CambioHora" }, avisos!.Select(a => a.Tipo));
        Assert.Empty((await creadora.GetFromJsonAsync<Aviso[]>("/api/eventos/avisos"))!);
        // El conductor no asiste, pero lleva gente a ese evento.
        var delConductor = await conductorCliente.GetFromJsonAsync<Aviso[]>("/api/eventos/avisos");
        Assert.Equal(new[] { "Cancelacion", "CambioHora" }, delConductor!.Select(a => a.Tipo));
    }

    [Fact]
    public async Task LaCreadoraEditaYCancelaSuEvento()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);
        var eventoId = await CrearEventoAsync(cancelado: false);
        var ruta = $"/api/eventos/{eventoId}";
        var cambios = Peticion("2027-05-20T19:00:00+02:00") with { Nombre = "Nombre nuevo" };

        using var edicion = await cliente.PutAsJsonAsync(ruta, cambios);
        Assert.Equal(HttpStatusCode.OK, edicion.StatusCode);
        // Editarse a sí mismo no cuenta como duplicado.
        Assert.False((await edicion.Content.ReadFromJsonAsync<Creado>())!.PosibleDuplicado);

        using var cancelacion = await cliente.PostAsync($"{ruta}/cancelar", null);
        Assert.Equal(HttpStatusCode.NoContent, cancelacion.StatusCode);
        using var repetida = await cliente.PostAsync($"{ruta}/cancelar", null);
        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);
        using var tarde = await cliente.PutAsJsonAsync(ruta, cambios);
        Assert.Equal(HttpStatusCode.Conflict, tarde.StatusCode);

        await using var db = baseTemporal.AbrirContexto();
        var guardado = await db.Eventos.SingleAsync();
        Assert.Equal("Nombre nuevo", guardado.Nombre);
        Assert.True(guardado.Cancelado);
    }

    [Fact]
    public async Task OtraPersonaNoPuedeEditarNiCancelar()
    {
        int otroId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var otro = new UsuarioPrueba { Nombre = "Tercera persona", Activo = true };
            db.UsuariosPrueba.Add(otro);
            await db.SaveChangesAsync();
            otroId = otro.Id;
        }

        await using var aplicacion = CrearAplicacion();
        using var tercero = await ClienteConSesionAsync(aplicacion, otroId);
        var eventoId = await CrearEventoAsync(cancelado: false);

        using var creadora = await ClienteConSesionAsync(aplicacion);
        Assert.True((await creadora.GetFromJsonAsync<Propiedad>($"/api/eventos/{eventoId}"))!.EsMio);
        Assert.False((await tercero.GetFromJsonAsync<Propiedad>($"/api/eventos/{eventoId}"))!.EsMio);

        using var edicion = await tercero.PutAsJsonAsync(
            $"/api/eventos/{eventoId}", Peticion("2027-05-20T19:00:00+02:00"));
        using var cancelacion = await tercero.PostAsync($"/api/eventos/{eventoId}/cancelar", null);
        using var inexistente = await tercero.PostAsync($"/api/eventos/{eventoId + 1000}/cancelar", null);

        Assert.Equal(HttpStatusCode.Forbidden, edicion.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, cancelacion.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        await using var lectura = baseTemporal.AbrirContexto();
        var guardado = await lectura.Eventos.SingleAsync();
        Assert.Equal("Charla de prueba", guardado.Nombre);
        Assert.False(guardado.Cancelado);
    }

    private async Task<int> CrearEventoAsync(bool cancelado)
    {
        await using var db = baseTemporal.AbrirContexto();
        var evento = Nuevo(true, null, DateTimeOffset.UtcNow.AddDays(1));
        evento.Cancelado = cancelado;
        db.Eventos.Add(evento);
        await db.SaveChangesAsync();
        return evento.Id;
    }

    private AplicacionPruebas CrearAplicacion()
    {
        var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        aplicacion.UseKestrel(0);
        return aplicacion;
    }

    [Fact]
    public async Task AgendaHackatonesReuneAsistenciasEquiposYSolicitudes()
    {
        int otroUsuarioId;
        int hackatonConAsistenciaId;
        int eventoSoloAsistenciaId;
        int eventoGeneralId;

        await using (var db = baseTemporal.AbrirContexto())
        {
            var otro = new UsuarioPrueba { Nombre = "Otro usuario", Activo = true };
            db.UsuariosPrueba.Add(otro);
            await db.SaveChangesAsync();
            otroUsuarioId = otro.Id;

            var fecha = new DateTimeOffset(2027, 6, 1, 9, 0, 0, TimeSpan.FromHours(2));
            var eventoSoloAsistencia = Nuevo(esHackaton: true, web: null, fecha: fecha);
            eventoSoloAsistencia.Nombre = "Hackatón solo asistencia";
            var eventoConEquipo = Nuevo(esHackaton: true, web: null, fecha: fecha.AddDays(5));
            eventoConEquipo.Nombre = "Hackatón con equipo";
            var eventoConSolicitud = Nuevo(esHackaton: true, web: null, fecha: fecha.AddDays(10));
            eventoConSolicitud.Nombre = "Hackatón con solicitud";
            var eventoGeneral = Nuevo(esHackaton: false, web: "https://ejemplo.test/charla", fecha: fecha.AddDays(2));
            eventoGeneral.Nombre = "Charla general";
            var eventoAjeno = Nuevo(esHackaton: true, web: null, fecha: fecha.AddDays(15));
            eventoAjeno.Nombre = "Hackatón de otro";
            db.Eventos.AddRange(eventoSoloAsistencia, eventoConEquipo, eventoConSolicitud, eventoGeneral, eventoAjeno);
            await db.SaveChangesAsync();
            eventoSoloAsistenciaId = eventoSoloAsistencia.Id;
            eventoGeneralId = eventoGeneral.Id;

            var hackConEquipo = new Hackaton
            {
                EventoId = eventoConEquipo.Id,
                OrganizadorId = otroUsuarioId,
                MinMiembrosEquipo = 2,
                MaxMiembrosEquipo = 4,
                FechaLimiteInscripcion = fecha.AddDays(4),
                Estado = EstadoHackaton.Abierto
            };
            var hackConSolicitud = new Hackaton
            {
                EventoId = eventoConSolicitud.Id,
                OrganizadorId = otroUsuarioId,
                MinMiembrosEquipo = 2,
                MaxMiembrosEquipo = 4,
                FechaLimiteInscripcion = fecha.AddDays(9),
                Estado = EstadoHackaton.Abierto
            };
            var hackAjeno = new Hackaton
            {
                EventoId = eventoAjeno.Id,
                OrganizadorId = otroUsuarioId,
                MinMiembrosEquipo = 2,
                MaxMiembrosEquipo = 4,
                FechaLimiteInscripcion = fecha.AddDays(14),
                Estado = EstadoHackaton.Abierto
            };
            db.Hackatones.AddRange(hackConEquipo, hackConSolicitud, hackAjeno);
            await db.SaveChangesAsync();
            hackatonConAsistenciaId = hackConEquipo.Id;

            var equipoPropio = new Equipo { HackatonId = hackConEquipo.Id, Nombre = "Los Titanes", CapacidadMaxima = 4 };
            var equipoSolicitado = new Equipo { HackatonId = hackConSolicitud.Id, Nombre = "Equipo Beta", CapacidadMaxima = 4 };
            var equipoAjeno = new Equipo { HackatonId = hackAjeno.Id, Nombre = "Equipo Ajeno", CapacidadMaxima = 4 };
            db.Equipos.AddRange(equipoPropio, equipoSolicitado, equipoAjeno);
            await db.SaveChangesAsync();

            db.MiembrosEquipo.AddRange(
                new MiembroEquipo
                {
                    EquipoId = equipoPropio.Id,
                    HackatonId = hackConEquipo.Id,
                    UsuarioId = creadorId,
                    Rol = RolMiembroEquipo.Capitan
                },
                new MiembroEquipo
                {
                    EquipoId = equipoAjeno.Id,
                    HackatonId = hackAjeno.Id,
                    UsuarioId = otroUsuarioId,
                    Rol = RolMiembroEquipo.Capitan
                });
            db.SolicitudesEquipo.Add(new SolicitudEquipo
            {
                EquipoId = equipoSolicitado.Id,
                UsuarioId = creadorId,
                Estado = EstadoSolicitudEquipo.Pendiente
            });
            db.Asistencias.AddRange(
                new Asistencia { EventoId = eventoSoloAsistencia.Id, UsuarioId = creadorId },
                new Asistencia { EventoId = eventoConEquipo.Id, UsuarioId = creadorId },
                new Asistencia { EventoId = eventoGeneral.Id, UsuarioId = creadorId },
                new Asistencia { EventoId = eventoAjeno.Id, UsuarioId = otroUsuarioId });
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);

        var items = await cliente.GetFromJsonAsync<HackatonAgendaLeido[]>("/api/agenda/hackatones");
        Assert.NotNull(items);
        Assert.Equal(3, items.Length);
        Assert.DoesNotContain(items, i => i.EventoId == eventoGeneralId);

        var primero = items[0];
        Assert.Equal(eventoSoloAsistenciaId, primero.EventoId);
        Assert.True(primero.Asisto);
        Assert.Null(primero.HackatonId);
        Assert.Null(primero.Equipo);

        var segundo = items[1];
        Assert.Equal(hackatonConAsistenciaId, segundo.HackatonId);
        Assert.True(segundo.Asisto);
        Assert.NotNull(segundo.Equipo);
        Assert.Equal("Los Titanes", segundo.Equipo.Nombre);
        Assert.True(segundo.Equipo.EsCapitan);

        var tercero = items[2];
        Assert.False(tercero.Asisto);
        Assert.Null(tercero.Equipo);
        var pendiente = Assert.Single(tercero.Solicitudes);
        Assert.Equal("Equipo Beta", pendiente.EquipoNombre);
    }

    [Fact]
    public async Task AgendaListaSoloLosViajesDelUsuario()
    {
        int pasajeroId, ajenoId, propioId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var pasajero = new UsuarioPrueba { Nombre = "Pasajera", Activo = true };
            var ajeno = new UsuarioPrueba { Nombre = "Ajeno", Activo = true };
            db.UsuariosPrueba.AddRange(pasajero, ajeno);
            await db.SaveChangesAsync();
            pasajeroId = pasajero.Id;
            ajenoId = ajeno.Id;

            var propio = new Trayecto
            {
                ConductorId = creadorId, Capacidad = 3, Publicado = true,
                Salida = DateTimeOffset.UtcNow.AddDays(2), OrigenZona = "Alcalá"
            };
            var otro = new Trayecto
            {
                ConductorId = ajeno.Id, Capacidad = 3, Publicado = true,
                Salida = DateTimeOffset.UtcNow.AddDays(3)
            };
            db.Trayectos.AddRange(propio, otro);
            await db.SaveChangesAsync();
            propioId = propio.Id;

            db.Solicitudes.Add(new Solicitud
            {
                TrayectoId = propio.Id, ViajeroId = pasajero.Id, Estado = EstadoSolicitud.Aceptada,
                CreadaEn = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var conductor = await ClienteConSesionAsync(aplicacion);
        using var pasajeroCliente = await ClienteConSesionAsync(aplicacion, pasajeroId);
        using var tercero = await ClienteConSesionAsync(aplicacion, ajenoId);

        var deConductor = Assert.Single((await conductor.GetFromJsonAsync<ViajeLeido[]>("/api/agenda/viajes"))!);
        Assert.Equal(propioId, deConductor.TrayectoId);
        Assert.Equal("Conductor", deConductor.Rol);
        Assert.Equal(2, deConductor.PlazasLibres);

        var dePasajero = Assert.Single((await pasajeroCliente.GetFromJsonAsync<ViajeLeido[]>("/api/agenda/viajes"))!);
        Assert.Equal(propioId, dePasajero.TrayectoId);
        Assert.Equal("Pasajero", dePasajero.Rol);
        Assert.Equal("Confirmado", dePasajero.Estado);

        var deTercero = Assert.Single((await tercero.GetFromJsonAsync<ViajeLeido[]>("/api/agenda/viajes"))!);
        Assert.NotEqual(propioId, deTercero.TrayectoId);
        Assert.Equal("Conductor", deTercero.Rol);
    }

    private async Task<HttpClient> ClienteConSesionAsync(AplicacionPruebas aplicacion, int? usuarioId = null)
    {
        var cliente = aplicacion.CreateClient();
        using var respuesta = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = usuarioId ?? creadorId });
        respuesta.EnsureSuccessStatusCode();
        var sesion = await respuesta.Content.ReadFromJsonAsync<Sesion>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion!.AccessToken);
        return cliente;
    }

    private static PeticionEvento Peticion(string fecha) => new(
        "Charla de prueba", "Dirección de prueba", DateTimeOffset.Parse(fecha, System.Globalization.CultureInfo.InvariantCulture),
        "https://ejemplo.test/charla", false, null, null);

    private static async Task<bool> PublicarAsync(HttpClient cliente, string fecha)
    {
        using var respuesta = await cliente.PostAsJsonAsync("/api/eventos", Peticion(fecha));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<Creado>())!.PosibleDuplicado;
    }

    private sealed record Sesion(string AccessToken);

    private sealed record ViajeLeido(int TrayectoId, string Rol, string? Estado, int PlazasLibres);

    private sealed record Propiedad(bool EsMio);

    private sealed record Estado(bool Finalizado);

    private sealed record Aviso(string Tipo);

    private sealed record Resumen(int Asistentes, bool Asisto);

    private sealed record PeticionEvento(
        string? Nombre, string? Direccion, DateTimeOffset? FechaHora, string? Web,
        bool EsHackaton, decimal? Latitud, decimal? Longitud);

    private sealed record EventoLeido(int Id, int CreadorId, string Nombre);

    private sealed record Creado(EventoLeido Evento, bool PosibleDuplicado);

    private sealed record EquipoAgendaLeido(int EquipoId, string Nombre, bool EsCapitan);

    private sealed record SolicitudAgendaLeido(int Id, int EquipoId, string EquipoNombre);

    private sealed record HackatonAgendaLeido(
        int EventoId, string Nombre, int? HackatonId, bool Asisto,
        EquipoAgendaLeido? Equipo, SolicitudAgendaLeido[] Solicitudes);

    private sealed class AplicacionPruebas(string cadenaConexion) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development").UseSetting("ConnectionStrings:Tajamar", cadenaConexion);
        }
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
