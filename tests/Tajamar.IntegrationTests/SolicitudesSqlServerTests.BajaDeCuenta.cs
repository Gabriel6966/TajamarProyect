using System.Data.Common;
using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Tajamar.Web.Datos;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed partial class SolicitudesSqlServerTests
{
    private static readonly TimeSpan PlazoBaja = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task BajaPreviaALaSalidaLiberaSoloSusPlazasYAvisaSoloAlConductorUnaVez()
    {
        var ahora = DateTimeOffset.UtcNow;
        int aceptadaId, pendienteId, otraReservaId, grupoId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var viaje = await db.Trayectos.SingleAsync();
            viaje.Salida = ahora.AddTicks(1);
            viaje.Capacidad = 2;
            var segundoTrayecto = NuevoViajeDePrueba(conductorId, viaje.Salida);
            db.Trayectos.Add(segundoTrayecto);
            await db.SaveChangesAsync();

            var aceptada = new Solicitud { TrayectoId = viaje.Id, ViajeroId = viajeroId, Estado = EstadoSolicitud.Aceptada };
            var pendiente = new Solicitud { TrayectoId = segundoTrayecto.Id, ViajeroId = viajeroId };
            var otraReserva = new Solicitud { TrayectoId = viaje.Id, ViajeroId = terceroId, Estado = EstadoSolicitud.Aceptada };
            db.Solicitudes.AddRange(aceptada, pendiente, otraReserva);
            var grupo = new Conversacion { TrayectoId = viaje.Id };
            grupo.Miembros.Add(new MiembroConversacion { UsuarioId = conductorId });
            grupo.Miembros.Add(new MiembroConversacion { UsuarioId = viajeroId });
            grupo.Miembros.Add(new MiembroConversacion { UsuarioId = terceroId });
            db.Conversaciones.Add(grupo);
            await db.SaveChangesAsync();
            db.Mensajes.Add(new Mensaje { ConversacionId = grupo.Id, AutorId = viajeroId, Texto = "Historial de prueba" });
            await db.SaveChangesAsync();
            (aceptadaId, pendienteId, otraReservaId, grupoId) = (aceptada.Id, pendiente.Id, otraReserva.Id, grupo.Id);
        }

        await using var aplicacion = CrearAplicacion();
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var tercero = await ClienteConSesionAsync(aplicacion, terceroId);
        using var limite = new CancellationTokenSource(PlazoBaja);
        await using var canalConductor = CrearConexionParaBaja(conductor);
        await using var canalTercero = CrearConexionParaBaja(tercero);
        var alConductor = new CanalDePruebaBaja(canalConductor);
        var alTercero = new CanalDePruebaBaja(canalTercero);
        await canalConductor.StartAsync(limite.Token);
        await canalTercero.StartAsync(limite.Token);

        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.True(await DarDeBajaViajeroAsync(aplicacion.Services, db, viajeroId, ahora, limite.Token));
        }
        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.True(await DarDeBajaViajeroAsync(aplicacion.Services, db, viajeroId, ahora, limite.Token));
        }

        var hub = aplicacion.Services.GetRequiredService<IHubContext<ReservasHub>>();
        await hub.Clients.All.SendAsync("MarcaFinBaja", limite.Token);
        await Task.WhenAll(alConductor.Marca, alTercero.Marca).WaitAsync(limite.Token);
        var enviados = new List<int>();
        while (alConductor.Avisos.Reader.TryRead(out var aviso))
        {
            Assert.Equal("Viajera de prueba", aviso.GetProperty("nombreViajeroDesactivado").GetString());
            Assert.False(aviso.TryGetProperty("motivoPublico", out _));
            Assert.False(aviso.TryGetProperty("usuarioId", out _));
            enviados.Add(aviso.GetProperty("solicitudId").GetInt32());
        }
        Assert.Equal(new[] { aceptadaId, pendienteId }.Order(), enviados.Order());
        Assert.False(alTercero.Avisos.Reader.TryRead(out _));

        using var consulta = await conductor.GetAsync("/api/avisos/cierres", limite.Token);
        consulta.EnsureSuccessStatusCode();
        Assert.True(consulta.Headers.CacheControl?.NoStore);
        using var datos = JsonDocument.Parse(await consulta.Content.ReadAsStringAsync(limite.Token));
        Assert.Equal(enviados.Order(), datos.RootElement.EnumerateArray()
            .Select(aviso => aviso.GetProperty("solicitudId").GetInt32()).Order());
        using var consultaAjena = await tercero.GetAsync("/api/avisos/cierres", limite.Token);
        consultaAjena.EnsureSuccessStatusCode();
        using var datosAjenos = JsonDocument.Parse(await consultaAjena.Content.ReadAsStringAsync(limite.Token));
        Assert.Empty(datosAjenos.RootElement.EnumerateArray());

        await using var lectura = baseTemporal.AbrirContexto();
        var estados = await lectura.Solicitudes.ToDictionaryAsync(s => s.Id, s => s.Estado, limite.Token);
        Assert.Equal(3, estados.Count);
        Assert.Equal(EstadoSolicitud.Cancelada, estados[aceptadaId]);
        Assert.Equal(EstadoSolicitud.Retirada, estados[pendienteId]);
        Assert.Equal(EstadoSolicitud.Aceptada, estados[otraReservaId]);
        Assert.Equal(1, await lectura.Trayectos.Where(t => t.Id == trayectoId)
            .Select(t => t.Capacidad - lectura.Solicitudes.Count(s => s.TrayectoId == t.Id &&
                s.Estado == EstadoSolicitud.Aceptada)).SingleAsync(limite.Token));
        Assert.Equal(new[] { conductorId, terceroId }.Order(),
            await lectura.MiembrosConversacion.Where(m => m.ConversacionId == grupoId)
                .OrderBy(m => m.UsuarioId).Select(m => m.UsuarioId).ToArrayAsync(limite.Token));
        Assert.Equal("Historial de prueba", await lectura.Mensajes.Select(m => m.Texto).SingleAsync(limite.Token));
        Assert.True(await lectura.UsuariosPrueba.Where(u => u.Id == conductorId).Select(u => u.Activo).SingleAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task BajaALaSalidaODespuesMantieneReservasYPendientesSinAviso(int ticks)
    {
        var ahora = DateTimeOffset.UtcNow;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var viaje = await db.Trayectos.SingleAsync();
            viaje.Salida = ahora.AddTicks(ticks);
            var otro = NuevoViajeDePrueba(conductorId, viaje.Salida);
            db.Trayectos.Add(otro);
            await db.SaveChangesAsync();
            var reserva = new Solicitud { TrayectoId = viaje.Id, ViajeroId = viajeroId, Estado = EstadoSolicitud.Aceptada };
            db.Solicitudes.AddRange(reserva, new Solicitud { TrayectoId = otro.Id, ViajeroId = viajeroId });
            await PrepararChatsConHistorialAsync(db, reserva);
        }

        await using var aplicacion = CrearAplicacion();
        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.True(await DarDeBajaViajeroAsync(aplicacion.Services, db, viajeroId, ahora));
        }

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.False(await lectura.UsuariosPrueba.Where(u => u.Id == viajeroId).Select(u => u.Activo).SingleAsync());
        Assert.Equal(new[] { EstadoSolicitud.Pendiente, EstadoSolicitud.Aceptada },
            await lectura.Solicitudes.OrderBy(s => s.Estado).Select(s => s.Estado).ToArrayAsync());
        Assert.Empty(await lectura.AvisosCierre.ToArrayAsync());
        await ComprobarChatsConservadosAsync(lectura);
    }

    [Fact]
    public async Task FalloEnLaBajaRevierteCuentaSesionReservaYAviso()
    {
        var ahora = DateTimeOffset.UtcNow;
        var sesionId = Guid.NewGuid();
        await using (var db = baseTemporal.AbrirContexto())
        {
            var reserva = new Solicitud { TrayectoId = trayectoId, ViajeroId = viajeroId, Estado = EstadoSolicitud.Aceptada };
            db.Solicitudes.Add(reserva);
            await PrepararChatsConHistorialAsync(db, reserva);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO [SesionesAcceso] ([Id], [UsuarioId], [ExpiraEn]) VALUES ({sesionId}, {viajeroId}, {ahora.AddHours(1)})");
        }

        await using var aplicacion = CrearAplicacion();
        var fallo = new FallarAntesDelCommit();
        await using (var db = AbrirBajaConInterceptor(fallo))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => DarDeBajaViajeroAsync(aplicacion.Services, db, viajeroId, ahora));
            Assert.Equal(1, fallo.Intentos);
        }

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.True(await lectura.UsuariosPrueba.Where(u => u.Id == viajeroId).Select(u => u.Activo).SingleAsync());
        Assert.Equal(EstadoSolicitud.Aceptada, await lectura.Solicitudes.Select(s => s.Estado).SingleAsync());
        Assert.Empty(await lectura.AvisosCierre.ToArrayAsync());
        Assert.Equal(1, await lectura.Database.SqlQuery<int>(
            $"SELECT COUNT(*) AS [Value] FROM [SesionesAcceso] WHERE [Id] = {sesionId}").SingleAsync());
        await ComprobarChatsConservadosAsync(lectura);
    }

    private async Task PrepararChatsConHistorialAsync(TajamarDbContext db, Solicitud reserva)
    {
        var grupo = new Conversacion { TrayectoId = reserva.TrayectoId };
        var privado = new Conversacion { Solicitud = reserva };
        foreach (var chat in new[] { grupo, privado })
        {
            chat.Miembros.Add(new MiembroConversacion { UsuarioId = conductorId });
            chat.Miembros.Add(new MiembroConversacion { UsuarioId = viajeroId });
        }
        db.Conversaciones.AddRange(grupo, privado);
        await db.SaveChangesAsync();
        db.Mensajes.AddRange(
            new Mensaje { ConversacionId = grupo.Id, AutorId = viajeroId, Texto = "Historial del grupo" },
            new Mensaje { ConversacionId = privado.Id, AutorId = viajeroId, Texto = "Historial del privado" });
        await db.SaveChangesAsync();
    }

    private async Task ComprobarChatsConservadosAsync(TajamarDbContext db)
    {
        var chats = await db.Conversaciones.Include(c => c.Miembros).ToListAsync();
        Assert.Equal(2, chats.Count);
        Assert.All(chats, chat =>
        {
            Assert.False(chat.EscrituraCerrada);
            Assert.Equal(new[] { conductorId, viajeroId }.Order(), chat.Miembros.Select(m => m.UsuarioId).Order());
        });
        Assert.Equal(new[] { "Historial del grupo", "Historial del privado" },
            await db.Mensajes.OrderBy(m => m.Texto).Select(m => m.Texto).ToArrayAsync());
    }

    [Fact]
    public async Task BajaRevalidaLosTrayectosSiUnaSolicitudEnCursoSeAdelanta()
    {
        var pausa = new PausaAntesDeConsultarSolicitudes();
        var escritura = new DetectarEscrituraDeBaja();
        await using var aplicacion = CrearAplicacion(pausa);
        using var viajero = await ClienteConSesionAsync(aplicacion, viajeroId);
        await using var db = AbrirBajaConInterceptor(escritura);
        using var limite = new CancellationTokenSource(PlazoBaja);
        var solicitud = viajero.PostAsync(RutaSolicitudes, content: null, cancellationToken: limite.Token);
        Task<bool> baja;
        try
        {
            await pausa.AntesDeConsultar.WaitAsync(limite.Token);
            baja = DarDeBajaViajeroAsync(aplicacion.Services, db, viajeroId, DateTimeOffset.UtcNow, limite.Token);
            await escritura.Intento.WaitAsync(limite.Token);
            Assert.False(baja.IsCompleted);
        }
        finally
        {
            pausa.Reanudar();
        }

        using var creada = await solicitud;
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        Assert.True(await baja);
        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(EstadoSolicitud.Retirada, await lectura.Solicitudes.Select(s => s.Estado).SingleAsync(limite.Token));
        Assert.Equal(conductorId, await lectura.AvisosCierre.Select(a => a.DestinatarioId).SingleAsync(limite.Token));
    }

    [Fact]
    public async Task SiLaBajaSeAdelantaALaAceptacionNoSeAdjudicaLaPlaza()
    {
        int solicitudId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var solicitud = new Solicitud { TrayectoId = trayectoId, ViajeroId = viajeroId };
            db.Solicitudes.Add(solicitud);
            await db.SaveChangesAsync();
            solicitudId = solicitud.Id;
        }

        var pausaBaja = new PausaAntesDelCommitDeBaja();
        var bloqueoAceptacion = new DetectarBloqueoParaAceptar();
        await using var aplicacion = CrearAplicacion(bloqueoAceptacion);
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        await using var contextoBaja = AbrirBajaConInterceptor(pausaBaja);
        using var limite = new CancellationTokenSource(PlazoBaja);
        var baja = DarDeBajaViajeroAsync(aplicacion.Services, contextoBaja, viajeroId, DateTimeOffset.UtcNow, limite.Token);
        Task<HttpResponseMessage> aceptar;
        try
        {
            await pausaBaja.AntesDelCommit.WaitAsync(limite.Token);
            aceptar = conductor.PostAsync($"{RutaSolicitudes}/{solicitudId}/aceptar", content: null, cancellationToken: limite.Token);
            await bloqueoAceptacion.Intento.WaitAsync(limite.Token);
            Assert.False(aceptar.IsCompleted);
        }
        finally
        {
            pausaBaja.Reanudar();
        }
        Assert.True(await baja);
        using var rechazada = await aceptar;
        Assert.Equal(HttpStatusCode.Conflict, rechazada.StatusCode);
        Assert.Equal(nameof(EstadoSolicitud.Retirada), (await LeerResolucionAsync(rechazada)).Estado);
        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(0, await lectura.Solicitudes.CountAsync(s => s.Estado == EstadoSolicitud.Aceptada, limite.Token));
        Assert.Empty(await lectura.Conversaciones.ToArrayAsync(limite.Token));
    }

    [Fact]
    public async Task DosBajasCruzadasOrdenanLosBloqueosDeLosDestinatarios()
    {
        var ahora = DateTimeOffset.UtcNow;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var otroTrayecto = NuevoViajeDePrueba(viajeroId, ahora.AddDays(1));
            db.Trayectos.Add(otroTrayecto);
            await db.SaveChangesAsync();
            db.Solicitudes.AddRange(
                new Solicitud { TrayectoId = trayectoId, ViajeroId = viajeroId, Estado = EstadoSolicitud.Aceptada },
                new Solicitud { TrayectoId = otroTrayecto.Id, ViajeroId = conductorId, Estado = EstadoSolicitud.Aceptada });
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var limite = new CancellationTokenSource(PlazoBaja);
        var barrera = new BarreraDeTransacciones();
        await using var contexto1 = AbrirBajaConInterceptor(barrera);
        await using var contexto2 = AbrirBajaConInterceptor(barrera);
        var resultados = await Task.WhenAll(
            DarDeBajaViajeroAsync(aplicacion.Services, contexto1, viajeroId, ahora, limite.Token),
            DarDeBajaViajeroAsync(aplicacion.Services, contexto2, conductorId, ahora, limite.Token));
        Assert.All(resultados, resultado => Assert.True(resultado));

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.Equal(2, await lectura.Solicitudes.CountAsync(s => s.Estado == EstadoSolicitud.Cancelada, limite.Token));
        Assert.Equal(new[] { conductorId, viajeroId }.Order(),
            await lectura.AvisosCierre.OrderBy(a => a.DestinatarioId).Select(a => a.DestinatarioId).ToArrayAsync(limite.Token));
    }

    private static Trayecto NuevoViajeDePrueba(int conductor, DateTimeOffset salida) =>
        new() { ConductorId = conductor, Publicado = true, Capacidad = 1, Salida = salida };

    private static Task<bool> DarDeBajaViajeroAsync(IServiceProvider servicios, TajamarDbContext db, int viajero,
        DateTimeOffset ahora, CancellationToken cancellationToken = default)
    {
        var servidor = typeof(Program).Assembly;
        var baja = servidor.GetType("Tajamar.Web.Acceso.AccesoReal", throwOnError: true)!
            .GetMethod("DesactivarUsuarioConRelojAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        var conexiones = servicios.GetRequiredService(servidor.GetType("Tajamar.Web.Acceso.ConexionesAcceso", throwOnError: true)!);
        return (Task<bool>)baja.Invoke(null,
            [db, conexiones, viajero, new RelojParaBaja(ahora), "Motivo de prueba", cancellationToken])!;
    }

    private TajamarDbContext AbrirBajaConInterceptor(IInterceptor interceptor) => new(
        new DbContextOptionsBuilder<TajamarDbContext>().UseSqlServer(baseTemporal.CadenaConexion)
            .AddInterceptors(interceptor).Options);

    private static HubConnection CrearConexionParaBaja(HttpClient cliente)
    {
        var token = cliente.DefaultRequestHeaders.Authorization!.Parameter!;
        return new HubConnectionBuilder().WithUrl(
            new Uri(cliente.BaseAddress!, $"/hubs/reservas?access_token={Uri.EscapeDataString(token)}"),
            config =>
            {
                config.Transports = HttpTransportType.WebSockets;
                config.SkipNegotiation = true;
            }).Build();
    }

    private sealed class RelojParaBaja(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    private sealed class CanalDePruebaBaja
    {
        private readonly TaskCompletionSource alMarcar = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly Channel<JsonElement> Avisos = Channel.CreateUnbounded<JsonElement>();
        internal Task Marca => alMarcar.Task;

        internal CanalDePruebaBaja(HubConnection conexion)
        {
            conexion.On<JsonElement>("ReservaAfectadaPorDesactivacion", aviso => { Avisos.Writer.TryWrite(aviso.Clone()); });
            conexion.On("MarcaFinBaja", () => { alMarcar.TrySetResult(); });
        }
    }

    private sealed class DetectarEscrituraDeBaja : DbCommandInterceptor
    {
        private readonly TaskCompletionSource escritura = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task Intento => escritura.Task;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand comando, CommandEventData datos, InterceptionResult<int> resultado, CancellationToken cancellationToken = default)
        {
            if (datos.CommandSource == CommandSource.ExecuteUpdate &&
                comando.CommandText.Contains("[UsuariosPrueba]", StringComparison.Ordinal))
            {
                escritura.TrySetResult();
            }
            return ValueTask.FromResult(resultado);
        }
    }

    private sealed class DetectarBloqueoParaAceptar : DbCommandInterceptor
    {
        private readonly TaskCompletionSource bloqueo = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task Intento => bloqueo.Task;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand comando, CommandEventData datos, InterceptionResult<DbDataReader> resultado, CancellationToken cancellationToken = default)
        {
            if (comando.CommandText.Contains("[Trayectos] WITH (UPDLOCK, ROWLOCK)", StringComparison.Ordinal))
            {
                bloqueo.TrySetResult();
            }
            return ValueTask.FromResult(resultado);
        }
    }

    private sealed class PausaAntesDelCommitDeBaja : DbTransactionInterceptor
    {
        private readonly TaskCompletionSource alConfirmar = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource continuar = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Task AntesDelCommit => alConfirmar.Task;
        internal void Reanudar() => continuar.TrySetResult();

        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            alConfirmar.TrySetResult();
            await continuar.Task.WaitAsync(cancellationToken);
            return result;
        }
    }
}
