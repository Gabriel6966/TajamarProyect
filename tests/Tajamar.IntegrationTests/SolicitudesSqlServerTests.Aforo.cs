using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed partial class SolicitudesSqlServerTests
{
    [Fact]
    public async Task TokenEnQuerySoloSeAceptaEnElHubYRevalidaQueElUsuarioSigaActivo()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();

        await using (var db = baseTemporal.AbrirContexto())
        {
            var usuario = await db.UsuariosPrueba.SingleAsync(u => u.Id == inactivoId);
            usuario.Activo = true;
            await db.SaveChangesAsync();
        }

        await IniciarSesionAsync(cliente, inactivoId);
        var token = cliente.DefaultRequestHeaders.Authorization?.Parameter
            ?? throw new InvalidOperationException("La sesión de prueba no devolvió un token.");

        using var clienteAnonimo = aplicacion.CreateClient();
        using var accesoApi = await clienteAnonimo.GetAsync(
            $"/api/trayectos?access_token={Uri.EscapeDataString(token)}");
        Assert.Equal(HttpStatusCode.Unauthorized, accesoApi.StatusCode);

        await using (var db = baseTemporal.AbrirContexto())
        {
            await db.UsuariosPrueba.Where(u => u.Id == inactivoId)
                .ExecuteUpdateAsync(cambios => cambios.SetProperty(u => u.Activo, false));
        }

        await Assert.ThrowsAsync<WebSocketException>(
            () => EscuchaReservas.ConectarAsync(cliente));
    }

    [Fact]
    public async Task UltimaPlazaCierraLasDemasSolicitudesYAvisaUnaVezACadaViajero()
    {
        var viajeroSinDecision = await CrearViajeroActivoAsync("Viajero sin decisión");
        var observadorId = await CrearViajeroActivoAsync("Usuario sin solicitud");
        var pendientes = await PrepararPendientesAsync(viajeroId, terceroId, viajeroSinDecision);

        var barrera = new BarreraDeTransacciones();
        await using var aplicacion = CrearAplicacion(barrera);
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var primero = await ClienteConSesionAsync(aplicacion, viajeroId);
        using var segundo = await ClienteConSesionAsync(aplicacion, terceroId);
        using var observador = await ClienteConSesionAsync(aplicacion, observadorId);
        await using var primerSignalR = await EscuchaReservas.ConectarAsync(primero);
        await using var segundoSignalR = await EscuchaReservas.ConectarAsync(segundo);
        await using var observadorSignalR = await EscuchaReservas.ConectarAsync(observador);

        var respuestas = await Task.WhenAll(
            DecidirAsync(conductor, pendientes[0].SolicitudId, "aceptar"),
            DecidirAsync(conductor, pendientes[1].SolicitudId, "aceptar"));
        using var aceptacionPrimera = respuestas[0];
        using var aceptacionSegunda = respuestas[1];
        Assert.Equal(2, barrera.ConexionesDistintas);
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }.Order(),
            respuestas.Select(respuesta => respuesta.StatusCode).Order());

        var indiceGanador = aceptacionPrimera.StatusCode == HttpStatusCode.OK ? 0 : 1;
        var indicePerdedor = 1 - indiceGanador;
        var ganador = pendientes[indiceGanador];
        var perdedor = pendientes[indicePerdedor];
        var resultado = await LeerResolucionAsync(respuestas[indiceGanador]);
        Assert.Equal(nameof(EstadoSolicitud.Aceptada), resultado.Estado);
        Assert.Equal(nameof(EstadoSolicitud.Cerrada), (await LeerResolucionAsync(respuestas[indicePerdedor])).Estado);

        var confirmacion = await SiguienteAsync((indiceGanador == 0 ? primerSignalR : segundoSignalR).Aceptaciones);
        var avisoEnDirecto = await SiguienteAsync((indicePerdedor == 0 ? primerSignalR : segundoSignalR).Cierres);
        Assert.Equal(new AceptacionRecibida(ganador.SolicitudId, trayectoId, resultado.GrupoId), confirmacion);
        Assert.Equal(perdedor.SolicitudId, avisoEnDirecto.SolicitudId);
        Assert.Equal(trayectoId, avisoEnDirecto.TrayectoId);
        await ComprobarCierreEnSqlAsync(pendientes, ganador, resultado.GrupoId, "Tras las dos aceptaciones");

        using var ganadorHttp = await ClienteConSesionAsync(aplicacion, ganador.UsuarioId);
        foreach (var cerrada in pendientes.Where(p => p.UsuarioId != ganador.UsuarioId))
        {
            // El tercer viajero se conecta al HTTP por primera vez después de la decisión.
            using var viajeroCerrado = await ClienteConSesionAsync(aplicacion, cerrada.UsuarioId);
            var aviso = Assert.Single(await LeerAvisosAsync(viajeroCerrado));
            Assert.Equal(cerrada.SolicitudId, aviso.SolicitudId);
            Assert.Equal(trayectoId, aviso.TrayectoId);
            Assert.True(aviso.Id > 0);
            Assert.NotEqual(default, aviso.CreadoEn);
            if (cerrada.UsuarioId == perdedor.UsuarioId)
            {
                Assert.Equal(aviso, avisoEnDirecto);
            }

            var rutaSolicitud = $"{RutaSolicitudes}/{cerrada.SolicitudId}";
            var estado = await viajeroCerrado.GetFromJsonAsync<ResolucionSolicitud>(rutaSolicitud);
            Assert.Equal(nameof(EstadoSolicitud.Cerrada), estado?.Estado);
            using var estadoAjeno = await ganadorHttp.GetAsync(rutaSolicitud);
            Assert.Equal(HttpStatusCode.NotFound, estadoAjeno.StatusCode);

            var rutaPrivado = $"/api/conversaciones/{cerrada.ConversacionId}";
            using var lecturaAjena = await ganadorHttp.GetAsync(rutaPrivado);
            Assert.Equal(HttpStatusCode.NotFound, lecturaAjena.StatusCode);
            foreach (var participante in new[] { viajeroCerrado, conductor })
            {
                using var envio = await participante.PostAsJsonAsync($"{rutaPrivado}/mensajes",
                    new { Texto = "Mensaje posterior al cierre" });
                Assert.Equal(HttpStatusCode.Conflict, envio.StatusCode);
                var privado = Assert.IsType<RespuestaPrivado>(
                    await participante.GetFromJsonAsync<RespuestaPrivado>(rutaPrivado));
                Assert.True(privado.EscrituraCerrada);
                Assert.Equal(cerrada.TextoInicial, Assert.Single(privado.Mensajes).Texto);
            }
        }

        var solicitudPropia = await ganadorHttp.GetFromJsonAsync<ResolucionSolicitud>($"{RutaSolicitudes}/{ganador.SolicitudId}");
        Assert.Equal(resultado, solicitudPropia);
        Assert.Empty(await LeerAvisosAsync(ganadorHttp));
        Assert.Empty(await LeerAvisosAsync(conductor));
        Assert.Empty(await LeerAvisosAsync(observador));

        foreach (var solicitud in pendientes.Take(2))
        {
            using var reintento = await DecidirAsync(conductor, solicitud.SolicitudId, "aceptar");
            Assert.Equal(HttpStatusCode.Conflict, reintento.StatusCode);
            var estado = solicitud.UsuarioId == ganador.UsuarioId ? EstadoSolicitud.Aceptada : EstadoSolicitud.Cerrada;
            Assert.Equal(estado.ToString(), (await LeerResolucionAsync(reintento)).Estado);
        }

        await ComprobarCierreEnSqlAsync(pendientes, ganador, resultado.GrupoId, "Tras repetir ambas aceptaciones");
        await ComprobarSinMasEventosAsync(primerSignalR, segundoSignalR, observadorSignalR);
    }

    [Fact]
    public async Task TrayectoLlenoSaleDeLaBusquedaYSuGrupoSigueActivo()
    {
        var observadorId = await CrearViajeroActivoAsync("Observador de búsqueda");
        var pendientes = await PrepararPendientesAsync(viajeroId, terceroId);
        await using var aplicacion = CrearAplicacion();
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var ocupante = await ClienteConSesionAsync(aplicacion, viajeroId);
        using var viajeroCerrado = await ClienteConSesionAsync(aplicacion, terceroId);
        using var observador = await ClienteConSesionAsync(aplicacion, observadorId);
        using var anonimo = aplicacion.CreateClient();
        using var conexionAnonima = await anonimo.PostAsync("/hubs/reservas/negotiate?negotiateVersion=1", content: null);
        Assert.Equal(HttpStatusCode.Unauthorized, conexionAnonima.StatusCode);

        var buscandoAntes = await observador.GetFromJsonAsync<DetalleTrayecto[]>("/api/trayectos");
        var disponible = Assert.Single(Assert.IsType<DetalleTrayecto[]>(buscandoAntes));
        Assert.Equal(trayectoId, disponible.Id);
        Assert.Equal(1, disponible.PlazasLibres);
        var rutaTrayecto = $"/api/trayectos/{trayectoId}";
        using var accesoAntes = await observador.GetAsync(rutaTrayecto);
        Assert.Equal(HttpStatusCode.OK, accesoAntes.StatusCode);

        using var aceptacion = await DecidirAsync(conductor, pendientes[0].SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.OK, aceptacion.StatusCode);
        var grupoId = Assert.IsType<int>((await LeerResolucionAsync(aceptacion)).GrupoId);
        var rutaGrupo = $"/api/conversaciones/{grupoId}";
        foreach (var cliente in new[] { conductor, ocupante, viajeroCerrado, observador })
        {
            Assert.Empty(Assert.IsType<DetalleTrayecto[]>(await cliente.GetFromJsonAsync<DetalleTrayecto[]>("/api/trayectos")));
        }

        foreach (var miembro in new[] { conductor, ocupante })
        {
            var detalle = Assert.IsType<DetalleTrayecto>(await miembro.GetFromJsonAsync<DetalleTrayecto>(rutaTrayecto));
            Assert.Equal(trayectoId, detalle.Id);
            Assert.Equal(0, detalle.PlazasLibres);
            Assert.Equal(grupoId, detalle.GrupoId);
        }

        await using var conductorSignalR = await EscuchaReservas.ConectarAsync(conductor);
        await using var ocupanteSignalR = await EscuchaReservas.ConectarAsync(ocupante);
        await using var cerradoSignalR = await EscuchaReservas.ConectarAsync(viajeroCerrado);
        await using var observadorSignalR = await EscuchaReservas.ConectarAsync(observador);
        foreach (var ajeno in new[] { viajeroCerrado, observador })
        {
            using var sinTrayecto = await ajeno.GetAsync(rutaTrayecto);
            using var sinGrupo = await ajeno.GetAsync(rutaGrupo);
            using var envioDenegado = await ajeno.PostAsJsonAsync($"{rutaGrupo}/mensajes", new { Texto = "Envio ajeno" });
            Assert.Equal(HttpStatusCode.NotFound, sinTrayecto.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, sinGrupo.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, envioDenegado.StatusCode);
        }

        const string mensajeConductor = "Punto de encuentro confirmado";
        const string mensajeOcupante = "Allí estaré";
        using var envioConductor = await conductor.PostAsJsonAsync($"{rutaGrupo}/mensajes", new { Texto = mensajeConductor });
        using var envioOcupante = await ocupante.PostAsJsonAsync($"{rutaGrupo}/mensajes", new { Texto = mensajeOcupante });
        Assert.Equal(HttpStatusCode.Created, envioConductor.StatusCode);
        Assert.Equal(HttpStatusCode.Created, envioOcupante.StatusCode);
        var primerMensaje = Assert.IsType<IdentificadorMensaje>(await envioConductor.Content.ReadFromJsonAsync<IdentificadorMensaje>());
        var segundoMensaje = Assert.IsType<IdentificadorMensaje>(await envioOcupante.Content.ReadFromJsonAsync<IdentificadorMensaje>());

        foreach (var signalR in new[] { conductorSignalR, ocupanteSignalR })
        {
            Assert.Equal(new MensajePublicado(grupoId, primerMensaje.Id), await SiguienteAsync(signalR.Mensajes));
            Assert.Equal(new MensajePublicado(grupoId, segundoMensaje.Id), await SiguienteAsync(signalR.Mensajes));
        }

        var grupo = Assert.IsType<RespuestaPrivado>(await ocupante.GetFromJsonAsync<RespuestaPrivado>(rutaGrupo));
        Assert.False(grupo.EscrituraCerrada);
        Assert.Equal(new[] { mensajeConductor, mensajeOcupante }, grupo.Mensajes.Select(m => m.Texto));
        await ComprobarSinMasEventosAsync(cerradoSignalR, observadorSignalR);
    }

    [Fact]
    public async Task FalloAntesDelCommitRevierteLaUltimaPlazaYSusAvisos()
    {
        var pendientes = await PrepararPendientesAsync(viajeroId, terceroId);
        var fallo = new FallarAntesDelCommit();
        await using var aplicacion = CrearAplicacion(fallo);
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var primero = await ClienteConSesionAsync(aplicacion, viajeroId);
        using var segundo = await ClienteConSesionAsync(aplicacion, terceroId);
        await using var primerSignalR = await EscuchaReservas.ConectarAsync(primero);
        await using var segundoSignalR = await EscuchaReservas.ConectarAsync(segundo);

        using var respuesta = await DecidirAsync(conductor, pendientes[0].SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.Equal(1, fallo.Intentos);

        await using var db = baseTemporal.AbrirContexto();
        var solicitudes = await db.Solicitudes.ToListAsync();
        Assert.Equal(pendientes.Length, solicitudes.Count);
        Assert.All(solicitudes, solicitud => Assert.Equal(EstadoSolicitud.Pendiente, solicitud.Estado));
        Assert.False(await db.Conversaciones.AnyAsync(c => c.EscrituraCerrada || c.TrayectoId != null));
        Assert.Equal(2 * pendientes.Length, await db.MiembrosConversacion.CountAsync());
        Assert.Equal(pendientes.Length, await db.Mensajes.CountAsync());
        Assert.False(await db.AvisosCierre.AnyAsync());
        await ComprobarSinMasEventosAsync(primerSignalR, segundoSignalR);
    }

    private async Task<PendienteConHistorial[]> PrepararPendientesAsync(params int[] viajeros)
    {
        await using var aplicacion = CrearAplicacion();
        var pendientes = new List<PendienteConHistorial>();
        foreach (var usuarioId in viajeros)
        {
            using var cliente = await ClienteConSesionAsync(aplicacion, usuarioId);
            var solicitud = await SolicitarPlazaAsync(cliente);
            var texto = $"Mensaje original de la solicitud {solicitud.SolicitudId}";
            using var mensaje = await cliente.PostAsJsonAsync(
                $"/api/conversaciones/{solicitud.ConversacionId}/mensajes", new { Texto = texto });
            Assert.Equal(HttpStatusCode.Created, mensaje.StatusCode);
            pendientes.Add(new PendienteConHistorial(usuarioId, solicitud.SolicitudId, solicitud.ConversacionId, texto));
        }

        return pendientes.ToArray();
    }

    private async Task ComprobarCierreEnSqlAsync(
        IReadOnlyList<PendienteConHistorial> pendientes, PendienteConHistorial ganador, int? grupoId, string momento)
    {
        Assert.Equal(grupoId, await ComprobarGrupoAsync(plazasLibres: 0, ganador.UsuarioId));
        await using var db = baseTemporal.AbrirContexto();
        var estados = await db.Solicitudes.ToDictionaryAsync(s => s.Id, s => s.Estado);
        var avisos = await db.AvisosCierre.ToListAsync();
        Assert.Equal(pendientes.Count, estados.Count);
        Assert.Equal(pendientes.Count - 1, avisos.Count);
        foreach (var pendiente in pendientes)
        {
            if (pendiente.UsuarioId == ganador.UsuarioId)
            {
                Assert.Equal(EstadoSolicitud.Aceptada, estados[pendiente.SolicitudId]);
                continue;
            }

            Assert.Equal(EstadoSolicitud.Cerrada, estados[pendiente.SolicitudId]);
            Assert.Equal(pendiente.UsuarioId, Assert.Single(avisos, a => a.SolicitudId == pendiente.SolicitudId).DestinatarioId);
            Assert.True(await db.Conversaciones.Where(c => c.Id == pendiente.ConversacionId)
                .Select(c => c.EscrituraCerrada).SingleAsync());
        }

        var detalleSolicitudes = string.Join(", ", estados.OrderBy(s => s.Key).Select(s => $"{s.Key}={s.Value}"));
        var detalleAvisos = string.Join(", ", avisos.OrderBy(a => a.SolicitudId)
            .Select(a => $"{a.Id} (solicitud {a.SolicitudId}, destinatario {a.DestinatarioId})"));
        salida.WriteLine($"AC-06 {momento}. Solicitudes: {detalleSolicitudes}. Plazas libres: 0. Grupo: {grupoId}. Avisos: {detalleAvisos}.");
    }

    private async Task<int> CrearViajeroActivoAsync(string nombre)
    {
        await using var db = baseTemporal.AbrirContexto();
        var usuario = new UsuarioPrueba { Nombre = nombre, Activo = true };
        db.UsuariosPrueba.Add(usuario);
        await db.SaveChangesAsync();
        return usuario.Id;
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

    private static async Task<AvisoRecibido[]> LeerAvisosAsync(HttpClient cliente) =>
        Assert.IsType<AvisoRecibido[]>(await cliente.GetFromJsonAsync<AvisoRecibido[]>("/api/avisos/cierres"));

    private static Task<T> SiguienteAsync<T>(Channel<T> bandeja) =>
        bandeja.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

    private static async Task ComprobarSinMasEventosAsync(params EscuchaReservas[] conexiones)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        foreach (var conexion in conexiones)
        {
            Assert.False(conexion.Aceptaciones.Reader.TryRead(out _));
            Assert.False(conexion.Cierres.Reader.TryRead(out _));
            Assert.False(conexion.Mensajes.Reader.TryRead(out _));
        }
    }

    private sealed record PendienteConHistorial(int UsuarioId, int SolicitudId, int ConversacionId, string TextoInicial);
    private sealed record AvisoRecibido(int Id, int SolicitudId, int TrayectoId, DateTimeOffset CreadoEn);
    private sealed record AceptacionRecibida(int SolicitudId, int TrayectoId, int? GrupoId);
    private sealed record DetalleTrayecto(int Id, int PlazasLibres, int? GrupoId);
    private sealed record IdentificadorMensaje(int Id);
    private sealed record MensajePublicado(int ConversacionId, int MensajeId);

    private sealed class EscuchaReservas : IAsyncDisposable
    {
        private readonly HubConnection conexion;
        public Channel<AvisoRecibido> Cierres { get; } = Channel.CreateUnbounded<AvisoRecibido>();
        public Channel<AceptacionRecibida> Aceptaciones { get; } = Channel.CreateUnbounded<AceptacionRecibida>();
        public Channel<MensajePublicado> Mensajes { get; } = Channel.CreateUnbounded<MensajePublicado>();

        private EscuchaReservas(HttpClient cliente)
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
            conexion.On<AvisoRecibido>("SolicitudCerrada", aviso => { Cierres.Writer.TryWrite(aviso); });
            conexion.On<AceptacionRecibida>("SolicitudAceptada", aviso => { Aceptaciones.Writer.TryWrite(aviso); });
            conexion.On<MensajePublicado>("MensajePublicado", mensaje => { Mensajes.Writer.TryWrite(mensaje); });
        }

        public static async Task<EscuchaReservas> ConectarAsync(HttpClient cliente)
        {
            var escucha = new EscuchaReservas(cliente);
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
