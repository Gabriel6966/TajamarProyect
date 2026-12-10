using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed partial class SolicitudesSqlServerTests
{
    [Fact]
    public async Task LaBajaDevuelveUnaPlazaYRevocaElGrupoEnLaConexionAbierta()
    {
        await using (var db = baseTemporal.AbrirContexto())
        {
            await db.Trayectos.Where(t => t.Id == trayectoId)
                .ExecuteUpdateAsync(cambios => cambios.SetProperty(t => t.Capacidad, 2));
        }

        await using var aplicacion = CrearAplicacion();
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var saliente = await ClienteConSesionAsync(aplicacion, viajeroId);
        using var ocupante = await ClienteConSesionAsync(aplicacion, terceroId);
        var primera = await SolicitarPlazaAsync(saliente);
        var segunda = await SolicitarPlazaAsync(ocupante);
        using var aunPendiente = await DecidirAsync(saliente, primera.SolicitudId, "cancelar");
        Assert.Equal(HttpStatusCode.Conflict, aunPendiente.StatusCode);
        Assert.Equal(nameof(EstadoSolicitud.Pendiente), (await LeerResolucionAsync(aunPendiente)).Estado);

        using var primeraAceptacion = await DecidirAsync(conductor, primera.SolicitudId, "aceptar");
        using var segundaAceptacion = await DecidirAsync(conductor, segunda.SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.OK, primeraAceptacion.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segundaAceptacion.StatusCode);
        var grupoId = await ComprobarGrupoAsync(plazasLibres: 0, viajeroId, terceroId);
        var rutaGrupo = $"/api/conversaciones/{grupoId}";
        Assert.Empty(await BuscarTrayectosAsync(saliente));

        foreach (var ajeno in new[] { conductor, ocupante })
        {
            using var denegada = await DecidirAsync(ajeno, primera.SolicitudId, "cancelar");
            Assert.Equal(HttpStatusCode.Forbidden, denegada.StatusCode);
        }

        await using (var db = baseTemporal.AbrirContexto())
        {
            var titular = await db.UsuariosPrueba.SingleAsync(u => u.Id == viajeroId);
            titular.Activo = false;
            await db.SaveChangesAsync();
            using var bajaInactiva = await DecidirAsync(saliente, primera.SolicitudId, "cancelar");
            Assert.Equal(HttpStatusCode.Forbidden, bajaInactiva.StatusCode);
            titular.Activo = true;
            await db.SaveChangesAsync();
        }

        await using var conexionSaliente = await EscuchaReservas.ConectarAsync(saliente);
        await using var conexionOcupante = await EscuchaReservas.ConectarAsync(ocupante);
        var antes = await EnviarMensajeAsync(conductor, grupoId, "Mensaje antes de la baja");
        Assert.Equal(antes, await SiguienteAsync(conexionSaliente.Mensajes));
        Assert.Equal(antes, await SiguienteAsync(conexionOcupante.Mensajes));

        var cancelada = new ResolucionSolicitud(primera.SolicitudId, nameof(EstadoSolicitud.Cancelada), null);
        using var baja = await DecidirAsync(saliente, primera.SolicitudId, "cancelar");
        Assert.Equal(HttpStatusCode.OK, baja.StatusCode);
        Assert.Equal(cancelada, await LeerResolucionAsync(baja));
        using var repetida = await DecidirAsync(saliente, primera.SolicitudId, "cancelar");
        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);
        Assert.Equal(cancelada, await LeerResolucionAsync(repetida));
        Assert.Equal(grupoId, await ComprobarGrupoAsync(plazasLibres: 1, terceroId));

        using var lecturaRevocada = await saliente.GetAsync(rutaGrupo);
        using var escrituraRevocada = await saliente.PostAsJsonAsync($"{rutaGrupo}/mensajes", new { Texto = "Fuera del grupo" });
        Assert.Equal(HttpStatusCode.NotFound, lecturaRevocada.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, escrituraRevocada.StatusCode);
        var despues = await EnviarMensajeAsync(conductor, grupoId, "Mensaje después de la baja");
        Assert.Equal(despues, await SiguienteAsync(conexionOcupante.Mensajes));
        // El marcador va después del envío real en la misma conexión. Su llegada demuestra
        // que sigue abierta y permite detectar el mensaje indebido sin una espera arbitraria.
        var marcador = new MensajePublicado(-1, -1);
        var hub = aplicacion.Services.GetRequiredService<IHubContext<ReservasHub>>();
        await hub.Clients.All.SendAsync("MensajePublicado", marcador);
        Assert.Equal(marcador, await SiguienteAsync(conexionSaliente.Mensajes));

        await using (var db = baseTemporal.AbrirContexto())
        {
            var estadoGuardado = await db.Solicitudes.Where(s => s.Id == primera.SolicitudId)
                .Select(s => s.Estado).SingleAsync();
            Assert.Equal(EstadoSolicitud.Cancelada, estadoGuardado);
            db.Trayectos.AddRange(
                new Trayecto { ConductorId = conductorId, Capacidad = 1, Publicado = true, Salida = DateTimeOffset.UtcNow.AddDays(-1) },
                new Trayecto { ConductorId = conductorId, Capacidad = 1, Publicado = false, Salida = DateTimeOffset.UtcNow.AddDays(1) });
            await db.SaveChangesAsync();
        }

        var disponible = Assert.Single(await BuscarTrayectosAsync(saliente));
        Assert.Equal(trayectoId, disponible.Id);
        Assert.Equal(1, disponible.PlazasLibres);
    }

    [Fact]
    public async Task TrasLaBajaUnaNuevaSolicitudMantieneSeparadosAmbosPrivados()
    {
        var pendientes = await PrepararPendientesAsync(viajeroId, terceroId);
        var ganadora = pendientes[0];
        var anterior = pendientes[1];
        await using var aplicacion = CrearAplicacion();
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var ocupante = await ClienteConSesionAsync(aplicacion, ganadora.UsuarioId);
        using var viajero = await ClienteConSesionAsync(aplicacion, anterior.UsuarioId);

        using var aceptacion = await DecidirAsync(conductor, ganadora.SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.OK, aceptacion.StatusCode);
        using var baja = await DecidirAsync(ocupante, ganadora.SolicitudId, "cancelar");
        Assert.Equal(HttpStatusCode.OK, baja.StatusCode);
        var estadoAnterior = await viajero.GetFromJsonAsync<ResolucionSolicitud>($"{RutaSolicitudes}/{anterior.SolicitudId}");
        Assert.Equal(nameof(EstadoSolicitud.Cerrada), estadoAnterior?.Estado);

        var nueva = await SolicitarPlazaAsync(viajero);
        Assert.Equal(nameof(EstadoSolicitud.Pendiente), nueva.Estado);
        Assert.NotEqual(anterior.SolicitudId, nueva.SolicitudId);
        Assert.NotEqual(anterior.ConversacionId, nueva.ConversacionId);
        const string textoNuevo = "Mensaje de la nueva solicitud";
        await EnviarMensajeAsync(viajero, nueva.ConversacionId, textoNuevo);

        var rutaAnterior = $"/api/conversaciones/{anterior.ConversacionId}";
        var rutaNueva = $"/api/conversaciones/{nueva.ConversacionId}";
        foreach (var participante in new[] { viajero, conductor })
        {
            using var envioCerrado = await participante.PostAsJsonAsync($"{rutaAnterior}/mensajes", new { Texto = "Reenvío al antiguo" });
            Assert.Equal(HttpStatusCode.Conflict, envioCerrado.StatusCode);
            var historico = Assert.IsType<RespuestaPrivado>(await participante.GetFromJsonAsync<RespuestaPrivado>(rutaAnterior));
            Assert.Equal(anterior.SolicitudId, historico.SolicitudId);
            Assert.True(historico.EscrituraCerrada);
            Assert.Equal(anterior.TextoInicial, Assert.Single(historico.Mensajes).Texto);
            var actual = Assert.IsType<RespuestaPrivado>(await participante.GetFromJsonAsync<RespuestaPrivado>(rutaNueva));
            Assert.Equal(nueva.SolicitudId, actual.SolicitudId);
            Assert.False(actual.EscrituraCerrada);
            Assert.Equal(textoNuevo, Assert.Single(actual.Mensajes).Texto);
        }

        foreach (var ruta in new[] { rutaAnterior, rutaNueva })
        {
            using var lecturaAjena = await ocupante.GetAsync(ruta);
            using var escrituraAjena = await ocupante.PostAsJsonAsync($"{ruta}/mensajes", new { Texto = "Mensaje ajeno" });
            Assert.Equal(HttpStatusCode.NotFound, lecturaAjena.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, escrituraAjena.StatusCode);
        }

        await using var lectura = baseTemporal.AbrirContexto();
        var estados = await lectura.Solicitudes.Where(s => s.TrayectoId == trayectoId && s.ViajeroId == anterior.UsuarioId)
            .ToDictionaryAsync(s => s.Id, s => s.Estado);
        Assert.Equal(2, estados.Count);
        Assert.Equal(EstadoSolicitud.Cerrada, estados[anterior.SolicitudId]);
        Assert.Equal(EstadoSolicitud.Pendiente, estados[nueva.SolicitudId]);
        var mensajes = await lectura.Mensajes
            .Where(m => m.ConversacionId == anterior.ConversacionId || m.ConversacionId == nueva.ConversacionId)
            .ToDictionaryAsync(m => m.ConversacionId, m => m.Texto);
        Assert.Equal(anterior.TextoInicial, mensajes[anterior.ConversacionId]);
        Assert.Equal(textoNuevo, mensajes[nueva.ConversacionId]);

        salida.WriteLine(
            $"AC-09 Anterior. Solicitud {anterior.SolicitudId} {estados[anterior.SolicitudId]}. " +
            $"Privado {anterior.ConversacionId} en solo lectura. Historial: {mensajes[anterior.ConversacionId]}.");
        salida.WriteLine(
            $"AC-09 Nueva. Solicitud {nueva.SolicitudId} {estados[nueva.SolicitudId]}. " +
            $"Privado {nueva.ConversacionId} abierto. Historial: {mensajes[nueva.ConversacionId]}.");
    }

    [Fact]
    public async Task PermiteCancelarLaReservaDespuesDeLaSalida()
    {
        await using var aplicacion = CrearAplicacion();
        using var conductor = await ClienteConSesionAsync(aplicacion, conductorId);
        using var viajero = await ClienteConSesionAsync(aplicacion, viajeroId);
        var solicitud = await SolicitarPlazaAsync(viajero);

        using var aceptacion = await DecidirAsync(conductor, solicitud.SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.OK, aceptacion.StatusCode);
        var resolucion = await LeerResolucionAsync(aceptacion);
        Assert.NotNull(resolucion.GrupoId);

        await using (var db = baseTemporal.AbrirContexto())
        {
            await db.Trayectos.Where(t => t.Id == trayectoId)
                .ExecuteUpdateAsync(cambios => cambios.SetProperty(
                    t => t.Salida, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        using var baja = await DecidirAsync(viajero, solicitud.SolicitudId, "cancelar");
        Assert.Equal(HttpStatusCode.OK, baja.StatusCode);
        Assert.Equal(
            new ResolucionSolicitud(solicitud.SolicitudId, nameof(EstadoSolicitud.Cancelada), null),
            await LeerResolucionAsync(baja));
        Assert.Equal(resolucion.GrupoId, await ComprobarGrupoAsync(plazasLibres: 1));
    }

    private static async Task<DetalleTrayecto[]> BuscarTrayectosAsync(HttpClient cliente) =>
        Assert.IsType<DetalleTrayecto[]>(await cliente.GetFromJsonAsync<DetalleTrayecto[]>("/api/trayectos"));

    private static async Task<MensajePublicado> EnviarMensajeAsync(HttpClient cliente, int conversacionId, string texto)
    {
        using var respuesta = await cliente.PostAsJsonAsync($"/api/conversaciones/{conversacionId}/mensajes", new { Texto = texto });
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var mensaje = Assert.IsType<IdentificadorMensaje>(await respuesta.Content.ReadFromJsonAsync<IdentificadorMensaje>());
        return new MensajePublicado(conversacionId, mensaje.Id);
    }
}
