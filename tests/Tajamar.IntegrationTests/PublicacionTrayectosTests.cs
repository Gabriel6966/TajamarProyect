using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class PublicacionTrayectosTests : IAsyncLifetime
{
    private BaseSqlTemporal baseTemporal = null!;
    private int conductorId;
    private int viajeroAceptadoId;
    private int viajeroPendienteId;
    private int terceroId;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();

        var conductor = new UsuarioPrueba { Nombre = "Conductor de publicación", Activo = true };
        var viajeroAceptado = new UsuarioPrueba { Nombre = "Viajero aceptado", Activo = true };
        var viajeroPendiente = new UsuarioPrueba { Nombre = "Viajero pendiente", Activo = true };
        var tercero = new UsuarioPrueba { Nombre = "Tercero", Activo = true };
        db.UsuariosPrueba.AddRange(conductor, viajeroAceptado, viajeroPendiente, tercero);
        await db.SaveChangesAsync();
        conductorId = conductor.Id;
        viajeroAceptadoId = viajeroAceptado.Id;
        viajeroPendienteId = viajeroPendiente.Id;
        terceroId = tercero.Id;
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task PublicaTrayectoDeTajamarYPermiteFiltrarloSinExponerDirecciones()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        await IniciarSesionAsync(cliente, conductorId);
        var salida = DateTimeOffset.UtcNow.AddDays(2);

        using var respuesta = await cliente.PostAsJsonAsync("/api/trayectos", SolicitudValida(salida));

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var publicado = Assert.IsType<PublicacionRespuesta>(
            await respuesta.Content.ReadFromJsonAsync<PublicacionRespuesta>());
        Assert.True(publicado.Publicado);
        Assert.Equal(nameof(SentidoTrayecto.Ida), publicado.Sentido);
        Assert.Equal("Centro", publicado.OrigenZona);
        Assert.DoesNotContain("direccion", await respuesta.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
        var salidaMadrid = TimeZoneInfo.ConvertTime(salida, madrid);
        var fecha = DateOnly.FromDateTime(salidaMadrid.DateTime);
        var resultados = Assert.IsType<ResumenTrayecto[]>(
            await cliente.GetFromJsonAsync<ResumenTrayecto[]>(
                $"/api/trayectos?soloTajamar=true&sentido=Ida&fecha={fecha:O}&zona=Centro"));
        var trayecto = Assert.Single(resultados);
        Assert.Equal(publicado.Id, trayecto.Id);
        Assert.Equal(3, trayecto.PlazasLibres);
        Assert.Null(trayecto.EventoId);
        Assert.True(trayecto.AdmiteParadas);
        Assert.Equal("Centro", trayecto.OrigenZona);
        Assert.Equal(40.42m, trayecto.OrigenLatitud);
        Assert.Equal(-3.70m, trayecto.OrigenLongitud);
        Assert.Null(trayecto.RutaGeoJson);
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(7, 2, 2)]
    [InlineData(3, 1, 2)]
    [InlineData(10, 2, 1)]
    public async Task BuscaTrayectosPorDiaDeMadridConInicioIncluidoYFinExcluido(
        int mes, int desfaseInicio, int desfaseFin)
    {
        var anio = DateTime.UtcNow.Year + 1;
        var ultimoDia = new DateOnly(anio, mes, DateTime.DaysInMonth(anio, mes));
        // Los cambios de hora en Madrid son el último domingo de marzo y octubre.
        var fecha = ultimoDia.AddDays(-(int)ultimoDia.DayOfWeek);
        var inicio = new DateTimeOffset(fecha.ToDateTime(TimeOnly.MinValue),
            TimeSpan.FromHours(desfaseInicio)).ToUniversalTime();
        var fin = new DateTimeOffset(fecha.AddDays(1).ToDateTime(TimeOnly.MinValue),
            TimeSpan.FromHours(desfaseFin)).ToUniversalTime();
        var salidas = new[] { inicio.AddTicks(-1), inicio, fin.AddTicks(-1), fin };

        await using (var db = baseTemporal.AbrirContexto())
        {
            db.Trayectos.AddRange(salidas.Select(salida => new Trayecto
            {
                ConductorId = conductorId,
                Capacidad = 3,
                Salida = salida,
                Publicado = true
            }));
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion, terceroId);
        var resultados = Assert.IsType<ResumenTrayecto[]>(
            await cliente.GetFromJsonAsync<ResumenTrayecto[]>($"/api/trayectos?fecha={fecha:O}"));

        Assert.Equal(new[] { inicio, fin.AddTicks(-1) }, resultados.Select(trayecto => trayecto.Salida));
    }

    [Fact]
    public async Task AproximaCoordenadasYGeometriaEnBusquedaYDetalle()
    {
        int trayectoId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var trayecto = new Trayecto
            {
                ConductorId = conductorId,
                Capacidad = 2,
                Salida = DateTimeOffset.UtcNow.AddDays(1),
                Publicado = true,
                OrigenZona = "Centro",
                OrigenLatitud = 40.416775m,
                OrigenLongitud = -3.70379m,
                DestinoLatitud = 40.451526m,
                DestinoLongitud = -3.688012m,
                RutaGeoJson = """{"type":"LineString","coordinates":[[-3.70379,40.416775],[-3.695432,40.432198],[-3.688012,40.451526]]}"""
            };
            db.Trayectos.Add(trayecto);
            await db.SaveChangesAsync();
            trayectoId = trayecto.Id;
        }

        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        await IniciarSesionAsync(cliente, conductorId);

        var trayectoBuscado = Assert.Single(Assert.IsType<ResumenTrayecto[]>(
            await cliente.GetFromJsonAsync<ResumenTrayecto[]>("/api/trayectos")));
        Assert.Equal(40.42m, trayectoBuscado.OrigenLatitud);
        Assert.Equal(-3.70m, trayectoBuscado.OrigenLongitud);
        AssertGeoJsonAproximado(trayectoBuscado.RutaGeoJson);

        var detalle = Assert.IsType<DetalleGeografico>(
            await cliente.GetFromJsonAsync<DetalleGeografico>($"/api/trayectos/{trayectoId}"));
        Assert.Equal(40.42m, detalle.OrigenLatitud);
        Assert.Equal(-3.70m, detalle.OrigenLongitud);
        AssertGeoJsonAproximado(detalle.RutaGeoJson);
    }

    [Fact]
    public async Task RechazaDatosInvalidosSinCrearTrayectos()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        await IniciarSesionAsync(cliente, conductorId);
        var solicitud = SolicitudValida(DateTimeOffset.UtcNow.AddDays(1));
        var solicitudesInvalidas = new[]
        {
            solicitud with { Capacidad = 0 },
            solicitud with { Salida = DateTimeOffset.UtcNow.AddDays(-1) },
            solicitud with { OrigenLatitud = 51.5074m, OrigenLongitud = -0.1278m },
            solicitud with { Sentido = (SentidoTrayecto)99 },
            solicitud with { OrigenZona = new string('x', 121) }
        };

        foreach (var invalida in solicitudesInvalidas)
        {
            using var respuesta = await cliente.PostAsJsonAsync("/api/trayectos", invalida);
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }

        await using var db = baseTemporal.AbrirContexto();
        Assert.Empty(await db.Trayectos.ToListAsync());
    }

    [Fact]
    public async Task PublicaHaciaUnEventoSoloSiExisteYSigueAbierto()
    {
        var abiertoId = await CrearEventoAsync(DateTimeOffset.UtcNow.AddDays(3));
        var canceladoId = await CrearEventoAsync(DateTimeOffset.UtcNow.AddDays(3), cancelado: true);
        var pasadoId = await CrearEventoAsync(DateTimeOffset.UtcNow.AddDays(-3));
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        await IniciarSesionAsync(cliente, conductorId);
        var solicitud = SolicitudValida(DateTimeOffset.UtcNow.AddDays(1));

        using var inexistente = await cliente.PostAsJsonAsync(
            "/api/trayectos", solicitud with { EventoId = pasadoId + 1000 });
        using var cancelado = await cliente.PostAsJsonAsync(
            "/api/trayectos", solicitud with { EventoId = canceladoId });
        using var pasado = await cliente.PostAsJsonAsync(
            "/api/trayectos", solicitud with { EventoId = pasadoId });
        using var abierto = await cliente.PostAsJsonAsync(
            "/api/trayectos", solicitud with { EventoId = abiertoId });

        Assert.Equal(HttpStatusCode.BadRequest, inexistente.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, cancelado.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, pasado.StatusCode);
        Assert.Equal(HttpStatusCode.Created, abierto.StatusCode);
        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(abiertoId, (await db.Trayectos.SingleAsync()).EventoId);
    }

    private async Task<int> CrearEventoAsync(DateTimeOffset fechaHora, bool cancelado = false)
    {
        await using var db = baseTemporal.AbrirContexto();
        var evento = new Evento
        {
            CreadorId = conductorId,
            Nombre = "Charla de prueba",
            Direccion = "Calle de prueba 1",
            FechaHora = fechaHora,
            Web = "https://ejemplo.test/charla",
            Cancelado = cancelado
        };
        db.Eventos.Add(evento);
        await db.SaveChangesAsync();
        return evento.Id;
    }

    [Fact]
    public async Task SoloElConductorCancelaYElCierreNotificaTrasConfirmar()
    {
        var (trayectoId, aceptadaId, pendienteId, grupoId) = await CrearTrayectoConSolicitudesAsync();
        await using var aplicacion = CrearAplicacion();
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var viajeroAceptado = await ClienteConSesionAsync(aplicacion, viajeroAceptadoId);
        using var viajeroPendiente = await ClienteConSesionAsync(aplicacion, viajeroPendienteId);
        using var tercero = await ClienteConSesionAsync(aplicacion, terceroId);
        await using var conductorHub = await EscuchaCancelacion.ConectarAsync(conductor);
        await using var aceptadoHub = await EscuchaCancelacion.ConectarAsync(viajeroAceptado);
        await using var pendienteHub = await EscuchaCancelacion.ConectarAsync(viajeroPendiente);
        await using var terceroHub = await EscuchaCancelacion.ConectarAsync(tercero);

        var ruta = $"/api/trayectos/{trayectoId}/cancelar";
        using var denegada = await tercero.PostAsync(ruta, content: null);
        Assert.Equal(HttpStatusCode.Forbidden, denegada.StatusCode);

        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.False(await db.Trayectos.Where(t => t.Id == trayectoId).Select(t => t.Cancelado).SingleAsync());
            Assert.Equal(EstadoSolicitud.Aceptada,
                await db.Solicitudes.Where(s => s.Id == aceptadaId).Select(s => s.Estado).SingleAsync());
            Assert.Equal(EstadoSolicitud.Pendiente,
                await db.Solicitudes.Where(s => s.Id == pendienteId).Select(s => s.Estado).SingleAsync());
            Assert.Empty(await db.AvisosCierre.ToListAsync());
        }

        using var cancelacion = await conductor.PostAsync(ruta, content: null);
        Assert.Equal(HttpStatusCode.OK, cancelacion.StatusCode);
        var resultado = Assert.IsType<ResultadoCancelacion>(
            await cancelacion.Content.ReadFromJsonAsync<ResultadoCancelacion>());
        Assert.Equal(trayectoId, resultado.TrayectoId);
        Assert.True(resultado.Cancelado);
        Assert.Equal(2, resultado.SolicitudesCerradas);

        Assert.Equal(trayectoId, (await SiguienteAsync(conductorHub.Eventos)).TrayectoId);
        Assert.Equal(trayectoId, (await SiguienteAsync(aceptadoHub.Eventos)).TrayectoId);
        Assert.Equal(trayectoId, (await SiguienteAsync(pendienteHub.Eventos)).TrayectoId);

        await using (var db = baseTemporal.AbrirContexto())
        {
            var trayecto = await db.Trayectos.SingleAsync(t => t.Id == trayectoId);
            Assert.True(trayecto.Cancelado);
            Assert.False(trayecto.Publicado);
            Assert.Equal(EstadoSolicitud.Cancelada,
                await db.Solicitudes.Where(s => s.Id == aceptadaId).Select(s => s.Estado).SingleAsync());
            Assert.Equal(EstadoSolicitud.Cancelada,
                await db.Solicitudes.Where(s => s.Id == pendienteId).Select(s => s.Estado).SingleAsync());
            Assert.All(await db.AvisosCierre.OrderBy(a => a.SolicitudId).ToListAsync(), aviso =>
                Assert.Contains((aviso.SolicitudId, aviso.DestinatarioId),
                    new[] { (aceptadaId, viajeroAceptadoId), (pendienteId, viajeroPendienteId) }));
            Assert.All(await db.Conversaciones.ToListAsync(), conversacion =>
                Assert.True(conversacion.EscrituraCerrada));
        }

        Assert.Empty(Assert.IsType<ResumenTrayecto[]>(
            await conductor.GetFromJsonAsync<ResumenTrayecto[]>("/api/trayectos")));
        var detalleAceptado = Assert.IsType<DetalleTrayecto>(
            await viajeroAceptado.GetFromJsonAsync<DetalleTrayecto>($"/api/trayectos/{trayectoId}"));
        Assert.True(detalleAceptado.Cancelado);
        Assert.Equal(grupoId, detalleAceptado.GrupoId);
        var detallePendiente = Assert.IsType<DetalleTrayecto>(
            await viajeroPendiente.GetFromJsonAsync<DetalleTrayecto>($"/api/trayectos/{trayectoId}"));
        Assert.True(detallePendiente.Cancelado);
        Assert.Null(detallePendiente.GrupoId);

        var hub = aplicacion.Services.GetRequiredService<IHubContext<ReservasHub>>();
        await hub.Clients.All.SendAsync("TrayectoCancelado", new { TrayectoId = -1 });
        Assert.Equal(-1, (await SiguienteAsync(terceroHub.Eventos)).TrayectoId);
        Assert.Equal(-1, (await SiguienteAsync(conductorHub.Eventos)).TrayectoId);
        Assert.Equal(-1, (await SiguienteAsync(aceptadoHub.Eventos)).TrayectoId);
        Assert.Equal(-1, (await SiguienteAsync(pendienteHub.Eventos)).TrayectoId);

        using var repetida = await conductor.PostAsync(ruta, content: null);
        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);
    }

    [Fact]
    public async Task RechazaFiltrosGeograficosIncompletosOContradictorios()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        await IniciarSesionAsync(cliente, conductorId);

        foreach (var consulta in new[]
        {
            "?minLat=40&maxLat=41",
            "?minLat=41&maxLat=40&minLon=-4&maxLon=-3",
            "?eventoId=12&soloTajamar=true"
        })
        {
            using var respuesta = await cliente.GetAsync($"/api/trayectos{consulta}");
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }
    }

    [Fact]
    public async Task EventoCanceladoOcultaTrayectoEnBusquedaYBloqueaPlazasYParadasConservandoHistorial()
    {
        int eventoId;
        int trayectoId;
        int aceptadaId;
        int pendienteId;
        int paradaPropuestaId;
        int grupoId;

        await using (var db = baseTemporal.AbrirContexto())
        {
            var evento = new Evento
            {
                CreadorId = conductorId,
                Nombre = "Charla cancelable",
                Direccion = "Campus Tajamar, Madrid",
                FechaHora = DateTimeOffset.UtcNow.AddDays(3),
                Web = "https://ejemplo.tajamar.es/charla"
            };
            db.Eventos.Add(evento);
            await db.SaveChangesAsync();
            eventoId = evento.Id;

            var trayecto = new Trayecto
            {
                ConductorId = conductorId,
                Capacidad = 3,
                Salida = evento.FechaHora.AddHours(-1),
                Publicado = true,
                EventoId = eventoId,
                AdmiteParadas = true,
                OrigenZona = "Centro",
                OrigenLatitud = 40.416775m,
                OrigenLongitud = -3.70379m,
                DestinoLatitud = 40.451526m,
                DestinoLongitud = -3.688012m
            };
            db.Trayectos.Add(trayecto);
            await db.SaveChangesAsync();
            trayectoId = trayecto.Id;

            var aceptada = new Solicitud
            {
                TrayectoId = trayectoId,
                ViajeroId = viajeroAceptadoId,
                Estado = EstadoSolicitud.Aceptada
            };
            var pendiente = new Solicitud
            {
                TrayectoId = trayectoId,
                ViajeroId = viajeroPendienteId,
                Estado = EstadoSolicitud.Pendiente
            };
            db.Solicitudes.AddRange(aceptada, pendiente);
            await db.SaveChangesAsync();
            aceptadaId = aceptada.Id;
            pendienteId = pendiente.Id;

            var parada = new Parada
            {
                TrayectoId = trayectoId,
                SolicitudId = pendienteId,
                Latitud = 40.425m,
                Longitud = -3.695m,
                ZonaAproximada = "Retiro"
            };
            var grupo = new Conversacion { TrayectoId = trayectoId };
            grupo.Miembros.Add(new MiembroConversacion { UsuarioId = conductorId });
            grupo.Miembros.Add(new MiembroConversacion { UsuarioId = viajeroAceptadoId });
            db.Paradas.Add(parada);
            db.Conversaciones.Add(grupo);
            await db.SaveChangesAsync();
            paradaPropuestaId = parada.Id;
            grupoId = grupo.Id;
        }

        await using var aplicacion = CrearAplicacion();
        using var conductor = aplicacion.CreateClient();
        using var aceptado = aplicacion.CreateClient();
        using var pendienteCliente = aplicacion.CreateClient();
        using var tercero = aplicacion.CreateClient();
        await IniciarSesionAsync(conductor, conductorId);
        await IniciarSesionAsync(aceptado, viajeroAceptadoId);
        await IniciarSesionAsync(pendienteCliente, viajeroPendienteId);
        await IniciarSesionAsync(tercero, terceroId);

        using var cancelarEvento = await conductor.PostAsync($"/api/eventos/{eventoId}/cancelar", null);
        Assert.Equal(HttpStatusCode.NoContent, cancelarEvento.StatusCode);

        // Desaparece de la búsqueda pública (general y filtrada por evento).
        Assert.Empty((await tercero.GetFromJsonAsync<ResumenTrayecto[]>("/api/trayectos"))!);
        Assert.Empty((await tercero.GetFromJsonAsync<ResumenTrayecto[]>($"/api/trayectos?eventoId={eventoId}"))!);

        // Terceros no participantes reciben 404 al consultar el detalle.
        Assert.Equal(HttpStatusCode.NotFound, (await tercero.GetAsync($"/api/trayectos/{trayectoId}")).StatusCode);

        // Conductor y viajeros participantes conservan el detalle, grupo e historial con EventoCancelado = true.
        var detalleConductor = await conductor.GetFromJsonAsync<DetalleTrayecto>($"/api/trayectos/{trayectoId}");
        Assert.False(detalleConductor!.Cancelado);
        Assert.True(detalleConductor.EventoCancelado);
        Assert.Equal(grupoId, detalleConductor.GrupoId);

        var detalleAceptado = await aceptado.GetFromJsonAsync<DetalleTrayecto>($"/api/trayectos/{trayectoId}");
        Assert.True(detalleAceptado!.EventoCancelado);
        Assert.Equal(grupoId, detalleAceptado.GrupoId);

        // Bloquea nuevas plazas (solicitud y aceptación) y nuevas paradas (propuesta y aceptación).
        using var nuevaSolicitud = await tercero.PostAsync($"/api/trayectos/{trayectoId}/solicitudes", null);
        Assert.Equal(HttpStatusCode.Conflict, nuevaSolicitud.StatusCode);

        using var aceptarPendiente = await conductor.PostAsync(
            $"/api/trayectos/{trayectoId}/solicitudes/{pendienteId}/aceptar", null);
        Assert.Equal(HttpStatusCode.Conflict, aceptarPendiente.StatusCode);

        using var proponerParada = await aceptado.PostAsJsonAsync(
            $"/api/trayectos/{trayectoId}/solicitudes/{aceptadaId}/paradas",
            new { Latitud = 40.43m, Longitud = -3.69m, ZonaAproximada = "Goya" });
        Assert.Equal(HttpStatusCode.Conflict, proponerParada.StatusCode);

        using var aceptarParada = await conductor.PostAsync(
            $"/api/trayectos/{trayectoId}/paradas/{paradaPropuestaId}/aceptar", null);
        Assert.Equal(HttpStatusCode.Conflict, aceptarParada.StatusCode);

        // El viajero pendiente aún puede retirar y el conductor aún puede cancelar su trayecto.
        using var retirar = await pendienteCliente.PostAsync(
            $"/api/trayectos/{trayectoId}/solicitudes/{pendienteId}/retirar", null);
        Assert.Equal(HttpStatusCode.OK, retirar.StatusCode);

        using var cancelarTrayecto = await conductor.PostAsync($"/api/trayectos/{trayectoId}/cancelar", null);
        Assert.Equal(HttpStatusCode.OK, cancelarTrayecto.StatusCode);
    }

    private AplicacionPruebas CrearAplicacion()
    {
        var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        aplicacion.UseKestrel(0);
        return aplicacion;
    }

    private async Task<(int TrayectoId, int AceptadaId, int PendienteId, int GrupoId)>
        CrearTrayectoConSolicitudesAsync()
    {
        await using var db = baseTemporal.AbrirContexto();
        var trayecto = new Trayecto
        {
            ConductorId = conductorId,
            Capacidad = 3,
            Salida = DateTimeOffset.UtcNow.AddDays(1),
            Publicado = true,
            OrigenZona = "Centro",
            OrigenLatitud = 40.416775m,
            OrigenLongitud = -3.70379m,
            DestinoLatitud = 40.451526m,
            DestinoLongitud = -3.688012m
        };
        db.Trayectos.Add(trayecto);
        await db.SaveChangesAsync();

        var aceptada = new Solicitud
        {
            TrayectoId = trayecto.Id,
            ViajeroId = viajeroAceptadoId,
            Estado = EstadoSolicitud.Aceptada
        };
        var pendiente = new Solicitud
        {
            TrayectoId = trayecto.Id,
            ViajeroId = viajeroPendienteId,
            Estado = EstadoSolicitud.Pendiente
        };
        db.Solicitudes.AddRange(aceptada, pendiente);
        await db.SaveChangesAsync();

        var privadoAceptado = new Conversacion { SolicitudId = aceptada.Id };
        privadoAceptado.Miembros.Add(new MiembroConversacion { UsuarioId = conductorId });
        privadoAceptado.Miembros.Add(new MiembroConversacion { UsuarioId = viajeroAceptadoId });
        var privadoPendiente = new Conversacion { SolicitudId = pendiente.Id };
        privadoPendiente.Miembros.Add(new MiembroConversacion { UsuarioId = conductorId });
        privadoPendiente.Miembros.Add(new MiembroConversacion { UsuarioId = viajeroPendienteId });
        var grupo = new Conversacion { TrayectoId = trayecto.Id };
        grupo.Miembros.Add(new MiembroConversacion { UsuarioId = conductorId });
        grupo.Miembros.Add(new MiembroConversacion { UsuarioId = viajeroAceptadoId });
        db.Conversaciones.AddRange(privadoAceptado, privadoPendiente, grupo);
        await db.SaveChangesAsync();

        return (trayecto.Id, aceptada.Id, pendiente.Id, grupo.Id);
    }

    private static async Task<HttpClient> ClienteConSesionAsync(AplicacionPruebas aplicacion, int usuarioId)
    {
        var cliente = aplicacion.CreateClient();
        try
        {
            await IniciarSesionAsync(cliente, usuarioId);
            return cliente;
        }
        catch
        {
            cliente.Dispose();
            throw;
        }
    }

    private static Task<T> SiguienteAsync<T>(Channel<T> bandeja) =>
        bandeja.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

    private static void AssertGeoJsonAproximado(string? rutaGeoJson)
    {
        Assert.NotNull(rutaGeoJson);
        using var ruta = JsonDocument.Parse(rutaGeoJson);
        var coordenadas = ruta.RootElement.GetProperty("coordinates");
        Assert.Equal(3, coordenadas.GetArrayLength());

        // Los extremos recortan 500 m respecto al origen (-3.70379, 40.416775) y destino (-3.688012, 40.451526).
        Assert.NotEqual(-3.70379m, coordenadas[0][0].GetDecimal());
        Assert.NotEqual(40.41678m, coordenadas[0][1].GetDecimal());
        Assert.True(coordenadas[0][1].GetDecimal() > 40.420m);

        // El vértice intermedio de calle conserva precisión de 5 decimales.
        Assert.Equal(-3.69543m, coordenadas[1][0].GetDecimal());
        Assert.Equal(40.43220m, coordenadas[1][1].GetDecimal());

        Assert.NotEqual(-3.68801m, coordenadas[2][0].GetDecimal());
        Assert.NotEqual(40.45153m, coordenadas[2][1].GetDecimal());
        Assert.True(coordenadas[2][1].GetDecimal() < 40.448m);
    }

    private static SolicitudPublicacion SolicitudValida(DateTimeOffset salida) =>
        new(
            Capacidad: 3,
            Salida: salida,
            Sentido: SentidoTrayecto.Ida,
            EventoId: null,
            AdmiteParadas: true,
            OrigenZona: "Centro",
            OrigenLatitud: 40.416775m,
            OrigenLongitud: -3.70379m,
            DestinoLatitud: 40.451526m,
            DestinoLongitud: -3.688012m);

    private static async Task IniciarSesionAsync(HttpClient cliente, int usuarioId)
    {
        using var respuesta = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = usuarioId });
        respuesta.EnsureSuccessStatusCode();
        var sesion = Assert.IsType<RespuestaSesion>(await respuesta.Content.ReadFromJsonAsync<RespuestaSesion>());
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion.AccessToken);
    }

    private sealed record SolicitudPublicacion(
        int Capacidad,
        DateTimeOffset Salida,
        SentidoTrayecto Sentido,
        int? EventoId,
        bool AdmiteParadas,
        string? OrigenZona,
        decimal? OrigenLatitud,
        decimal? OrigenLongitud,
        decimal? DestinoLatitud,
        decimal? DestinoLongitud);

    private sealed record RespuestaSesion(string AccessToken);

    private sealed record ResultadoCancelacion(int TrayectoId, bool Cancelado, int SolicitudesCerradas);

    private sealed record DetalleTrayecto(int Id, bool Cancelado, int? GrupoId, bool EventoCancelado = false);

    private sealed record DetalleGeografico(
        decimal OrigenLatitud,
        decimal OrigenLongitud,
        decimal DestinoLatitud,
        decimal DestinoLongitud,
        string? RutaGeoJson);

    private sealed record TrayectoCancelado(int TrayectoId);

    private sealed record PublicacionRespuesta(
        int Id,
        bool Publicado,
        string Sentido,
        string? OrigenZona,
        bool AdmiteParadas,
        string? RutaGeoJson);

    private sealed record ResumenTrayecto(
        int Id,
        int ConductorId,
        DateTimeOffset Salida,
        int PlazasLibres,
        string Sentido,
        int? EventoId,
        bool AdmiteParadas,
        string? OrigenZona,
        decimal? OrigenLatitud,
        decimal? OrigenLongitud,
        decimal? DestinoLatitud,
        decimal? DestinoLongitud,
        string? RutaGeoJson,
        int? DuracionEstimadaMinutos);

    private sealed class EscuchaCancelacion : IAsyncDisposable
    {
        private readonly HubConnection conexion;
        public Channel<TrayectoCancelado> Eventos { get; } = Channel.CreateUnbounded<TrayectoCancelado>();

        private EscuchaCancelacion(HttpClient cliente)
        {
            var token = cliente.DefaultRequestHeaders.Authorization?.Parameter
                ?? throw new InvalidOperationException("La sesión de prueba no devolvió un token.");
            var hubUrl = new Uri(
                cliente.BaseAddress!,
                $"/hubs/reservas?access_token={Uri.EscapeDataString(token)}");
            conexion = new HubConnectionBuilder()
                .WithUrl(hubUrl, opciones =>
                {
                    opciones.Transports = HttpTransportType.WebSockets;
                    opciones.SkipNegotiation = true;
                })
                .Build();
            conexion.On<TrayectoCancelado>(
                "TrayectoCancelado",
                evento => Eventos.Writer.TryWrite(evento));
        }

        public static async Task<EscuchaCancelacion> ConectarAsync(HttpClient cliente)
        {
            var escucha = new EscuchaCancelacion(cliente);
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
    }

    private sealed class AplicacionPruebas(string cadenaConexion) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development")
                .UseSetting("ConnectionStrings:Tajamar", cadenaConexion)
                .ConfigureAppConfiguration((_, config) =>
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["OpenRouteService:ApiKey"] = ""
                    }));
        }
    }
}
