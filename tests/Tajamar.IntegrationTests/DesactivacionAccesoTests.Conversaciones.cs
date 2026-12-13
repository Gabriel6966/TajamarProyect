using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Tajamar.Web.Datos;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed partial class DesactivacionAccesoTests
{
    private const string CuentaOcupante = "ocupante-t009";
    private const string CuentaAjena = "cuenta-ajena-t009";
    private const int IdExternoOcupante = 822;
    private const int IdExternoAjena = 823;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LaCuentaInactivaNoRecibeEnUnaConexionQueAunNoSeHaCortado(bool privado)
    {
        var recursos = await CrearRecursosAsync();
        int chatId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var pendiente = await db.Solicitudes.SingleAsync(s => s.Estado == EstadoSolicitud.Pendiente);
            var ocupante = await db.UsuariosPrueba.SingleAsync(u => u.Id == pendiente.ViajeroId);
            ocupante.IdUsuarioTajamar = IdExternoOcupante;
            if (privado)
            {
                var conversacion = new Conversacion { SolicitudId = pendiente.Id };
                conversacion.Miembros.Add(new MiembroConversacion { UsuarioId = recursos.ControlId });
                conversacion.Miembros.Add(new MiembroConversacion { UsuarioId = ocupante.Id });
                db.Conversaciones.Add(conversacion);
                await db.SaveChangesAsync();
                chatId = conversacion.Id;
            }
            else
            {
                pendiente.Estado = EstadoSolicitud.Aceptada;
                var grupo = await db.Conversaciones.SingleAsync(c => c.TrayectoId == recursos.TrayectoId);
                grupo.Miembros.Add(new MiembroConversacion { UsuarioId = ocupante.Id });
                await db.SaveChangesAsync();
                chatId = grupo.Id;
            }
        }

        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var emisor = CrearCliente(aplicacion);
        using var conductor = CrearCliente(aplicacion);
        using var otroActivo = CrearCliente(aplicacion);
        using var ajeno = CrearCliente(aplicacion);
        var cookieEmisor = await EntrarYObtenerCookieAsync(emisor, CuentaOcupante);
        var cookieConductor = await EntrarYObtenerCookieAsync(conductor, CuentaControl);
        var cookieActivo = privado ? cookieEmisor : await EntrarYObtenerCookieAsync(otroActivo, CuentaPrueba);
        var cookieAjeno = await EntrarYObtenerCookieAsync(ajeno, CuentaAjena);
        using var limite = new CancellationTokenSource(Plazo);
        var cancelacion = limite.Token;
        await using var socketConductor = CrearConexion(aplicacion, cookieConductor);
        await using var socketActivo = CrearConexion(aplicacion, cookieActivo);
        await using var socketAjeno = CrearConexion(aplicacion, cookieAjeno);
        var mensajesConductor = ObservarMensajes(socketConductor);
        var mensajesActivos = ObservarMensajes(socketActivo);
        var mensajesAjenos = ObservarMensajes(socketAjeno);
        var cierre = ObservarCierre(socketConductor);
        _ = ObservarAviso(socketConductor);
        await socketConductor.StartAsync(cancelacion);
        await socketActivo.StartAsync(cancelacion);
        await socketAjeno.StartAsync(cancelacion);

        const string textoAntes = "Mensaje anterior a la baja";
        const string textoDespues = "Mensaje confirmado durante el cierre";
        var mensajeAntes = await EnviarYLeerIdAsync(emisor, chatId, textoAntes, cancelacion);
        var avisoAntes = new MensajePublicado(chatId, mensajeAntes);
        Assert.Equal(avisoAntes, await mensajesConductor.ReadAsync(cancelacion));
        Assert.Equal(avisoAntes, await mensajesActivos.ReadAsync(cancelacion));
        using var envioConductor = await PrepararEnvioChatAsync(conductor, chatId, "No se guarda", cancelacion);
        using var envioAjeno = await PrepararEnvioChatAsync(ajeno, chatId, "Chat ajeno", cancelacion);

        var pausa = new PausarDespuesDeConfirmarBaja();
        await using var contextoBaja = AbrirContextoCon(pausa);
        var baja = DesactivarAsync(aplicacion, contextoBaja, recursos.ControlId, cancelacion);
        try
        {
            await pausa.Confirmada.WaitAsync(cancelacion);
            Assert.Equal(HubConnectionState.Connected, socketConductor.State);
            await VerificarEstadoAsync(conductor.GetAsync(RutaChat(chatId), cancelacion), HttpStatusCode.Unauthorized);
            await VerificarEstadoAsync(conductor.SendAsync(envioConductor, cancelacion), HttpStatusCode.Unauthorized);
            await VerificarEstadoAsync(ajeno.GetAsync(RutaChat(chatId), cancelacion), HttpStatusCode.NotFound);
            await VerificarEstadoAsync(ajeno.SendAsync(envioAjeno, cancelacion), HttpStatusCode.NotFound);

            var mensajeDespues = await EnviarYLeerIdAsync(emisor, chatId, textoDespues, cancelacion);
            Assert.Equal(new MensajePublicado(chatId, mensajeDespues), await mensajesActivos.ReadAsync(cancelacion));
            var marca = await EnviarMarcaAsync(aplicacion, cancelacion);
            Assert.Equal(marca, await mensajesConductor.ReadAsync(cancelacion));
            Assert.Equal(marca, await mensajesAjenos.ReadAsync(cancelacion));
            Assert.Equal(HubConnectionState.Connected, socketConductor.State);

            var lector = privado ? emisor : otroActivo;
            var historial = await LeerHistorialAsync(lector, chatId, cancelacion);
            Assert.False(historial.GetProperty("escrituraCerrada").GetBoolean());
            Assert.Equal(new[] { textoAntes, textoDespues }, TextosDelHistorial(historial).TakeLast(2));
        }
        finally
        {
            pausa.Reanudar();
            await baja;
        }

        Assert.True(await baja);
        await cierre.WaitAsync(cancelacion);
        Assert.Equal(HubConnectionState.Disconnected, socketConductor.State);
        Assert.Equal(HubConnectionState.Connected, socketActivo.State);
        await using var comprobacion = baseTemporal.AbrirContexto();
        Assert.Equal(privado ? 2 : 3, await comprobacion.MiembrosConversacion.CountAsync(m => m.ConversacionId == chatId));
        Assert.Equal(privado ? 2 : 3, await comprobacion.Mensajes.CountAsync(m => m.ConversacionId == chatId));
    }

    [Fact]
    public async Task LaBajaEsperaMientrasUnEventoYaValidadoSeEncola()
    {
        var recursos = await CrearRecursosAsync();
        var pausa = new PausarEncoladoDeMensaje();
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, transporte: pausa);
        using var cliente = CrearCliente(aplicacion);
        using var limite = new CancellationTokenSource(Plazo);
        var publicacion = PublicarMensajeExistenteAsync(aplicacion, recursos.TrayectoId);
        try
        {
            var destinatarios = await pausa.Destinatarios.WaitAsync(limite.Token);
            Assert.Contains(recursos.AfectadaId.ToString(CultureInfo.InvariantCulture), destinatarios);
            await using var db = baseTemporal.AbrirContexto();
            var bloqueo = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                SET LOCK_TIMEOUT 0;
                UPDATE [UsuariosPrueba] SET [Activo] = 0 WHERE [Id] = {recursos.AfectadaId};
                """, limite.Token));
            Assert.Equal(1222, bloqueo.Number);
        }
        finally
        {
            pausa.Reanudar();
            await publicacion;
        }

        await using var contextoBaja = baseTemporal.AbrirContexto();
        Assert.True(await DesactivarAsync(aplicacion, contextoBaja, recursos.AfectadaId, limite.Token));
    }

    [Fact]
    public async Task BajaAnteriorALaSalidaAplicaD03SoloALaReservaCanceladaEnLaTransaccion()
    {
        var recursos = await CrearRecursosAsync();
        int grupoAfectadoId, grupoNoSeleccionadoId, privadoAfectadoId, privadoNoSeleccionadoId, privadoPendienteId;
        int reservaAfectadaId, reservaAnteriorId, reservaOcupanteId, pendientePropiaId, ocupanteId;
        const string mensajePrivado = "Historial privado de la reserva cancelada";
        const string mensajeGrupo = "Mensaje conservado en T007";
        await using (var db = baseTemporal.AbrirContexto())
        {
            var ocupante = new UsuarioPrueba { Nombre = CuentaOcupante, Activo = true, IdUsuarioTajamar = IdExternoOcupante };
            db.UsuariosPrueba.Add(ocupante);
            var otroTrayecto = new Trayecto
            {
                ConductorId = recursos.ControlId, Capacidad = 2, Publicado = true,
                Salida = DateTimeOffset.UtcNow.AddDays(2)
            };
            db.Trayectos.Add(otroTrayecto);
            await db.SaveChangesAsync();

            var trayectoSeleccionado = await db.Trayectos.SingleAsync(t => t.Id == recursos.TrayectoId);
            trayectoSeleccionado.Salida = DateTimeOffset.UtcNow.AddDays(1);
            trayectoSeleccionado.Capacidad = 3;
            var reserva = await db.Solicitudes.SingleAsync(s => s.ViajeroId == recursos.AfectadaId);
            var anterior = new Solicitud
            {
                TrayectoId = otroTrayecto.Id, ViajeroId = recursos.AfectadaId, Estado = EstadoSolicitud.Cancelada
            };
            var pendiente = new Solicitud { TrayectoId = otroTrayecto.Id, ViajeroId = recursos.AfectadaId };
            var otraReserva = new Solicitud
            {
                TrayectoId = recursos.TrayectoId, ViajeroId = ocupante.Id, Estado = EstadoSolicitud.Aceptada
            };
            var grupoAfectado = await db.Conversaciones.SingleAsync(c => c.TrayectoId == recursos.TrayectoId);
            grupoAfectado.Miembros.Add(new MiembroConversacion { UsuarioId = ocupante.Id });
            db.Solicitudes.Add(otraReserva);
            var grupoNoSeleccionado = new Conversacion { TrayectoId = otroTrayecto.Id };
            grupoNoSeleccionado.Miembros.Add(new MiembroConversacion { UsuarioId = recursos.AfectadaId });
            grupoNoSeleccionado.Miembros.Add(new MiembroConversacion { UsuarioId = recursos.ControlId });
            var privadoAfectado = CrearPrivadoDePrueba(reserva, recursos);
            var privadoNoSeleccionado = CrearPrivadoDePrueba(anterior, recursos);
            var privadoPendiente = CrearPrivadoDePrueba(pendiente, recursos);
            db.Conversaciones.AddRange(grupoNoSeleccionado, privadoAfectado, privadoNoSeleccionado, privadoPendiente);
            await db.SaveChangesAsync();
            db.Mensajes.Add(new Mensaje
            {
                ConversacionId = privadoAfectado.Id, AutorId = recursos.AfectadaId, Texto = mensajePrivado
            });
            await db.SaveChangesAsync();

            (grupoAfectadoId, grupoNoSeleccionadoId) = (grupoAfectado.Id, grupoNoSeleccionado.Id);
            (privadoAfectadoId, privadoNoSeleccionadoId, privadoPendienteId) =
                (privadoAfectado.Id, privadoNoSeleccionado.Id, privadoPendiente.Id);
            (reservaAfectadaId, reservaAnteriorId, reservaOcupanteId, pendientePropiaId, ocupanteId) =
                (reserva.Id, anterior.Id, otraReserva.Id, pendiente.Id, ocupante.Id);
        }

        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var conductor = CrearCliente(aplicacion);
        using var viajero = CrearCliente(aplicacion);
        using var otroOcupante = CrearCliente(aplicacion);
        using var reactivado = CrearCliente(aplicacion);
        var cookieConductor = await EntrarYObtenerCookieAsync(conductor, CuentaControl);
        var cookieViajero = await EntrarYObtenerCookieAsync(viajero, CuentaPrueba);
        await EntrarYObtenerCookieAsync(otroOcupante, CuentaOcupante);

        using var limite = new CancellationTokenSource(Plazo);
        var cancelacion = limite.Token;
        await using var socketViajero = CrearConexion(aplicacion, cookieViajero);
        var avisoViajero = ObservarAviso(socketViajero);
        var cierreViajero = ObservarCierre(socketViajero);
        await socketViajero.StartAsync(cancelacion);
        await VerificarEstadoAsync(viajero.GetAsync(RutaChat(grupoAfectadoId), cancelacion), HttpStatusCode.OK);

        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.True(await DesactivarAsync(aplicacion, db, recursos.AfectadaId, cancelacion));
        }
        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.True(await DesactivarAsync(aplicacion, db, recursos.AfectadaId, cancelacion));
        }

        await avisoViajero.WaitAsync(cancelacion);
        await cierreViajero.WaitAsync(cancelacion);
        await VerificarEstadoAsync(viajero.GetAsync(RutaChat(grupoAfectadoId), cancelacion), HttpStatusCode.Unauthorized);
        var avisosConductor = await conductor.GetFromJsonAsync<JsonElement>("/api/avisos/cierres", cancelacion);
        Assert.Equal(2, avisosConductor.GetArrayLength());
        Assert.All(avisosConductor.EnumerateArray(), aviso =>
        {
            Assert.True(aviso.GetProperty("bajaViajero").GetBoolean());
            Assert.False(aviso.TryGetProperty("nombreViajeroDesactivado", out _));
            Assert.False(aviso.TryGetProperty("motivoPublico", out _));
        });

        var privado = await LeerHistorialAsync(conductor, privadoAfectadoId, cancelacion);
        Assert.True(privado.GetProperty("escrituraCerrada").GetBoolean());
        Assert.Equal(mensajePrivado, Assert.Single(TextosDelHistorial(privado)));
        using var envioPrivado = await PrepararEnvioChatAsync(conductor, privadoAfectadoId, "Privado cerrado", cancelacion);
        await VerificarEstadoAsync(conductor.SendAsync(envioPrivado, cancelacion), HttpStatusCode.Conflict);

        await using (var db = baseTemporal.AbrirContexto())
        {
            var estados = await db.Solicitudes.ToDictionaryAsync(s => s.Id, s => s.Estado, cancelacion);
            Assert.Equal(EstadoSolicitud.Cancelada, estados[reservaAfectadaId]);
            Assert.Equal(EstadoSolicitud.Cancelada, estados[reservaAnteriorId]);
            Assert.Equal(EstadoSolicitud.Aceptada, estados[reservaOcupanteId]);
            Assert.Equal(EstadoSolicitud.Retirada, estados[pendientePropiaId]);
            Assert.Equal(1, estados.Values.Count(estado => estado == EstadoSolicitud.Pendiente));
            Assert.Equal(2, await db.Trayectos.Where(t => t.Id == recursos.TrayectoId)
                .Select(t => t.Capacidad - db.Solicitudes.Count(s => s.TrayectoId == t.Id &&
                    s.Estado == EstadoSolicitud.Aceptada)).SingleAsync(cancelacion));
            Assert.Equal(new[] { recursos.ControlId, ocupanteId }.Order(),
                await db.MiembrosConversacion.Where(m => m.ConversacionId == grupoAfectadoId)
                    .OrderBy(m => m.UsuarioId).Select(m => m.UsuarioId).ToArrayAsync(cancelacion));
            var filas = await db.UsuariosPrueba.Where(u => u.Id == recursos.AfectadaId)
                .ExecuteUpdateAsync(c => c.SetProperty(u => u.Activo, true), cancelacion);
            Assert.Equal(1, filas);
        }

        var cookieReactivado = await EntrarYObtenerCookieAsync(reactivado, CuentaPrueba);
        await VerificarEstadoAsync(reactivado.GetAsync(RutaChat(grupoAfectadoId), cancelacion), HttpStatusCode.NotFound);
        using var envioGrupo = await PrepararEnvioChatAsync(reactivado, grupoAfectadoId, "Grupo anterior", cancelacion);
        await VerificarEstadoAsync(reactivado.SendAsync(envioGrupo, cancelacion), HttpStatusCode.NotFound);
        await VerificarEstadoAsync(reactivado.GetAsync(RutaChat(grupoNoSeleccionadoId), cancelacion), HttpStatusCode.OK);
        foreach (var privadoConservado in new[] { privadoNoSeleccionadoId, privadoPendienteId })
        {
            var historialConservado = await LeerHistorialAsync(conductor, privadoConservado, cancelacion);
            Assert.False(historialConservado.GetProperty("escrituraCerrada").GetBoolean());
        }

        await using var socketConductor = CrearConexion(aplicacion, cookieConductor);
        await using var socketReactivado = CrearConexion(aplicacion, cookieReactivado);
        var mensajesConductor = ObservarMensajes(socketConductor);
        var mensajesReactivado = ObservarMensajes(socketReactivado);
        await socketConductor.StartAsync(cancelacion);
        await socketReactivado.StartAsync(cancelacion);
        const string textoPosterior = "Otro ocupante aún puede escribir";
        var nuevoId = await EnviarYLeerIdAsync(otroOcupante, grupoAfectadoId, textoPosterior, cancelacion);
        Assert.Equal(new MensajePublicado(grupoAfectadoId, nuevoId), await mensajesConductor.ReadAsync(cancelacion));
        Assert.Equal(await EnviarMarcaAsync(aplicacion, cancelacion), await mensajesReactivado.ReadAsync(cancelacion));
        var historial = await LeerHistorialAsync(conductor, grupoAfectadoId, cancelacion);
        Assert.Equal(new[] { mensajeGrupo, textoPosterior }, TextosDelHistorial(historial));
    }

    private static Conversacion CrearPrivadoDePrueba(Solicitud solicitud, Recursos recursos)
    {
        var privado = new Conversacion { Solicitud = solicitud };
        privado.Miembros.Add(new MiembroConversacion { UsuarioId = recursos.AfectadaId });
        privado.Miembros.Add(new MiembroConversacion { UsuarioId = recursos.ControlId });
        return privado;
    }

    private static ChannelReader<MensajePublicado> ObservarMensajes(HubConnection conexion)
    {
        var mensajes = Channel.CreateUnbounded<MensajePublicado>();
        conexion.On<MensajePublicado>("MensajePublicado", mensaje => { mensajes.Writer.TryWrite(mensaje); });
        return mensajes.Reader;
    }

    private static async Task<MensajePublicado> EnviarMarcaAsync(AplicacionPruebas aplicacion, CancellationToken cancelacion)
    {
        var marca = new MensajePublicado(-1, -1);
        await aplicacion.Services.GetRequiredService<IHubContext<ReservasHub>>().Clients.All
            .SendAsync("MensajePublicado", marca, cancelacion);
        return marca;
    }

    private static string RutaChat(int chatId) => $"/api/conversaciones/{chatId}";

    private static Task<JsonElement> LeerHistorialAsync(HttpClient cliente, int chatId, CancellationToken cancelacion) =>
        cliente.GetFromJsonAsync<JsonElement>(RutaChat(chatId), cancelacion);

    private static IEnumerable<string?> TextosDelHistorial(JsonElement historial) =>
        historial.GetProperty("mensajes").EnumerateArray().Select(m => m.GetProperty("texto").GetString());

    private static async Task<HttpRequestMessage> PrepararEnvioChatAsync(
        HttpClient cliente, int chatId, string texto, CancellationToken cancelacion)
    {
        var csrf = Assert.IsType<RespuestaCsrf>(
            await cliente.GetFromJsonAsync<RespuestaCsrf>("/api/acceso/csrf", cancelacion));
        var envio = new HttpRequestMessage(HttpMethod.Post, $"{RutaChat(chatId)}/mensajes")
        {
            Content = JsonContent.Create(new { Texto = texto })
        };
        envio.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        return envio;
    }

    private static async Task<int> EnviarYLeerIdAsync(
        HttpClient cliente, int chatId, string texto, CancellationToken cancelacion)
    {
        using var envio = await PrepararEnvioChatAsync(cliente, chatId, texto, cancelacion);
        using var respuesta = await cliente.SendAsync(envio, cancelacion);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<JsonElement>(cancelacion)).GetProperty("id").GetInt32();
    }

    private sealed class PausarEncoladoDeMensaje : DefaultHubLifetimeManager<ReservasHub>
    {
        private readonly TaskCompletionSource<IReadOnlyList<string>> destinatarios = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource continuar = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal PausarEncoladoDeMensaje() : base(NullLogger<DefaultHubLifetimeManager<ReservasHub>>.Instance) { }

        internal Task<IReadOnlyList<string>> Destinatarios => destinatarios.Task;

        internal void Reanudar() => continuar.TrySetResult();

        public override async Task SendUsersAsync(IReadOnlyList<string> userIds, string methodName,
            object?[] args, CancellationToken cancellationToken = default)
        {
            if (methodName == "MensajePublicado")
            {
                destinatarios.TrySetResult(userIds);
                await continuar.Task.WaitAsync(Plazo, cancellationToken);
            }

            await base.SendUsersAsync(userIds, methodName, args, cancellationToken);
        }
    }

    private sealed class PausarDespuesDeConfirmarBaja : DbTransactionInterceptor
    {
        private readonly TaskCompletionSource alConfirmar = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource continuar = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Task Confirmada => alConfirmar.Task;

        internal void Reanudar() => continuar.TrySetResult();

        public override async Task TransactionCommittedAsync(
            DbTransaction transaccion, TransactionEndEventData evento, CancellationToken cancelacion = default)
        {
            alConfirmar.TrySetResult();
            await continuar.Task.WaitAsync(Plazo, cancelacion);
        }
    }
}
